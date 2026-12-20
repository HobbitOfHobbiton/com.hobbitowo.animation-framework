using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Hobbitowo.WeightedMasks;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// The runner's one-shot layers and pose layer. Wrappers play as *voices*, newest on the highest layer, all stepped from
    /// the runner's graph update (<see cref="Advance"/>) — no timers or tasks, so a series of plays and deltas always gives
    /// the same result (the animation preview's trigger timeline replays it exactly). Rules when a wrapper starts while others
    /// play:
    /// <list type="bullet">
    /// <item>a one-shot plays by its own blend curve; every voice below fades out over its own crossfade duration;</item>
    /// <item>a hold (not blending out on finish: sequence parts, death poses) crossfades in over the average of both crossfade
    /// durations (clamped by the settings) while the voices below stay as they are, then they go;</item>
    /// <item>with every one-shot layer taken, the oldest voice is cut at once (it lies under newer ones).</item>
    /// </list>
    /// What voices drive besides their layer (hand IK, item space: <see cref="DrivenWeights"/>) blends from the older to the
    /// newer by the same fades. A one-shot goes when it ends — its run may complete earlier, by a <see cref="BlendOutModule"/>,
    /// and blend out from there —, a hold keeps its last moment until replaced or stopped. Layers: 0 = bottom (controllers),
    /// 1 = pose layer (<see cref="PlayableSequencerSettings.LockedLayers"/>), then <see cref="PlayableSequencerSettings.VoiceCapacity"/> voice layers.
    /// </summary>
    public class PlayableSequencer
    {
        private readonly PlayableRunnerContext _context;
        private readonly ILayerMixer _mixer;
        private readonly PoseLayer _pose;
        private readonly List<PlayableAnimation> _voices;
        private readonly CancellationTokenRegistration _ownerRegistration;
        private UniTaskCompletionSource _stopped;
        private readonly List<PlayableAnimation> _pendingCompletions = new();
        private bool _stoppedPending;

        public PlayableRunner Runner { get; }
        public PlayableRunnerContext Context => _context;
        public PlayableSequencerSettings Settings => _context.SequencerSettings;
        /// <summary>The playing voices, oldest (lowest layer) first.</summary>
        public IReadOnlyList<PlayableAnimation> Voices => _voices;

        private const int FirstVoiceLayer = PlayableSequencerSettings.LockedLayers;

        public PlayableSequencer(PlayableRunner runner, PlayableRunnerContext context, ILayerMixer mixer)
        {
            Runner = runner;
            _context = context;
            _mixer = mixer;
            _pose = new PoseLayer(mixer);
            ResetLayer(PoseLayer.Layer);

            _voices = new List<PlayableAnimation>(Settings.VoiceCapacity);
            // The owner going away ends every awaited run (nothing may touch the graph by then).
            if (context.OwnerToken.CanBeCanceled)
                _ownerRegistration = context.OwnerToken.Register(AbandonAll);
        }

        public void Destroy()
        {
            _ownerRegistration.Dispose();
            AbandonAll();
        }

        #region Pose layer
        /// <summary>Holds <paramref name="animationWrapper"/>'s clip as the standing pose, replacing the one held.</summary>
        public void PlayPoseLayer(AnimationWrapper animationWrapper)
        {
            if (!animationWrapper) return;
            if (_pose.Hold(animationWrapper))
            {
                ApplyLayerSettings(PoseLayer.Layer, animationWrapper.Settings);
                return;
            }
            ResetLayer(PoseLayer.Layer);
            Debug.LogWarning($"PlayableSequencer.PlayPoseLayer: {animationWrapper.name} has no clip, so no pose to hold.");
        }

        public void StopPoseLayer()
        {
            if (_pose.Release()) ResetLayer(PoseLayer.Layer);
        }
        #endregion

        #region Layer settings
        /// <summary>
        /// Additive flag and mask of a layer from a wrapper's settings. Mask priority: the wrapper's weighted mask, its
        /// Avatar Mask, the context's default weighted mask, the context's default Avatar Mask (none = whole body).
        /// </summary>
        public void ApplyLayerSettings(int layer, AnimationSettings settings)
        {
            _mixer.SetLayerAdditive(layer, settings.IsAdditive);
            if (settings.WeightedMask)
                _mixer.SetLayerMask(layer, settings.WeightedMask);
            else if (settings.AvatarMask)
                _mixer.SetLayerMaskFromAvatarMask(layer, settings.AvatarMask);
            else
                ApplyDefaultMask(layer);
        }

        /// <summary>Back to an override layer with the context's default mask.</summary>
        public void ResetLayer(int layer)
        {
            _mixer.SetLayerAdditive(layer, false);
            ApplyDefaultMask(layer);
        }

        private void ApplyDefaultMask(int layer)
        {
            if (_context.DefaultWeightedMask)
                _mixer.SetLayerMask(layer, _context.DefaultWeightedMask);
            else
                _mixer.SetLayerMaskFromAvatarMask(layer, _context.DefaultMask);
        }
        #endregion

        #region Voices
        /// <summary>Starts <paramref name="animationWrapper"/> as the newest voice (see the class rules); completes when its run ends.</summary>
        public UniTask Play(AnimationWrapper animationWrapper, float speedMultiplier)
        {
            if (!animationWrapper || !animationWrapper.IsPlayable)
            {
                Debug.LogWarning("PlayableSequencer.Play: no wrapper, or one with neither a clip nor a length. Skipping.");
                return UniTask.CompletedTask;
            }

            while (_voices.Count >= Settings.VoiceCapacity)
                RemoveAt(0);

            var voice = new PlayableAnimation(this, animationWrapper, _mixer, speedMultiplier);
            float fadeIn = 0f;
            if (_voices.Count > 0)
            {
                var below = _voices[^1];
                if (voice.IsOneShot)
                {
                    foreach (var other in _voices) other.FadeOut(other.GetCrossfadeDuration());
                }
                else
                {
                    fadeIn = Settings.HoldCrossfade(below.GetCrossfadeDuration(), voice.GetCrossfadeDuration());
                    foreach (var other in _voices) other.DropAfter(fadeIn);
                }
            }

            _voices.Add(voice);
            voice.Start(FirstVoiceLayer + _voices.Count - 1, fadeIn);
            ApplyDrivenWeights();
            var completion = voice.Completion;
            FlushCompletions();
            return completion;
        }

        /// <summary>
        /// Moves every voice on by <paramref name="deltaTime"/> (the runner calls it right before evaluating the graph by the
        /// same delta, so the clips' own time matches): ends what is done, applies the rest, oldest first (the newest wins
        /// module targets they share; driven weights blend). Awaiters of the runs it ended resume at the caller's
        /// <see cref="FlushCompletions"/> (the runner's, after evaluating), never while the graph is half updated.
        /// </summary>
        public void Advance(float deltaTime)
        {
            if (_voices.Count == 0) return;

            bool removed = false;
            for (int i = 0; i < _voices.Count; i++)
            {
                if (!_voices[i].Step(deltaTime)) continue;
                RemoveAt(i--, repack: false);
                removed = true;
            }
            if (removed) Repack();

            foreach (var voice in _voices) voice.Apply();
            ApplyDrivenWeights();
            if (_voices.Count == 0) SignalStopped();
        }

        // Each voice takes over from the ones below as they fade; the newest one fading out itself (stopping) leads to rest.
        private void ApplyDrivenWeights()
        {
            var driven = DrivenWeights.Rest;
            PlayableAnimation below = null;
            foreach (var voice in _voices)
            {
                driven = DrivenWeights.Lerp(driven, voice.EvaluateDriven(), voice.TakeOver(below));
                below = voice;
            }
            if (below != null) driven = DrivenWeights.Lerp(DrivenWeights.Rest, driven, below.FadeOutFactor);
            driven.Apply(_context);
        }

        /// <summary>Fades every voice out over its crossfade duration; completes once they are gone. The pose layer stops at once.</summary>
        public UniTask StopAll()
        {
            StopPoseLayer();
            if (_voices.Count == 0) return UniTask.CompletedTask;
            foreach (var voice in _voices) voice.FadeOut(voice.GetCrossfadeDuration());
            _stopped ??= new UniTaskCompletionSource();
            return _stopped.Task;
        }

        /// <summary>Cuts every voice and the pose layer at once.</summary>
        public void ForceStopAll()
        {
            StopPoseLayer();
            ForceStopVoices();
        }

        /// <summary>Cuts every voice at once; the pose layer stays.</summary>
        public void ForceStopVoices()
        {
            if (_voices.Count > 0)
            {
                while (_voices.Count > 0) RemoveAt(_voices.Count - 1, repack: false);
                ApplyDrivenWeights();
            }
            SignalStopped();
            FlushCompletions();
        }

        /// <summary>The pose layer back to its clip's start (previews restarting a timeline).</summary>
        public void RewindPoseLayer() => _pose.Rewind();

        /// <summary>See <see cref="PlayableRunner.BeginSampling"/>.</summary>
        public PlayableAnimation BeginSampling(AnimationWrapper animationWrapper)
        {
            var animation = new PlayableAnimation(this, animationWrapper, _mixer, 1.0f);
            animation.BeginSampling(FirstVoiceLayer);
            return animation;
        }

        private void RemoveAt(int index, bool repack = true)
        {
            var voice = _voices[index];
            _voices.RemoveAt(index);
            voice.Remove();
            if (repack) Repack();
        }

        // Newest on top, no gaps; voices that set an item override pose set it again (one below may have cleared it).
        private void Repack()
        {
            for (int i = 0; i < _voices.Count; i++) _voices[i].MoveTo(FirstVoiceLayer + i);
            foreach (var voice in _voices) voice.ReassertOverridePose();
        }

        /// <summary>A voice's run ended; its awaiters resume at the next <see cref="FlushCompletions"/>.</summary>
        internal void QueueCompletion(PlayableAnimation voice) => _pendingCompletions.Add(voice);

        /// <summary>
        /// Resumes the awaiters of every run that ended and of a finished <see cref="StopAll"/>. Continuations may call back
        /// into the sequencer, or even destroy the runner — so nothing may touch the graph after this in the same call.
        /// </summary>
        internal void FlushCompletions()
        {
            if (_pendingCompletions.Count > 0)
            {
                var batch = _pendingCompletions.ToArray();
                _pendingCompletions.Clear();
                foreach (var voice in batch) voice.SignalCompletion();
            }

            if (_stoppedPending)
            {
                _stoppedPending = false;
                var stopped = _stopped;
                _stopped = null;
                stopped?.TrySetResult();
            }
        }

        private void SignalStopped() => _stoppedPending |= _stopped != null;

        // Ends every awaited run without touching the graph (the owner is gone).
        private void AbandonAll()
        {
            _pendingCompletions.AddRange(_voices);
            _voices.Clear();
            SignalStopped();
            FlushCompletions();
        }
        #endregion
    }
}
