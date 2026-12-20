using Hobbitowo.Animation.Targets;
using Hobbitowo.Animation.IK;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// What wrappers drive on the character besides their layer, shared by every playing voice: hand IK weights and the held
    /// item's space, override pose and compensation weights. Each voice gives its own values, the sequencer blends them as the
    /// voices replace each other, so an attack starting over the end of another doesn't snap the item.
    /// </summary>
    internal struct DrivenWeights
    {
        public float LeftHand;
        public float RightHand;
        public float ItemSpace;
        public float OverridePose;
        /// <summary>Already scaled by <see cref="CompensationWeight"/>.</summary>
        public HeldPoseCompensation Compensation;
        public float CompensationWeight;

        /// <summary>What holds without a wrapper: hands gripping, the item in its main space.</summary>
        public static DrivenWeights Rest => new() { LeftHand = 1f, RightHand = 1f };

        public static DrivenWeights Lerp(in DrivenWeights a, in DrivenWeights b, float t) => new()
        {
            LeftHand = Mathf.Lerp(a.LeftHand, b.LeftHand, t),
            RightHand = Mathf.Lerp(a.RightHand, b.RightHand, t),
            ItemSpace = Mathf.Lerp(a.ItemSpace, b.ItemSpace, t),
            OverridePose = Mathf.Lerp(a.OverridePose, b.OverridePose, t),
            Compensation = HeldPoseCompensation.Lerp(a.Compensation, b.Compensation, t),
            CompensationWeight = Mathf.Lerp(a.CompensationWeight, b.CompensationWeight, t),
        };

        public void Apply(PlayableRunnerContext context)
        {
            if (context.IK != null)
            {
                context.IK.SetHandWeight(HandSide.Left, LeftHand);
                context.IK.SetHandWeight(HandSide.Right, RightHand);
            }
            if (context.HeldItem is { } item)
            {
                item.UpdateSpaceWeight(ItemSpace);
                item.UpdateOverrideWeight(OverridePose);
                item.SetCompensation(Compensation, CompensationWeight);
            }
        }
    }
}
