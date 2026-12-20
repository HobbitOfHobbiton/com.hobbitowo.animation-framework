namespace Hobbitowo.Animation.Targets
{
    /// <summary>
    /// What places a character's held item. A wrapper with item space curves tells it how the item follows the animation; the
    /// rig decides how that mixes with the item's own motion. The weights come every frame, already blended between the
    /// playing animations.
    /// </summary>
    public interface IHeldItemRig
    {
        /// <summary>0 = the item stays in camera space, 1 = it sits in the animated holding hand.</summary>
        void UpdateSpaceWeight(float weight);

        /// <summary>The pose that <see cref="UpdateOverrideWeight"/> mixes in; null = none.</summary>
        void SetOverridePose(HeldPoseAsset pose);

        /// <summary>How far the item has gone from its own pose to the override pose, 0..1.</summary>
        void UpdateOverrideWeight(float weight);

        /// <summary>First-person fit of the animated hands and item, already scaled by <paramref name="weight"/> (0..1).</summary>
        void SetCompensation(HeldPoseCompensation compensation, float weight);
    }
}
