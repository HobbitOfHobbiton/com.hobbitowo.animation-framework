using System;
using UnityEngine;

namespace Hobbitowo.Animation.Curves
{
    /// <summary>A vector over time, each axis on a <see cref="LoopingCurve"/> of its own: an offset or Euler angles.</summary>
    [Serializable]
    public sealed class Curve3D
    {
        // The field names are saved in assets and read by the curve drawers and the animation preview.
        [SerializeField] private LoopingCurve _xCurve = new();
        [SerializeField] private LoopingCurve _yCurve = new();
        [SerializeField] private LoopingCurve _zCurve = new();

        /// <param name="time">In cycles: 0..1 is one pass, before each axis applies its own cycles and phase.</param>
        public Vector3 Evaluate(float time) => new(_xCurve.Evaluate(time), _yCurve.Evaluate(time), _zCurve.Evaluate(time));
    }
}
