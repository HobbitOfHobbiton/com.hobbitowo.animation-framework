using System;
using Hobbitowo.Animation.Playables;
using UnityEngine;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>One play request on the animation preview's trigger timeline: <see cref="Wrapper"/> starts at <see cref="Time"/>.</summary>
    [Serializable]
    internal class AnimationPreviewTrigger
    {
        public float Time;
        public AnimationWrapper Wrapper;
        [Min(0.05f)] public float Speed = 1f;

        public bool IsPlayable => Wrapper && Wrapper.IsPlayable;
        /// <summary>Seconds its run takes at <see cref="Speed"/>.</summary>
        public float Duration => IsPlayable ? Wrapper.Duration / Mathf.Max(Speed, 0.05f) : 0f;
        public float End => Time + Duration;

        /// <summary>The wrapper's progress at <paramref name="time"/> on the timeline; null while it isn't running.</summary>
        public float? ProgressAt(float time)
        {
            const float tolerance = 0.0001f;
            if (!IsPlayable || time < Time - tolerance || time > End + tolerance) return null;
            return Mathf.Clamp01((time - Time) / Duration);
        }

        public AnimationPreviewTrigger Clone() => (AnimationPreviewTrigger)MemberwiseClone();
    }
}
