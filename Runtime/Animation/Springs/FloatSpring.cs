using System;
using UnityEngine;

namespace Hobbitowo.Animation.Springs
{
    /// <summary>A number that follows a target on a damped spring. Starts at rest on 0; <see cref="Settle"/> puts it elsewhere.</summary>
    [Serializable]
    public sealed class FloatSpring
    {
        [SerializeField, Min(0f), Tooltip("How fast it swings, in radians per second. 0 = it never moves.")]
        private float frequency = 15f;
        [SerializeField, Min(0f), Tooltip("How fast the swing dies out: below 1 it overshoots, at 1 it arrives soonest without overshooting, above 1 it crawls.")]
        private float damping = 0.5f;

        private float _value;
        private float _velocity;

        public FloatSpring() { }

        public FloatSpring(float frequency, float damping)
        {
            this.frequency = frequency;
            this.damping = damping;
        }

        public float Value => _value;
        public float Velocity => _velocity;

        /// <summary>Advances toward <paramref name="target"/> and returns the new <see cref="Value"/>.</summary>
        public float Step(float target, float deltaTime)
        {
            DampedSpringMotion.Calculate(deltaTime, frequency, damping).Apply(ref _value, ref _velocity, target);
            return _value;
        }

        /// <summary>At rest on <paramref name="value"/> at once.</summary>
        public void Settle(float value)
        {
            _value = value;
            _velocity = 0f;
        }
    }
}
