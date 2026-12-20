using System;
using UnityEngine;

namespace Hobbitowo.Animation.Springs
{
    /// <summary>
    /// Follows an input scaled per axis: how strongly, and which way, something reacts to a motion (a camera leaning into the
    /// velocity, an item lagging behind the view).
    /// </summary>
    [Serializable]
    public sealed class ScaledVector3Spring
    {
        [SerializeField, Tooltip("The input is multiplied by this per axis; negative leans the other way.")]
        private Vector3 multiplier = Vector3.one;
        // Saved under these names in prefabs and in prefab overrides.
        [SerializeField] private FloatSpring xSpring = new();
        [SerializeField] private FloatSpring ySpring = new();
        [SerializeField] private FloatSpring zSpring = new();

        /// <summary>Advances toward the scaled <paramref name="input"/> and returns the new value.</summary>
        public Vector3 Step(Vector3 input, float deltaTime)
        {
            var target = Vector3.Scale(input, multiplier);
            return new Vector3(xSpring.Step(target.x, deltaTime), ySpring.Step(target.y, deltaTime), zSpring.Step(target.z, deltaTime));
        }

        /// <summary>At rest on the scaled <paramref name="input"/> at once; returns it.</summary>
        public Vector3 Settle(Vector3 input)
        {
            var target = Vector3.Scale(input, multiplier);
            xSpring.Settle(target.x);
            ySpring.Settle(target.y);
            zSpring.Settle(target.z);
            return target;
        }
    }
}
