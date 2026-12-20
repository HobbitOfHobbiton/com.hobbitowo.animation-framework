using System;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>A bone in a chain solver (aim, look): its share of the rotation and how far it may turn from its animated pose.</summary>
    [Serializable]
    public class IKBone
    {
        [SerializeField] private Transform _transform;
        [SerializeField, Min(0f), Tooltip("Share of the chain's rotation this bone takes, relative to the others (the last weighted bone closes the gap).")]
        private float _weight = 1f;
        [SerializeField, Range(0f, 180f), Tooltip("Most it may turn from its animated rotation, in degrees (180 = free). What it can't take falls to the bones after it.")]
        private float _maxAngle = 180f;

        public IKBone() { }

        public IKBone(Transform transform, float weight = 1f, float maxAngle = 180f)
        {
            _transform = transform;
            _weight = weight;
            _maxAngle = maxAngle;
        }

        public Transform Transform
        {
            get => _transform;
            set => _transform = value;
        }

        public float Weight
        {
            get => _weight;
            set => _weight = Mathf.Max(0f, value);
        }

        public float MaxAngle
        {
            get => _maxAngle;
            set => _maxAngle = Mathf.Clamp(value, 0f, 180f);
        }
    }
}
