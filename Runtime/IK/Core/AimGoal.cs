using Unity.Mathematics;

namespace Hobbitowo.IK
{
    /// <summary>What an aim chain is asked to do; see <see cref="IKMath.SolveAim"/>. Angles in radians.</summary>
    public struct AimGoal
    {
        /// <summary>The point to aim at.</summary>
        public float3 Target;
        /// <summary>0..1: how far the aim turns from the animated direction toward the target.</summary>
        public float Weight;

        /// <summary>The pointer's aim axis in the last bone's frame.</summary>
        public float3 LocalAxis;
        /// <summary>The pointer's origin in the last bone's frame (zero = the last bone itself).</summary>
        public float3 LocalOffset;

        /// <summary>A point the pointer's <see cref="LocalPoleAxis"/> rolls toward, about the aim axis (keeps a gun or a head upright).</summary>
        public float3 Pole;
        public float PoleWeight;
        /// <summary>The axis that should face the pole, in the last bone's frame.</summary>
        public float3 LocalPoleAxis;

        /// <summary>Passes over the chain (1 is exact without a pointer offset or limits; 2–3 converge with them).</summary>
        public int Iterations;

        /// <summary>The weight fades out while the angle between the animated aim and the target grows from <see cref="FadeStart"/> to <see cref="FadeEnd"/> — a target behind doesn't wrench the chain round, and the side it would turn to can't flip. Equal values = a hard cut; π, π = never.</summary>
        public float FadeStart;
        public float FadeEnd;
    }
}
