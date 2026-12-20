using Cysharp.Threading.Tasks;
using Hobbitowo.WeightedMasks;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// One wrapper on a layer of the runner's mixer (a *voice* of the <see cref="PlayableSequencer"/>). Everything it drives
    /// besides its clip is a function of its progress: layer weight and modules (<see cref="Evaluate"/>), hand IK and item
    /// space weights (<see cref="EvaluateDriven"/>, blended across voices by the sequencer); one-off events (sounds) fire when
    /// progress passes them (<see cref="AnimationWrapperModule.Cross"/>).
    /// No timers or tasks of its own: the sequencer steps it from the runner's graph update (<see cref="Step"/> +
    /// <see cref="Apply"/>), so playback is deterministic for a given series of deltas; editor previews sample it at any moment
    /// instead (<see cref="Sample"/>, <see cref="FireEvents"/>).
    /// </summary>
    public class PlayableAnimation
    {
        private readonly ILayerMixer _mixer;
        private readonly PlayableGraph _graph;
        private readonly PlayableSequencer _sequencer;
        private readonly Playable _playable;
        private readonly BlendOutModule _blendOut; // null = the wrapper runs to its end
        private readonly UniTaskCompletionSource _completion = new();
        private int _layer = -1; // the top-mixer layer it is attached to; -1 = none
        private bool _overridePoseSet;
        private float _crossedProgress = -1f;

        // Weight envelope on top of the blend curve: a crossfade in (curve ignored meanwhile — the layer is blended from
        // outside), a fade out (stopping, or replaced by a newer one-shot), or held under a newer voice until it covers it.
        private float _fadeInDuration;
        private float _fadeOutDuration;
        private float _fadeOutTime = -1f;
        private float _dropAt = -1f;

        public AnimationWrapper AnimWrapper { get; }
        /// <summary>Blends itself out when it ends; otherwise it holds its last moment until something replaces or stops it.</summary>
        public bool IsOneShot => AnimWrapper.Settings.IsOneShot;
        public float Duration => AnimWrapper.Duration / _speedMultiplier;
        /// <summary>Seconds since it started.</summary>
        public float Time { get; private set; }
        public float Progress => Duration > 0f ? Mathf.Clamp01(Time / Duration) : 1f;
        /// <summary>Its run has ended (a one-shot is then gone; a hold keeps its last moment).</summary>
        public bool IsCompleted { get; private set; }
        public bool IsFadingOut => _fadeOutTime >= 0f;
        /// <summary>Its run completed early (<see cref="BlendOutModule"/>): it only blends out now, unless something replaces it.</summary>
        public bool IsReleased { get; private set; }
        /// <summary>Its layer weight as last applied by playback.</summary>
        public float Weight { get; private set; }
        /// <summary>
        /// Completes when the run ends: the duration passed, its <see cref="BlendOutModule"/> released it, or it was replaced,
        /// stopped or cut. Continuations run synchronously at the end of the sequencer call that ended it (the graph update, a play, a stop).
        /// </summary>
        public UniTask Completion => _completion.Task;

        private readonly float _speedMultiplier;

        private PlayableRunnerContext Context => _sequencer.Context;
        private bool FadesIn => _fadeInDuration > 0f;

        public PlayableAnimation(PlayableSequencer sequencer, AnimationWrapper animWrapper, ILayerMixer mixer, float speedMultiplier)
        {
            _sequencer = sequencer;
            _mixer = mixer;
            _graph = mixer.Playable.GetGraph();
            AnimWrapper = animWrapper;
            _speedMultiplier = speedMultiplier;
            _blendOut = animWrapper.BlendOut;

            // Curves-only: an empty mixer holds the layer — it carries no pose, so both layer mixers skip it (the weighted
            // one by its layer content), while the voice still owns a layer and plays by the sequencer's rules.
            _playable = AnimWrapper.HasClip
                ? (Playable)AnimationClipPlayable.Create(_graph, AnimWrapper.Clip)
                : (Playable)AnimationMixerPlayable.Create(_graph, 0);
            _playable.SetSpeed(animWrapper.Settings.Speed * speedMultiplier);
        }

        /// <summary>Seconds a crossfade into or out of this wrapper takes by the sequencer's ratio.</summary>
        public float GetCrossfadeDuration() => _sequencer.Settings.Crossfade(Duration);

        #region Playback (driven by the sequencer)
        /// <summary>Connects it on <paramref name="layer"/> and applies its first moment (events at 0 fire).</summary>
        /// <param name="fadeIn">Seconds of a crossfade in over what plays below (the blend curve is ignored meanwhile); 0 = its blend curve.</param>
        internal void Start(int layer, float fadeIn)
        {
            _fadeInDuration = Mathf.Max(0f, fadeIn);
            Attach(layer, 0f);
            Begin();
            Time = 0f;
            _crossedProgress = -1f;
            Apply();
        }

        /// <summary>Moves time on by <paramref name="deltaTime"/>; true when it should go now (a one-shot's end, a fade out done, covered).</summary>
        internal bool Step(float deltaTime)
        {
            Time += deltaTime;
            if (IsFadingOut) _fadeOutTime += deltaTime;

            if (_blendOut != null && !IsCompleted)
            {
                float progress = Progress;
                if (!IsReleased && progress >= _blendOut.Range.min)
                {
                    IsReleased = true;
                    _sequencer.QueueCompletion(this);
                }
                if (progress >= _blendOut.Range.max)
                {
                    CrossTo(_blendOut.Range.max);
                    return true;
                }
            }

            if (!IsCompleted && Time >= Duration)
            {
                CrossTo(1f);
                IsCompleted = true;
                End();
                _sequencer.QueueCompletion(this);
                if (IsOneShot) return true;
            }
            if (IsFadingOut && _fadeOutTime >= _fadeOutDuration) return true;
            return _dropAt >= 0f && Time >= _dropAt;
        }

        /// <summary>The current moment onto the graph: <see cref="Evaluate"/>, the weight envelope, the events passed. The sequencer adds the driven weights.</summary>
        internal void Apply()
        {
            if (!IsCompleted)
            {
                float progress = Progress;
                Evaluate(progress);
                CrossTo(progress);
            }
            Weight = CurrentWeight();
            _mixer.SetInputWeight(_layer, Weight);
        }

        /// <summary>
        /// Fades it out over <paramref name="duration"/> seconds by the crossfade curve (on top of whatever it is at), or over
        /// the time a one-shot has left when that is shorter, so the fade is always done by the time it goes.
        /// </summary>
        internal void FadeOut(float duration)
        {
            if (IsFadingOut) return;
            if (IsOneShot) duration = Mathf.Min(duration, Duration * (_blendOut?.Range.max ?? 1f) - Time);
            _fadeOutTime = 0f;
            _fadeOutDuration = Mathf.Max(0f, duration);
        }

        /// <summary>Keeps it as it is until <paramref name="seconds"/> from now (a newer voice crossfading in over it), then drops it.</summary>
        internal void DropAfter(float seconds)
        {
            float at = Time + Mathf.Max(0f, seconds);
            _dropAt = _dropAt < 0f ? at : Mathf.Min(_dropAt, at);
        }

        /// <summary>Disconnects it and ends its run (the weights it drove are the sequencer's to set again).</summary>
        internal void Remove()
        {
            End();
            EndModules();
            IsCompleted = true;
            _sequencer.QueueCompletion(this);
            Detach();
            if (_playable.IsValid()) _graph.DestroyPlayable(_playable);
        }

        /// <summary>Resumes whoever awaits the run. The sequencer calls it once its own state is consistent again: a
        /// continuation may play or stop animations right away.</summary>
        internal void SignalCompletion() => _completion.TrySetResult();

        /// <summary>Moves it to another one-shot layer, keeping its weight (the sequencer keeps voices packed, newest on top).</summary>
        internal void MoveTo(int layer)
        {
            if (layer != _layer) Attach(layer, _mixer.GetInputWeight(_layer));
        }

        /// <summary>Sets its item override pose again (a voice under it that ended cleared the shared one).</summary>
        internal void ReassertOverridePose()
        {
            if (_overridePoseSet)
                Context.HeldItem?.SetOverridePose(AnimWrapper.ItemSpaceCurves.OverrideTransformPose);
        }

        private float CurrentWeight()
        {
            // Crossfading in: the crossfade curve (1 once done); else the blend curve at the current moment (a hold: its end).
            return (FadesIn ? FadeInFactor : AnimWrapper.EvaluateWeight(Progress)) * FadeOutFactor;
        }

        private float FadeInFactor => _sequencer.Settings.CrossfadeWeight(Time / _fadeInDuration);

        /// <summary>What its fade out leaves of it: 1 while it isn't fading, 0 when done.</summary>
        internal float FadeOutFactor
        {
            get
            {
                if (!IsFadingOut) return 1f;
                if (_fadeOutDuration <= 0f) return 0f;
                return 1f - _sequencer.Settings.CrossfadeWeight(_fadeOutTime / _fadeOutDuration);
            }
        }

        /// <summary>
        /// How far it has taken over from <paramref name="below"/> (null = nothing below), 0..1: a hold by its crossfade in, a
        /// one-shot by as much as the voice below has faded out.
        /// </summary>
        internal float TakeOver(PlayableAnimation below)
        {
            if (FadesIn) return FadeInFactor;
            return below == null ? 1f : 1f - below.FadeOutFactor;
        }

        private void CrossTo(float progress)
        {
            if (progress <= _crossedProgress) return;
            var context = Context;
            if (!context.MuteEvents)
            {
                foreach (var module in AnimWrapper.Modules)
                {
                    if (module != null) module.Cross(context, _crossedProgress, progress);
                }
            }
            _crossedProgress = progress;
        }
        #endregion

        // The layer weight by the blend curve (unless crossfading in) and every module's Sample at `progress` (share of the
        // duration, 0..1).
        private void Evaluate(float progress)
        {
            if (!FadesIn && _layer >= 0)
                _mixer.SetInputWeight(_layer, AnimWrapper.EvaluateWeight(progress));

            var context = Context;
            foreach (var module in AnimWrapper.Modules)
            {
                if (module != null) module.Sample(context, progress);
            }
        }

        /// <summary>
        /// The hand IK, item space, override-pose and compensation weights at the current moment by the wrapper's curves, faded
        /// to rest by its <see cref="BlendOutModule"/>; what the wrapper doesn't drive is at rest.
        /// </summary>
        internal DrivenWeights EvaluateDriven()
        {
            float progress = Progress;
            float curveProgress = _blendOut?.CurveProgress(progress) ?? progress;
            var driven = DrivenWeights.Rest;

            var ikCurves = AnimWrapper.IKCurves;
            if (ikCurves.Enabled)
            {
                driven.LeftHand = ikCurves.LeftHandWeightCurve.Evaluate(curveProgress);
                driven.RightHand = ikCurves.RightHandWeightCurve.Evaluate(curveProgress);
            }

            var spaceCurves = AnimWrapper.ItemSpaceCurves;
            if (spaceCurves.Enabled)
            {
                driven.ItemSpace = spaceCurves.MainToOverrideSpaceCurve.Evaluate(curveProgress);
                var compensation = spaceCurves.EvaluateCompensation(progress);
                driven.CompensationWeight = compensation.IsZero ? 0f : Mathf.Clamp01(driven.ItemSpace);
                driven.Compensation = compensation.Scaled(driven.CompensationWeight);
                if (spaceCurves.OverrideTransformPose)
                    driven.OverridePose = spaceCurves.DefaultToOverrideProfileCurve.Evaluate(curveProgress);
            }

            return _blendOut == null ? driven : DrivenWeights.Lerp(DrivenWeights.Rest, driven, _blendOut.Presence(progress));
        }

        // What holds for the whole run: the item's override pose, the modules' targets.
        private void Begin()
        {
            var context = Context;
            var spaceCurves = AnimWrapper.ItemSpaceCurves;
            _overridePoseSet = spaceCurves.Enabled && context.HeldItem != null && spaceCurves.OverrideTransformPose;
            if (_overridePoseSet)
                context.HeldItem.SetOverridePose(spaceCurves.OverrideTransformPose);

            foreach (var module in AnimWrapper.Modules)
            {
                if (module != null) module.Begin(context);
            }
        }

        // The run is over (its duration passed, or it goes early); may come twice: at the run's end, then as it is removed.
        private void End()
        {
            if (!_overridePoseSet) return;
            _overridePoseSet = false;
            Context.HeldItem?.SetOverridePose(null);
        }

        // The voice goes, its last state with it: once, from Remove — a hold keeps its modules' last state until replaced.
        private void EndModules()
        {
            var context = Context;
            foreach (var module in AnimWrapper.Modules)
            {
                if (module != null) module.End(context);
            }
        }

        #region Sampling
        /// <summary>Connects the wrapper for sampling (editor previews) on <paramref name="layer"/>: nothing runs on its own; drive it with <see cref="Sample"/>, finish with <see cref="EndSampling"/>.</summary>
        internal void BeginSampling(int layer)
        {
            _fadeInDuration = 0f;
            Attach(layer, 0f);
            Begin();
        }

        /// <summary>The wrapper at <paramref name="time"/> seconds of its <see cref="Duration"/>: the clip at that moment and everything the wrapper drives.</summary>
        /// <param name="blend">Apply the blend curve; false holds the layer at full weight (to see the clip itself around the blend's ends).</param>
        public void Sample(float time, bool blend = true)
        {
            Time = time;
            _playable.SetTime(time * _playable.GetSpeed());
            Evaluate(Progress);
            EvaluateDriven().Apply(Context);
            if (!blend) _mixer.SetInputWeight(_layer, 1f);
        }

        /// <summary>
        /// Fires the events playback passes going from <paramref name="fromTime"/> to <paramref name="toTime"/> seconds (in
        /// (from, to]; a negative <paramref name="fromTime"/> = from the start, events at 0 included). For previews while they
        /// play; jumping to a moment fires nothing.
        /// </summary>
        public void FireEvents(float fromTime, float toTime)
        {
            var duration = Duration;
            if (duration <= 0f) return;
            _crossedProgress = fromTime < 0f ? -1f : Mathf.Clamp01(fromTime / duration);
            CrossTo(Mathf.Clamp01(toTime / duration));
        }

        /// <summary>Disconnects a sampled wrapper and puts back the weights it drove (hands gripping, item in its main space).</summary>
        public void EndSampling()
        {
            Remove();
            DrivenWeights.Rest.Apply(Context);
            _sequencer.FlushCompletions();
        }
        #endregion

        #region Layer
        // Puts the playable on `layer` at `weight` with the wrapper's layer settings, leaving the layer it was on (if any).
        private void Attach(int layer, float weight)
        {
            Detach();
            _layer = layer;
            _mixer.ConnectInput(layer, _playable, 0, weight);
            _sequencer.ApplyLayerSettings(layer, AnimWrapper.Settings);
        }

        // Leaves its layer empty, back to the default settings.
        private void Detach()
        {
            if (_layer < 0) return;
            _mixer.SetInputWeight(_layer, 0f);
            _mixer.DisconnectInput(_layer);
            _sequencer.ResetLayer(_layer);
            _layer = -1;
        }
        #endregion
    }
}
