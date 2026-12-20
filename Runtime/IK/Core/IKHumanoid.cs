using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>Bone lookups on a humanoid Animator, for setting solvers up (editor tools, one-time setup — not per frame).</summary>
    public static class IKHumanoid
    {
        public static bool TryGetLimb(Animator animator, HumanLimb limb, out Transform root, out Transform mid, out Transform tip)
        {
            root = mid = tip = null;
            if (!animator || !animator.isHuman) return false;

            (HumanBodyBones r, HumanBodyBones m, HumanBodyBones t) = limb switch
            {
                HumanLimb.LeftArm => (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
                HumanLimb.RightArm => (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
                HumanLimb.LeftLeg => (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                _ => (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot),
            };

            root = animator.GetBoneTransform(r);
            mid = animator.GetBoneTransform(m);
            tip = animator.GetBoneTransform(t);
            return root && mid && tip;
        }
    }
}
