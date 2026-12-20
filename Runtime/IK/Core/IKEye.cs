using System;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>An eye for <see cref="LookIK"/>: turned on its own toward the target after the head, within its limit.</summary>
    [Serializable]
    public class IKEye
    {
        [SerializeField] private Transform _transform;
        [SerializeField, Tooltip("The eye's look axis in its local space.")]
        private Vector3 _axis = Vector3.forward;
        [SerializeField, Range(0f, 1f)] private float _weight = 1f;
        [SerializeField, Range(0f, 90f), Tooltip("Most it may turn from its animated rotation, in degrees.")]
        private float _maxAngle = 30f;

        public IKEye() { }

        public IKEye(Transform transform, Vector3 axis, float maxAngle = 30f)
        {
            _transform = transform;
            _axis = axis;
            _maxAngle = maxAngle;
        }

        public Transform Transform
        {
            get => _transform;
            set => _transform = value;
        }

        public Vector3 Axis
        {
            get => _axis;
            set => _axis = value;
        }

        public float Weight
        {
            get => _weight;
            set => _weight = Mathf.Clamp01(value);
        }

        public float MaxAngle
        {
            get => _maxAngle;
            set => _maxAngle = Mathf.Clamp(value, 0f, 90f);
        }
    }
}
