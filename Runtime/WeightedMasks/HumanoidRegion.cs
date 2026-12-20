using UnityEngine;
using UnityEngine.Animations;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// Coarse groups of humanoid muscles, finer than <see cref="AvatarMaskBodyPart"/>: the torso is split into
    /// spine / chest / upper chest and the head into neck / head, so a mask can ramp along the chain.
    /// </summary>
    public enum HumanoidRegion
    {
        Spine,
        Chest,
        UpperChest,
        Neck,
        Head,
        LeftArm,
        RightArm,
        LeftFingers,
        RightFingers,
        LeftLeg,
        RightLeg,
    }

    public static class HumanoidRegions
    {
        public const int Count = (int)HumanoidRegion.RightLeg + 1;

        /// <summary>The region a muscle belongs to.</summary>
        public static HumanoidRegion Of(MuscleHandle muscle) => muscle.humanPartDof switch
        {
            // BodyDof: Spine ×3, Chest ×3, UpperChest ×3 (front-back, left-right, roll).
            HumanPartDof.Body => (muscle.dof / 3) switch
            {
                0 => HumanoidRegion.Spine,
                1 => HumanoidRegion.Chest,
                _ => HumanoidRegion.UpperChest,
            },
            // HeadDof: Neck ×3 first, then head, eyes, jaw.
            HumanPartDof.Head => muscle.dof < 3 ? HumanoidRegion.Neck : HumanoidRegion.Head,
            HumanPartDof.LeftArm => HumanoidRegion.LeftArm,
            HumanPartDof.RightArm => HumanoidRegion.RightArm,
            HumanPartDof.LeftLeg => HumanoidRegion.LeftLeg,
            HumanPartDof.RightLeg => HumanoidRegion.RightLeg,
            >= HumanPartDof.LeftThumb and <= HumanPartDof.LeftLittle => HumanoidRegion.LeftFingers,
            _ => HumanoidRegion.RightFingers,
        };
    }
}
