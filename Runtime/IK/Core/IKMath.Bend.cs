using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Hobbitowo.IK
{
    public static partial class IKMath
    {
        /// <summary>
        /// A hint point for a two-bone chain whose bend is computed rather than authored. The direction starts from the body's
        /// <see cref="NaturalBend.Direction"/> (mirrored to the limb's side), turns toward the animated bend by
        /// <see cref="NaturalBend.AnimationWeight"/>, then toward the animated bend carried over to the tip's goal rotation by
        /// <see cref="NaturalBend.TipFollow"/>, then toward the reference by <see cref="NaturalBend.ReferenceWeight"/>, and is
        /// finally taken perpendicular to the root–goal line. False when no direction is defined (goal on the root, a direction
        /// along the line).
        /// </summary>
        /// <param name="chain">The pose the limb is in before the solve (animated, plus earlier solvers).</param>
        /// <param name="goalPosition">Where the tip is going.</param>
        /// <param name="tipRotation">The tip's rotation after the solve (the goal's, weighted).</param>
        public static bool TryNaturalHint(in TwoBoneChain chain, float3 goalPosition, quaternion tipRotation, in NaturalBend bend, out float3 hint)
        {
            hint = default;
            float3 root = chain.RootPosition;
            float3 toGoal = goalPosition - root;
            float distance = length(toGoal);
            if (distance < Epsilon) return false;
            float3 line = toGoal / distance;

            float3 bodyRight = rotate(bend.BodyRotation, right());
            float side = dot(root - bend.BodyPosition, bodyRight) < 0f ? -1f : 1f;
            float3 local = bend.Direction;
            float3 direction = normalizesafe(rotate(bend.BodyRotation, new float3(local.x * side, local.y, local.z)), -rotate(bend.BodyRotation, up()));

            float3 animatedBend = normalizesafe(ProjectOnPlane(chain.MidPosition - root, normalizesafe(chain.TipPosition - root)));
            if (lengthsq(animatedBend) > Epsilon)
            {
                direction = Toward(direction, animatedBend, bend.AnimationWeight);
                float3 carried = rotate(tipRotation, rotate(inverse(chain.TipRotation), animatedBend));
                direction = Toward(direction, carried, bend.TipFollow);
            }

            if (bend.ReferenceWeight > 0f)
            {
                float3 reference = normalizesafe(ProjectOnPlane(bend.Reference - root, line));
                if (lengthsq(reference) > Epsilon) direction = Toward(direction, reference, bend.ReferenceWeight);
            }

            float3 perpendicular = ProjectOnPlane(direction, line);
            if (lengthsq(perpendicular) < Epsilon) return false;

            hint = root + toGoal * 0.5f + normalize(perpendicular) * chain.UpperLength;
            return true;
        }

        private static float3 Toward(float3 from, float3 to, float t)
        {
            t = saturate(t);
            if (t <= 0f) return from;
            return t >= 1f ? to : normalizesafe(TurnToward(from, to, t), to);
        }
    }
}
