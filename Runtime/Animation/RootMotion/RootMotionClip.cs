using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Hobbitowo.Animation.RootMotion
{
    /// <summary>Editor-time reads of a clip's root motion, for data that warps it at run time (the animator can't tell in advance).</summary>
    public static class RootMotionClip
    {
#if UNITY_EDITOR
        /// <summary>
        /// The root motion the animator applies from the clip's start to <paramref name="normalizedEnd"/>: the RootT
        /// curves' difference — already in the character's frame (RootQ is the root's orientation, an FBX axis
        /// fix-up included, not the motion's frame) — with the axes baked into the pose zeroed.
        /// </summary>
        public static Vector3 Displacement(AnimationClip clip, float normalizedEnd)
        {
            if (clip == null) return Vector3.zero;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            var curves = AnimationUtility.GetCurveBindings(clip);

            float Sample(string property, float time)
            {
                foreach (var binding in curves)
                    if (binding.path == "" && binding.propertyName == property)
                        return AnimationUtility.GetEditorCurve(clip, binding).Evaluate(time);
                return 0f;
            }

            Vector3 Position(float time) => new(Sample("RootT.x", time), Sample("RootT.y", time), Sample("RootT.z", time));
            var motion = Position(clip.length * Mathf.Clamp01(normalizedEnd)) - Position(0f);
            if (settings.loopBlendPositionY) motion.y = 0f;
            if (settings.loopBlendPositionXZ) motion.x = motion.z = 0f;
            return motion;
        }

        /// <summary>
        /// The clip's turn about the vertical from its start to <paramref name="normalizedEnd"/>, degrees (+ = right):
        /// the RootQ curves' change, measured in the animation's space (an FBX axis fix-up cancels out). 0 when the
        /// rotation is baked into the pose.
        /// </summary>
        public static float Yaw(AnimationClip clip, float normalizedEnd)
        {
            if (clip == null) return 0f;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            if (settings.loopBlendOrientation) return 0f;
            var curves = AnimationUtility.GetCurveBindings(clip);

            float Sample(string property, float time)
            {
                foreach (var binding in curves)
                    if (binding.path == "" && binding.propertyName == property)
                        return AnimationUtility.GetEditorCurve(clip, binding).Evaluate(time);
                return property == "RootQ.w" ? 1f : 0f;
            }

            Quaternion Rotation(float time) =>
                Quaternion.Normalize(new Quaternion(Sample("RootQ.x", time), Sample("RootQ.y", time), Sample("RootQ.z", time), Sample("RootQ.w", time)));
            var turn = Rotation(clip.length * Mathf.Clamp01(normalizedEnd)) * Quaternion.Inverse(Rotation(0f));
            return RootMotionWarp.Yaw(turn);
        }
#endif
    }
}
