using System.Collections.Generic;
using Hobbitowo.Inspector;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// One playable animation: a clip plus everything driven over its progress (blend, hand IK, item space, modules).
    /// The clip is optional — without one the wrapper is *curves-only*: it runs for <see cref="Length"/> seconds, owns a
    /// voice like any other but adds no pose (its layer stays empty), so only its curves and modules move anything.
    /// </summary>
    [CreateAssetMenu(menuName = "Hobbitowo/Animation/AnimationWrapper", fileName = "AnimationWrapper")]
    public class AnimationWrapper : ScriptableObject
    {
        [field: SerializeField, Tooltip("Optional. Empty = a curves-only wrapper that runs for Length seconds and adds no pose.")]
        public AnimationClip Clip { get; private set; }
        [field: SerializeField, Min(0f), Tooltip("Seconds at speed 1 of a wrapper without a clip (a clip's own length wins).")]
        public float Length { get; private set; } = 1f;
        [field: SerializeField] public AnimationSettings Settings { get; private set; }
        [field: SerializeField] public AnimationCurve BlendCurve { get; private set; } = new(new Keyframe(0, 0), new Keyframe(0.5f, 1), new Keyframe(1, 0));

        [field: SerializeField] public IKCurveData IKCurves { get; private set; } = new();
        [field: SerializeField] public ItemSpaceCurveData ItemSpaceCurves { get; private set; } = new();

        /// <summary>Embedded in this asset (each wrapper owns its modules; copying the wrapper copies them).</summary>
        [field: SerializeReference, ReferencePicker(typeof(AnimationWrapperModule))]
        public List<AnimationWrapperModule> Modules { get; private set; } = new();

        public bool HasClip => Clip;
        /// <summary>It has a clip, or a length to run curves-only.</summary>
        public bool IsPlayable => HasClip || Length > 0f;
        /// <summary>Seconds one run takes at its speed (0 when not playable).</summary>
        public float Duration => IsPlayable ? (HasClip ? Clip.length : Length) / Settings.Speed : 0f;
        /// <summary>Frames per second for stepping through it: the clip's, else 30, times its speed.</summary>
        public float FrameRate => (HasClip ? Clip.frameRate : 30f) * Settings.Speed;

        /// <summary>The wrapper's early finish, if it has one (<see cref="BlendOutModule"/>; one-shots only).</summary>
        public BlendOutModule BlendOut => Settings.IsOneShot && TryGetModule(out BlendOutModule module) ? module : null;

        /// <summary>The first module of type <typeparamref name="T"/>.</summary>
        public bool TryGetModule<T>(out T module) where T : AnimationWrapperModule
        {
            foreach (var candidate in Modules)
            {
                if (candidate is not T match) continue;
                module = match;
                return true;
            }
            module = null;
            return false;
        }

        /// <summary>The layer weight at <paramref name="progress"/>: the blend curve, faded by <see cref="BlendOut"/>.</summary>
        public float EvaluateWeight(float progress)
        {
            var blendOut = BlendOut;
            return blendOut == null
                ? BlendCurve.Evaluate(progress)
                : BlendCurve.Evaluate(blendOut.CurveProgress(progress)) * blendOut.Presence(progress);
        }
    }
}
