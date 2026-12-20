using System;
using UnityEngine;

namespace Hobbitowo.Animation.Springs
{
    /// <summary>A vector that follows a target, each axis on a <see cref="FloatSpring"/> of its own.</summary>
    [Serializable]
    public sealed class Vector3Spring
    {
        [SerializeField] private FloatSpring x = new();
        [SerializeField] private FloatSpring y = new();
        [SerializeField] private FloatSpring z = new();

        public Vector3 Value => new(x.Value, y.Value, z.Value);

        /// <summary>Advances toward <paramref name="target"/> and returns the new <see cref="Value"/>.</summary>
        public Vector3 Step(Vector3 target, float deltaTime) =>
            new(x.Step(target.x, deltaTime), y.Step(target.y, deltaTime), z.Step(target.z, deltaTime));

        /// <summary>At rest on <paramref name="value"/> at once.</summary>
        public void Settle(Vector3 value)
        {
            x.Settle(value.x);
            y.Settle(value.y);
            z.Settle(value.z);
        }
    }
}
