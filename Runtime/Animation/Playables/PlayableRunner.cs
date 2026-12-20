using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Hobbitowo.Animation.Targets;
using Hobbitowo.WeightedMasks;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// A character's animation graph, evaluated by hand. Top mixer layers: 0 = <see cref="Controllers"/> (the default
    /// controller with override controllers over it), 1 = the pose layer, then the one-shot voices of the
    /// <see cref="PlayableSequencer"/>. Nothing moves on its own: every fade and clip advances in
    /// <see cref="UpdateGraph(float)"/>, so the same calls and deltas always give the same pose.
    /// </summary>
    public class PlayableRunner
    {
        private readonly PlayableRunnerContext _context;
        private readonly PlayableGraph _graph;
        private readonly ILayerMixer _topMixer;
        private readonly ControllerLayer _controllers;
        private readonly PlayableSequencer _sequencer;
        private float _previousUpdateTime;
        private bool _destroyed;

        public PlayableRunnerContext Context => _context;
        public ControllerLayer Controllers => _controllers;
        /// <summary>The default controller, to read its state; set parameters through <see cref="SetFloat"/> and the like, which reach the overrides too.</summary>
        public AnimatorControllerPlayable DefaultControllerPlayable => _controllers.DefaultPlayable;
        /// <summary>The one-shot voices, oldest (lowest layer) first.</summary>
        public IReadOnlyList<PlayableAnimation> Voices => _sequencer.Voices;

        public PlayableRunner(PlayableRunnerContext context)
        {
            _context = context;
            _graph = PlayableGraph.Create($"{context.Name}_Graph");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            // Weighted (per-muscle) masks on humanoids, Unity's layer mixer otherwise. Nothing upstream of it may be a
            // Unity layer mixer with a Root-off AvatarMask: a job doesn't see such a layer (see Animation Jobs Primer 5c).
            _topMixer = LayerMixer.Create(_graph, context.Animator, context.SequencerSettings.LayerCount);
            AnimationPlayableOutput.Create(_graph, "Output", context.Animator).SetSourcePlayable(_topMixer.Playable);

            _controllers = new ControllerLayer(_graph, context.DefaultController, context.OwnerToken);
            _topMixer.ConnectInput(0, _controllers.Output, 0, 1f);
            _sequencer = new PlayableSequencer(this, context, _topMixer);

            // A runner made mid-game must not fast-forward its controllers by the whole session on the first update.
            _previousUpdateTime = Time.time;
            _graph.Play();
        }

        /// <summary><see cref="UpdateGraph(float)"/> by the game time since the last update.</summary>
        public void UpdateGraph() => UpdateGraph(Time.time - _previousUpdateTime);

        /// <summary>
        /// Moves voices and controller fades on by <paramref name="deltaTime"/>, then evaluates the graph by it (0 = the
        /// current moment again: previews).
        /// </summary>
        public void UpdateGraph(float deltaTime)
        {
            if (_destroyed) return;
            _sequencer.Advance(deltaTime);
            _controllers.Advance(deltaTime);
            _topMixer.SyncMasks();
            _graph.Evaluate(deltaTime);
            _previousUpdateTime = Time.time;

            // Last: an awaiter resuming here may play, stop or even destroy this runner.
            _controllers.FlushCompletions();
            if (!_destroyed) _sequencer.FlushCompletions();
        }

        /// <summary>Completes every awaited animation and fade, then frees the graph. Safe to call twice.</summary>
        public void Destroy()
        {
            if (_destroyed) return;
            _destroyed = true;
            _sequencer.Destroy();
            _controllers.Destroy();
            if (_graph.IsValid()) _graph.Destroy();
            _topMixer.Dispose();
        }

        #region Controllers
        /// <summary>Fades <paramref name="overrideController"/> in over the default controller and any override playing; completes at full weight.</summary>
        public UniTask PlayBottomOverride(RuntimeAnimatorController overrideController, float blendDuration)
            => _controllers.Play(overrideController, blendDuration);

        /// <summary>Puts <paramref name="overrideController"/> at full weight at once, replacing any; null removes them. For previews and snaps.</summary>
        public void SetBottomOverride(RuntimeAnimatorController overrideController) => _controllers.Set(overrideController);

        /// <summary>Fades every override out from where it is; completes once they are gone.</summary>
        public UniTask StopBottomOverride(float blendDuration) => _controllers.Stop(blendDuration);

        public void ForceStopBottomOverride() => _controllers.ForceStop();

        /// <summary>Sets the parameter on every controller of the bottom layer that has it, and on overrides played later.</summary>
        public void SetFloat(int nameHash, float value) => _controllers.SetFloat(nameHash, value);
        /// <inheritdoc cref="SetFloat"/>
        public void SetInteger(int nameHash, int value) => _controllers.SetInteger(nameHash, value);
        /// <inheritdoc cref="SetFloat"/>
        public void SetBool(int nameHash, bool value) => _controllers.SetBool(nameHash, value);
        /// <summary>The weight of an Animator Controller layer, on every controller of the bottom layer that has it.</summary>
        public void SetLayerWeight(int layerIndex, float weight) => _controllers.SetLayerWeight(layerIndex, weight);
        #endregion

        #region Voices and pose layer
        /// <summary>Plays <paramref name="animWrapper"/> as the newest voice; completes when its run ends.</summary>
        public UniTask PlayAnimation(AnimationWrapper animWrapper, float speedMultiplier = 1.0f)
        {
            if (!animWrapper)
            {
                Debug.LogWarning("PlayableRunner.PlayAnimation: no wrapper given.");
                return UniTask.CompletedTask;
            }
            return _sequencer.Play(animWrapper, speedMultiplier);
        }

        /// <summary>Fades every voice out; completes once they are gone. The pose layer stops at once.</summary>
        public UniTask StopQueuedAnimations() => _sequencer.StopAll();

        /// <summary>Cuts every voice and the pose layer at once.</summary>
        public void ForceStopQueuedAnimations() => _sequencer.ForceStopAll();

        /// <summary>Holds <paramref name="animationWrapper"/>'s clip on the pose layer (an item's idle pose), replacing the one there.</summary>
        public void PlayPoseLayer(AnimationWrapper animationWrapper)
        {
            if (!animationWrapper) return;
            _sequencer.PlayPoseLayer(animationWrapper);
        }

        public void StopPoseLayer() => _sequencer.StopPoseLayer();
        #endregion

        #region Previews
        /// <summary>
        /// Attaches <paramref name="animationWrapper"/> on the first one-shot layer for sampling (editor previews): nothing plays
        /// on its own — call <see cref="PlayableAnimation.Sample"/>, then <see cref="UpdateGraph(float)"/>; finish with
        /// <see cref="PlayableAnimation.EndSampling"/>. Don't mix with queued playback on the same runner.
        /// </summary>
        public PlayableAnimation BeginSampling(AnimationWrapper animationWrapper) => _sequencer.BeginSampling(animationWrapper);

        /// <summary>
        /// Back to the start for previews replaying a timeline: voices cut, the pose layer rewound, controller fades at their
        /// ends and every controller restarted in its default state with default parameters. The pose and the overrides stay.
        /// </summary>
        public void ResetPlayback()
        {
            _sequencer.ForceStopVoices();
            _sequencer.RewindPoseLayer();
            _controllers.Restart();
        }
        #endregion

        #region Targets
        /// <summary>Shortcut to <see cref="PlayableRunnerContext.RegisterTarget"/>.</summary>
        public void RegisterTarget(AnimationTarget key, IAnimationTarget target) => _context.RegisterTarget(key, target);
        public void ClearTarget(AnimationTarget key) => _context.ClearTarget(key);
        #endregion
    }
}
