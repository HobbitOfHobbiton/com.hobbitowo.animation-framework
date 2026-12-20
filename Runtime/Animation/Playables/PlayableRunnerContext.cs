using System.Collections.Generic;
using System.Threading;
using Hobbitowo.Animation.IK;
using Hobbitowo.Animation.Targets;
using Hobbitowo.WeightedMasks;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// What a <see cref="PlayableRunner"/> is built from and what the wrappers it plays may drive. Filled in by the character
    /// before the runner is made; the runner and its wrapper modules read it, they don't own it.
    /// </summary>
    public class PlayableRunnerContext
    {
        #region Graph
        /// <summary>Debug name of the graph (Playables visualisers).</summary>
        public string Name { get; set; }
        public Animator Animator { get; set; }
        /// <summary>The bottom layer's controller; overrides are stacked over it (<see cref="ControllerLayer"/>).</summary>
        public RuntimeAnimatorController DefaultController { get; set; }
        public PlayableSequencerSettings SequencerSettings { get; set; }
        /// <summary>Mask of the pose and one-shot layers whose wrapper has none of its own.</summary>
        public AvatarMask DefaultMask { get; set; }
        /// <summary>Optional: wins over <see cref="DefaultMask"/>.</summary>
        public WeightedAvatarMask DefaultWeightedMask { get; set; }
        /// <summary>The owner's lifetime: once cancelled, every awaited animation and fade completes and the graph is left alone.</summary>
        public CancellationToken OwnerToken { get; set; }
        /// <summary>Wrapper events (sounds) don't fire while set; playback otherwise runs as usual (previews re-simulating a moment).</summary>
        public bool MuteEvents { get; set; }
        #endregion

        #region Driven by wrappers
        /// <summary>Optional: only needed by wrappers with IK curves.</summary>
        public IHandsIK IK { get; set; }

        /// <summary>Optional: only needed by wrappers with item space curves.</summary>
        public IHeldItemRig HeldItem
        {
            // A character torn down before its runner leaves a destroyed component here: that counts as none.
            get => _heldItem is Object component && !component ? null : _heldItem;
            set => _heldItem = value;
        }
        private IHeldItemRig _heldItem;

        private readonly Dictionary<AnimationTarget, IAnimationTarget> _targets = new();

        /// <summary>
        /// Registers what <see cref="AnimationTarget"/> <paramref name="key"/> means for this character (camera, prop, hand
        /// IK...) for curve modules to drive; register only what the character has. Bones come from the Animator and never
        /// need registering. Whoever owns a target that changes (the equipped item) registers it again on change.
        /// </summary>
        public void RegisterTarget(AnimationTarget key, IAnimationTarget target) => _targets[key] = target;

        public void ClearTarget(AnimationTarget key) => _targets.Remove(key);

        public bool TryGetTarget(AnimationTarget key, out IAnimationTarget target) => _targets.TryGetValue(key, out target);
        #endregion
    }
}
