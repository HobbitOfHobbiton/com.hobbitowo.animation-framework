using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>Reusable scratch arrays between a list of <see cref="IKBone"/>s and <see cref="IKMath.SolveAim"/>.</summary>
    internal sealed class IKChainBuffer
    {
        private float3[] _positions = Array.Empty<float3>();
        private quaternion[] _rotations = Array.Empty<quaternion>();
        private float[] _weights = Array.Empty<float>();
        private float[] _limits = Array.Empty<float>();
        private int _count;

        public static bool IsValid(List<IKBone> bones)
        {
            if (bones == null || bones.Count == 0 || bones.Count > IKMath.MaxAimBones) return false;
            for (int i = 0; i < bones.Count; i++)
                if (bones[i] == null || !bones[i].Transform) return false;
            return true;
        }

        /// <summary>World rotation of bone <paramref name="index"/> as read (or as solved, after <see cref="Solve"/>).</summary>
        public quaternion Rotation(int index) => _rotations[index];

        public void Read(List<IKBone> bones)
        {
            _count = bones.Count;
            if (_positions.Length < _count)
            {
                _positions = new float3[_count];
                _rotations = new quaternion[_count];
                _weights = new float[_count];
                _limits = new float[_count];
            }

            for (int i = 0; i < _count; i++)
            {
                IKBone bone = bones[i];
                bone.Transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                _positions[i] = position;
                _rotations[i] = rotation;
                _weights[i] = bone.Weight;
                _limits[i] = bone.MaxAngle >= 180f ? math.PI : math.radians(bone.MaxAngle);
            }
        }

        public AimResult Solve(in AimGoal goal)
            => IKMath.SolveAim(_positions.AsSpan(0, _count), _rotations.AsSpan(0, _count),
                _weights.AsSpan(0, _count), _limits.AsSpan(0, _count), goal);

        /// <summary>Writes the solved rotations, root first.</summary>
        public void Write(List<IKBone> bones)
        {
            for (int i = 0; i < _count; i++)
                bones[i].Transform.rotation = _rotations[i];
        }
    }
}
