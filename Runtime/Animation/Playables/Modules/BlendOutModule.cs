using Hobbitowo.Inspector;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// Finishes a one-shot wrapper early: its run completes at the start of <see cref="Range"/> — whoever awaits it goes on
    /// (the next attack, a block...) — and what is left of it fades out over the range, then goes. For clips that spend their
    /// second half returning to idle. Within the range the wrapper's weight curves (blend, hand IK, item space) are held at
    /// their values from its start and faded to rest, replacing their own tails; the clip, modules and events run on.
    /// Only data: <see cref="PlayableAnimation"/> applies it. Ignored by holds (Blend Out On Finished off).
    /// </summary>
    [System.Serializable]
    public class BlendOutModule : AnimationWrapperModule
    {
        [field: SerializeField, MinMaxSlider(0f, 1f), Tooltip("Progress (0..1) the wrapper blends out in: at the start its run counts as finished (the next action may begin), at the end it is gone. Both ends equal = cut there.")]
        public MinMaxFloat Range { get; private set; } = new(0.6f, 1f);

        /// <summary>What is left of the wrapper at <paramref name="progress"/>: 1 up to the range, 0 from its end on.</summary>
        public float Presence(float progress)
        {
            if (progress >= Range.max) return 0f;
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Range.min, Range.max, progress));
        }

        /// <summary>The progress weight curves are read at: <paramref name="progress"/>, held at the range's start within it.</summary>
        public float CurveProgress(float progress) => Mathf.Min(progress, Range.min);
    }
}
