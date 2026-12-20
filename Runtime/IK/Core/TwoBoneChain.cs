using Unity.Mathematics;

namespace Hobbitowo.IK
{
    /// <summary>A two-bone chain's pose in world space: root (shoulder / hip), middle joint (elbow / knee) and tip (hand / foot). Input and output of <see cref="IKMath.SolveTwoBone"/>.</summary>
    public struct TwoBoneChain
    {
        public float3 RootPosition;
        public float3 MidPosition;
        public float3 TipPosition;
        public quaternion RootRotation;
        public quaternion MidRotation;
        public quaternion TipRotation;

        public float UpperLength => math.distance(RootPosition, MidPosition);
        public float LowerLength => math.distance(MidPosition, TipPosition);
        public float MaxReach => UpperLength + LowerLength;
    }
}
