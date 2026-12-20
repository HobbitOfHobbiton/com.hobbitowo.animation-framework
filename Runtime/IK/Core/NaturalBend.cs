using Unity.Mathematics;

namespace Hobbitowo.IK
{
    /// <summary>
    /// How a two-bone chain's bend direction (elbow / knee) is computed instead of taken from an authored hint; see
    /// <see cref="IKMath.TryNaturalHint"/>. Directions are unit or zero; weights 0..1.
    /// </summary>
    public struct NaturalBend
    {
        /// <summary>The body the limb hangs off (chest for arms, pelvis for legs): its position decides which side is "out".</summary>
        public float3 BodyPosition;
        /// <summary>The body's frame: x right, y up, z forward.</summary>
        public quaternion BodyRotation;
        /// <summary>The bend direction with nothing else to go by, in the body frame; x points away from the body's centre line (mirrored per side).</summary>
        public float3 Direction;

        /// <summary>How far the animated bend direction pulls it.</summary>
        public float AnimationWeight;
        /// <summary>How far it follows the tip's goal rotation: the animated bend, kept relative to the animated tip, carried over to the goal's rotation — a twisted wrist swings the elbow round.</summary>
        public float TipFollow;

        /// <summary>An authored point the bend is pulled toward last (an item's bend goal), by <see cref="ReferenceWeight"/>.</summary>
        public float3 Reference;
        public float ReferenceWeight;
    }
}
