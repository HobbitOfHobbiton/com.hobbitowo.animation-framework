using Unity.Mathematics;

namespace Hobbitowo.IK
{
    /// <summary>How far a chain's goal was and how far the chain got toward it in the last solve — what a body-pull solver reads to decide how much to move the body.</summary>
    public struct IKReach
    {
        /// <summary>Root to the (weighted) goal, in world units.</summary>
        public float Distance;
        /// <summary>Root to where the tip was sent: <see cref="Distance"/> eased by soft reach and clamped to the chain.</summary>
        public float Reached;
        /// <summary>The chain's length fully extended.</summary>
        public float MaxReach;
        /// <summary>Unit direction from the root to the goal; zero when the goal sits on the root.</summary>
        public float3 Direction;

        /// <summary>How far the tip stayed short of the goal (0 when reached).</summary>
        public float Shortfall => math.max(0f, Distance - Reached);
        /// <summary>The goal's distance as a share of full extension (above 1 = out of reach).</summary>
        public float Demand => MaxReach > 0f ? Distance / MaxReach : 0f;
    }
}
