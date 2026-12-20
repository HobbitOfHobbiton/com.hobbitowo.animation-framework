using System;
using Unity.Mathematics;
using static Unity.Mathematics.math;
using Quat = Unity.Mathematics.quaternion;

namespace Hobbitowo.IK
{
    public static partial class IKMath
    {
        /// <summary>The most bones an aim chain may have (scratch space lives on the stack).</summary>
        public const int MaxAimBones = 32;

        /// <summary>
        /// Turns a bone chain (root first, each bone a descendant of the previous) so a pointer carried by the last bone aims at
        /// <see cref="AimGoal.Target"/>. Each pass walks root → tip and gives every bone its share of the rotation still missing
        /// (<c>weight / sum of the weights from here on</c>, so the last weighted bone closes the gap), clamped to the bone's own
        /// angle limit, measured from its animated rotation relative to the previous listed bone — whatever a bone can't take
        /// falls to the bones after it. A pointer offset from the bones (a gun beside the spine) converges over the passes.
        /// The pole rolls the last bone about the aim so the pointer's pole axis faces it. Fixed pass count, no tolerance loop.
        /// </summary>
        /// <param name="positions">World positions, written back.</param>
        /// <param name="rotations">World rotations, written back — apply them root first.</param>
        /// <param name="weights">Share of the rotation per bone (any scale, ≤ 0 = takes none).</param>
        /// <param name="limits">Per-bone maximum turn in radians (π or more = free).</param>
        public static AimResult SolveAim(Span<float3> positions, Span<quaternion> rotations, ReadOnlySpan<float> weights,
            ReadOnlySpan<float> limits, in AimGoal goal)
        {
            int count = positions.Length;
            if (count == 0 || count > MaxAimBones || rotations.Length != count || weights.Length != count || limits.Length != count)
                return default;

            int last = count - 1;
            float3 origin = PointerOrigin(positions, rotations, goal);
            float3 direction = PointerDirection(rotations, goal);
            float3 toTarget = goal.Target - origin;
            float targetDistance = length(toTarget);
            if (targetDistance < Epsilon || lengthsq(direction) < Epsilon) return default;

            float angleToTarget = acos(clamp(dot(normalize(direction), toTarget / targetDistance), -1f, 1f));
            float weight = saturate(goal.Weight) * Fade(angleToTarget, goal.FadeStart, goal.FadeEnd);
            var result = new AimResult { Weight = weight, Error = angleToTarget };
            if (weight <= 0f) return result;

            // The weight turns the aim part of the way: solve fully toward a stand-in target on that direction.
            float3 target = origin + normalize(TurnToward(direction, toTarget, weight)) * targetDistance;
            float poleWeight = saturate(goal.PoleWeight) * weight;

            Span<quaternion> rest = stackalloc quaternion[count];
            Span<float> remainingWeight = stackalloc float[count];
            float sum = 0f;
            for (int i = last; i >= 0; i--)
            {
                rest[i] = Relative(rotations, i);
                sum += max(0f, weights[i]);
                remainingWeight[i] = sum;
            }

            int passes = max(1, goal.Iterations);
            for (int pass = 0; pass < passes; pass++)
            {
                if (poleWeight > 0f) Roll(positions, rotations, rest, limits, goal, poleWeight);

                for (int i = 0; i < count; i++)
                {
                    float w = max(0f, weights[i]);
                    if (w <= 0f) continue;

                    float3 o = PointerOrigin(positions, rotations, goal);
                    float3 d = PointerDirection(rotations, goal);
                    quaternion missing = FromTo(d, target - o);
                    RotateBone(positions, rotations, i, slerp(Quat.identity, missing, w / remainingWeight[i]));
                    ClampBone(positions, rotations, rest, limits, i);
                }
            }

            float3 finalOrigin = PointerOrigin(positions, rotations, goal);
            float3 finalDirection = normalize(PointerDirection(rotations, goal));
            result.Error = acos(clamp(dot(finalDirection, normalizesafe(target - finalOrigin)), -1f, 1f));
            return result;
        }

        /// <summary>1 below <paramref name="start"/>, 0 past <paramref name="end"/>, smooth between (all radians).</summary>
        public static float Fade(float angle, float start, float end)
        {
            if (end <= start) return angle <= start ? 1f : 0f;
            return 1f - smoothstep(start, end, angle);
        }

        private static float3 PointerOrigin(Span<float3> positions, Span<quaternion> rotations, in AimGoal goal)
        {
            int last = positions.Length - 1;
            return positions[last] + rotate(rotations[last], goal.LocalOffset);
        }

        private static float3 PointerDirection(Span<quaternion> rotations, in AimGoal goal)
            => rotate(rotations[rotations.Length - 1], goal.LocalAxis);

        // A bone's rotation relative to the previous listed bone (unlisted bones in between are rigid in this solve); the first
        // bone's parent never moves here, so its world rotation stands in.
        private static quaternion Relative(Span<quaternion> rotations, int index)
            => index == 0 ? rotations[0] : mul(inverse(rotations[index - 1]), rotations[index]);

        // Turns bone `index` by the world rotation `r` about its own position; every later bone rides along.
        private static void RotateBone(Span<float3> positions, Span<quaternion> rotations, int index, quaternion r)
        {
            float3 pivot = positions[index];
            rotations[index] = normalize(mul(r, rotations[index]));
            for (int j = index + 1; j < positions.Length; j++)
            {
                positions[j] = pivot + rotate(r, positions[j] - pivot);
                rotations[j] = normalize(mul(r, rotations[j]));
            }
        }

        private static void ClampBone(Span<float3> positions, Span<quaternion> rotations, Span<quaternion> rest, ReadOnlySpan<float> limits, int index)
        {
            if (limits[index] >= PI) return;

            quaternion delta = mul(Relative(rotations, index), inverse(rest[index]));
            if (RotationAngle(delta) <= limits[index]) return;

            quaternion relative = mul(ClampRotation(delta, limits[index]), rest[index]);
            quaternion world = index == 0 ? relative : mul(rotations[index - 1], relative);
            RotateBone(positions, rotations, index, mul(world, inverse(rotations[index])));
        }

        private static void Roll(Span<float3> positions, Span<quaternion> rotations, Span<quaternion> rest, ReadOnlySpan<float> limits,
            in AimGoal goal, float weight)
        {
            int last = positions.Length - 1;
            float3 axis = normalizesafe(PointerDirection(rotations, goal));
            float3 pole = ProjectOnPlane(rotate(rotations[last], goal.LocalPoleAxis), axis);
            float3 toPole = ProjectOnPlane(goal.Pole - PointerOrigin(positions, rotations, goal), axis);
            if (lengthsq(pole) < Epsilon || lengthsq(toPole) < Epsilon) return;

            RotateBone(positions, rotations, last, Quat.AxisAngle(axis, SignedAngle(pole, toPole, axis) * weight));
            ClampBone(positions, rotations, rest, limits, last);
        }
    }
}
