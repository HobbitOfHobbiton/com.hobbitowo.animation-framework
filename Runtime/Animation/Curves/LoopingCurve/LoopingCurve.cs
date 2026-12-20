using System;
using UnityEngine;

namespace Hobbitowo.Animation.Curves
{
    /// <summary>
    /// A curve drawn over 0..1 that repeats: how often, from where and how strongly is set next to it, so one shape can be
    /// retuned without redrawing its keys. Time counts cycles of whatever drives it (a step, an animation's progress).
    /// </summary>
    [Serializable]
    public sealed class LoopingCurve
    {
        // The field names are saved in assets and read by the curve drawers and the animation preview.
        [SerializeField, Tooltip("Off = always 0.")]
        private bool _enabled = true;
        [SerializeField, Tooltip("One cycle, drawn over 0..1.")]
        private AnimationCurve _curve = new();
        [SerializeField, Range(-1f, 1f), Tooltip("Where in the curve it starts, as a share of a cycle.")]
        private float _phaseOffset;
        [SerializeField, Tooltip("Scales the value; negative flips it.")]
        private float _curveMultiplier = 1f;
        [SerializeField, Tooltip("How many times the curve runs while time goes from 0 to 1.")]
        private float _cycleMultiplier = 1f;

        public float Evaluate(float time) =>
            _enabled ? _curveMultiplier * _curve.Evaluate(WrapPhase(time * _cycleMultiplier + _phaseOffset)) : 0f;

        /// <summary>
        /// The place in the curve, 0..1, after <paramref name="cycles"/> cycles. A completed cycle is at its end (1), not at
        /// the next one's start: a curve that runs once has to finish on its last key.
        /// </summary>
        public static float WrapPhase(float cycles)
        {
            float phase = Mathf.Repeat(cycles, 1f);
            return phase == 0f && cycles > 0f ? 1f : phase;
        }
    }
}
