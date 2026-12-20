using System;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Where a solver aims: a pose set from code (<see cref="Set(Vector3, Quaternion)"/>, kept until <see cref="Clear"/>) wins over
    /// the assigned Transform. Code that computes its goals each frame (a held item's grip) sets it before the rig solves; authored
    /// setups just assign a Transform.
    /// </summary>
    [Serializable]
    public class IKTarget
    {
        [SerializeField] private Transform _transform;

        [NonSerialized] private bool _overridden;
        [NonSerialized] private Vector3 _position;
        [NonSerialized] private Quaternion _rotation = Quaternion.identity;

        public Transform Transform
        {
            get => _transform;
            set => _transform = value;
        }

        /// <summary>A pose from code is in use.</summary>
        public bool IsOverridden => _overridden;

        /// <summary>There is something to aim at.</summary>
        public bool IsSet => _overridden || _transform;

        public void Set(Vector3 position, Quaternion rotation)
        {
            _position = position;
            _rotation = rotation;
            _overridden = true;
        }

        /// <summary>Position only; the rotation stays what was set last (identity at first).</summary>
        public void Set(Vector3 position) => Set(position, _rotation);

        /// <summary>Back to the Transform (or to nothing).</summary>
        public void Clear() => _overridden = false;

        public bool TryGet(out Vector3 position, out Quaternion rotation)
        {
            if (_overridden)
            {
                position = _position;
                rotation = _rotation;
                return true;
            }

            if (_transform)
            {
                _transform.GetPositionAndRotation(out position, out rotation);
                return true;
            }

            position = default;
            rotation = Quaternion.identity;
            return false;
        }
    }
}
