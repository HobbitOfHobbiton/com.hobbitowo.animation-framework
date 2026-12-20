using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Hobbitowo.Animation.RootMotion
{
    /// <summary>
    /// Editor-time reads of a clip's root motion, for data that warps it at run time (the animator can't tell in advance).
    /// Read from the curves the animator moves the character by: <c>MotionT</c>/<c>MotionQ</c> when the clip has them (its
    /// model names a root motion node), else <c>RootT</c>/<c>RootQ</c> (the body's centre of mass, which a roll or a crouch
    /// moves up and down while the motion node stays on the ground).
    /// <b>Humanoid clips are in normalized units:</b> multiply by <see cref="Animator.humanScale"/> for metres.
    /// </summary>
    public static class RootMotionClip
    {
#if UNITY_EDITOR
        /// <summary>
        /// The root motion the animator applies from the clip's start to <paramref name="normalizedEnd"/>: the motion
        /// curves' difference (see the class summary) — already in the character's frame (RootQ is the root's orientation,
        /// an FBX axis fix-up included, not the motion's frame) — with the axes baked into the pose zeroed. Humanoid:
        /// × <see cref="Animator.humanScale"/>.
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

            string t = Has(curves, "MotionT.") ? "MotionT" : "RootT";
            Vector3 Position(float time) => new(Sample(t + ".x", time), Sample(t + ".y", time), Sample(t + ".z", time));
            var motion = Position(clip.length * Mathf.Clamp01(normalizedEnd)) - Position(0f);
            if (settings.loopBlendPositionY) motion.y = 0f;
            if (settings.loopBlendPositionXZ) motion.x = motion.z = 0f;
            return motion;
        }

        /// <summary>
        /// The clip's turn about the vertical from its start to <paramref name="normalizedEnd"/>, degrees (+ = right):
        /// the motion rotation curves' change (MotionQ, else RootQ), measured in the animation's space (an FBX axis fix-up cancels out). 0 when the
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
                return property.EndsWith(".w") ? 1f : 0f;
            }

            string q = Has(curves, "MotionQ.") ? "MotionQ" : "RootQ";
            Quaternion Rotation(float time) =>
                Quaternion.Normalize(new Quaternion(Sample(q + ".x", time), Sample(q + ".y", time), Sample(q + ".z", time), Sample(q + ".w", time)));
            var turn = Rotation(clip.length * Mathf.Clamp01(normalizedEnd)) * Quaternion.Inverse(Rotation(0f));
            return RootMotionWarp.Yaw(turn);
        }

        private static bool Has(EditorCurveBinding[] curves, string prefix)
        {
            foreach (var binding in curves)
                if (binding.path == "" && binding.propertyName.StartsWith(prefix)) return true;
            return false;
        }
#endif
    }
}
