using Hobbitowo.Inspector;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>How many voices a <see cref="PlayableRunner"/> keeps and how they crossfade (rules: <see cref="PlayableSequencer"/>).</summary>
    [CreateAssetMenu(menuName = "Hobbitowo/Animation/PlayableSequencerSettings")]
    public class PlayableSequencerSettings : ScriptableObject
    {
        /// <summary>Top-mixer layers under the voices: 0 = controllers, 1 = pose layer.</summary>
        public const int LockedLayers = 2;

        [SerializeField, Range(1, 3), Tooltip("Voice layers. With every one taken, a new voice cuts the oldest.")]
        private int voiceCapacity = 2;

        [SerializeField, Range(0f, 1f), Tooltip("A voice's crossfade as a share of its duration.")]
        private float crossfadeRatio = 0.1f;

        [SerializeField, MinMaxSlider(0f, 1f), Tooltip("Seconds a hold may take to crossfade in (the average of both voices' crossfades, clamped).")]
        private MinMaxFloat holdCrossfade = new(0.1f, 0.5f);

        [SerializeField, Tooltip("Crossfade progress (0..1) to weight.")]
        private AnimationCurve crossfadeCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        public int VoiceCapacity => voiceCapacity;
        public int LayerCount => LockedLayers + voiceCapacity;

        /// <summary>How long a voice of <paramref name="duration"/> seconds takes to fade out under a newer one, or when stopped.</summary>
        public float Crossfade(float duration) => duration * crossfadeRatio;

        /// <summary>How long a hold takes to fade in over a voice: the average of both crossfades within the hold range.</summary>
        public float HoldCrossfade(float belowCrossfade, float holdCrossfade)
            => Mathf.Clamp((belowCrossfade + holdCrossfade) * 0.5f, this.holdCrossfade.min, this.holdCrossfade.max);

        /// <summary>Weight of a crossfade <paramref name="progress"/> of the way in (0..1, clamped).</summary>
        public float CrossfadeWeight(float progress) => crossfadeCurve.Evaluate(Mathf.Clamp01(progress));
    }
}
