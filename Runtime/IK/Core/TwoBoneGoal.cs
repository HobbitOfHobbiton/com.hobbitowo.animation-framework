using Unity.Mathematics;

namespace Hobbitowo.IK
{
    /// <summary>What a two-bone chain is asked to do. Weights are 0..1; a weight of 0 leaves that part of the pose as animated.</summary>
    public struct TwoBoneGoal
    {
        /// <summary>Where the tip should go.</summary>
        public float3 Position;
        /// <summary>The tip's world rotation, applied by <see cref="RotationWeight"/>.</summary>
        public quaternion Rotation;
        public float PositionWeight;
        public float RotationWeight;

        /// <summary>A point the middle joint bends toward (pole), applied by <see cref="HintWeight"/>; without one the animated bend plane is kept.</summary>
        public float3 Hint;
        public float HintWeight;

        /// <summary>Share of the chain's length (0..1) over which the tip eases into full extension instead of snapping straight; see <see cref="IKMath.SoftReach"/>. 0 = exact.</summary>
        public float Softness;
    }
}
