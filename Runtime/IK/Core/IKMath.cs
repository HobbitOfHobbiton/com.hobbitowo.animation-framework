using Unity.Mathematics;
using static Unity.Mathematics.math;
using Quat = Unity.Mathematics.quaternion;

namespace Hobbitowo.IK
{
    /// <summary>
    /// The solvers' math: pure functions over Unity.Mathematics types, no Transforms, so the same code can run on the main
    /// thread today and inside a Burst job later. Rotations are world-space.
    /// </summary>
    public static partial class IKMath
    {
        public const float Epsilon = 1e-6f;

        /// <summary>A bend axis counts as undefined below this sine of the angle between the two bones (≈ 0.006°).</summary>
        private const float StraightSine = 1e-4f;

        /// <summary>The hint fades in while the upper bone's distance from the root–tip line grows from <c>HintFadeStart</c> to <c>HintFadeEnd</c> (shares of the chain's length): close to full extension the bend plane is barely defined and following the hint there would spin the middle joint.</summary>
        private const float HintFadeStart = 0.005f;
        private const float HintFadeEnd = 0.03f;

        /// <summary>The shortest rotation taking direction <paramref name="from"/> onto <paramref name="to"/> (any lengths); opposite directions turn half a turn about an axis perpendicular to <paramref name="from"/>, zero vectors give identity.</summary>
        public static quaternion FromTo(float3 from, float3 to)
        {
            float3 f = normalizesafe(from);
            float3 t = normalizesafe(to);
            if (lengthsq(f) < Epsilon || lengthsq(t) < Epsilon) return Quat.identity;

            float d = dot(f, t);
            if (d > 1f - Epsilon) return Quat.identity;
            if (d < -1f + Epsilon) return Quat.AxisAngle(Orthogonal(f), PI);

            // The half-way vector h: rotating f onto t is (f × h, f · h).
            float3 h = normalize(f + t);
            return normalize(new quaternion(new float4(cross(f, h), dot(f, h))));
        }

        /// <summary>A unit vector perpendicular to <paramref name="v"/> (any one; stable for a given input).</summary>
        public static float3 Orthogonal(float3 v)
        {
            float3 n = normalizesafe(v, new float3(0f, 1f, 0f));
            float3 other = abs(n.x) < 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 1f, 0f);
            return normalize(cross(n, other));
        }

        /// <summary>The angle in radians a rotation turns by, in [0, π].</summary>
        public static float RotationAngle(quaternion q) => 2f * acos(min(abs(normalize(q).value.w), 1f));

        /// <summary><paramref name="q"/>, or the same rotation shortened to <paramref name="maxAngle"/> radians when it turns further.</summary>
        public static quaternion ClampRotation(quaternion q, float maxAngle)
        {
            float angle = RotationAngle(q);
            if (angle <= maxAngle || angle < Epsilon) return q;
            return slerp(Quat.identity, q, max(0f, maxAngle) / angle);
        }

        /// <summary><paramref name="from"/> turned toward <paramref name="to"/> by the share <paramref name="t"/> of the angle between them (keeps <paramref name="from"/>'s length).</summary>
        public static float3 TurnToward(float3 from, float3 to, float t) => rotate(slerp(Quat.identity, FromTo(from, to), t), from);

        /// <summary>Frame-rate independent exponential approach of <paramref name="target"/>: about 63 % of the way per <paramref name="smoothTime"/> seconds; 0 = at once.</summary>
        public static float Damp(float current, float target, float smoothTime, float deltaTime)
            => smoothTime <= 0f ? target : lerp(current, target, 1f - exp(-max(0f, deltaTime) / smoothTime));

        /// <inheritdoc cref="Damp(float, float, float, float)"/>
        public static float3 Damp(float3 current, float3 target, float smoothTime, float deltaTime)
            => smoothTime <= 0f ? target : lerp(current, target, 1f - exp(-max(0f, deltaTime) / smoothTime));

        /// <summary><paramref name="v"/> without its component along the unit <paramref name="normal"/>.</summary>
        public static float3 ProjectOnPlane(float3 v, float3 normal) => v - normal * dot(v, normal);

        /// <summary>The angle in radians turning <paramref name="from"/> onto <paramref name="to"/> about <paramref name="axis"/>, in (−π, π]; both are expected to be roughly perpendicular to the axis.</summary>
        public static float SignedAngle(float3 from, float3 to, float3 axis)
            => atan2(dot(cross(from, to), axis), dot(from, to));

        /// <summary>The interior angle of a triangle opposite the side <paramref name="opposite"/>, between sides <paramref name="sideA"/> and <paramref name="sideB"/> (law of cosines). Impossible triangles clamp to 0 or π.</summary>
        public static float TriangleAngle(float opposite, float sideA, float sideB)
        {
            if (sideA < Epsilon || sideB < Epsilon) return 0f;
            float cos = (sideA * sideA + sideB * sideB - opposite * opposite) / (2f * sideA * sideB);
            return acos(clamp(cos, -1f, 1f));
        }

        /// <summary>
        /// How much (≥ 1) a chain of <paramref name="maxReach"/> must lengthen for its tip to land on a goal <paramref name="distance"/>
        /// away without soft reach easing it short: soft reach starts at <c>(1 − softness) × length</c>, so the stretched chain puts
        /// its start on the goal. Capped at <paramref name="maxStretch"/>; past the cap soft reach eases the rest as usual, with
        /// slope 1 where it starts — no kink at the hand-over.
        /// </summary>
        public static float StretchFactor(float distance, float maxReach, float softness, float maxStretch)
        {
            if (maxStretch <= 1f || maxReach < Epsilon) return 1f;
            float start = maxReach * (1f - saturate(softness));
            if (start < Epsilon || distance <= start) return 1f;
            return min(distance / start, maxStretch);
        }

        /// <summary>
        /// Soft reach: the distance a chain of <paramref name="maxReach"/> actually travels toward a goal <paramref name="distance"/> away.
        /// Below <c>maxReach − softDistance</c> the goal is reached exactly; past it the travel eases exponentially toward full extension
        /// (slope 1 where it starts, so there is no kink), and a chain never snaps straight. <paramref name="softDistance"/> 0 = hard clamp.
        /// </summary>
        public static float SoftReach(float distance, float maxReach, float softDistance)
        {
            if (softDistance <= 0f) return min(distance, maxReach);

            float soft = min(softDistance, maxReach);
            float start = maxReach - soft;
            if (distance <= start) return distance;
            return start + soft * (1f - exp(-(distance - start) / soft));
        }

        /// <summary>
        /// Solves a two-bone chain (upper arm / forearm / hand, thigh / shin / foot) analytically: the middle joint opens or closes
        /// to the distance the tip must travel (law of cosines), the root swings the chain onto the goal, the hint turns the bend
        /// plane about the root–tip line, and the tip takes the goal's rotation by its weight. Without a hint the chain keeps the
        /// bend plane it came in with — the animated one. Writes the solved pose back into <paramref name="chain"/>.
        /// </summary>
        /// <returns>How far the goal is and how far the chain got: the basis for body pulling.</returns>
        public static IKReach SolveTwoBone(ref TwoBoneChain chain, in TwoBoneGoal goal)
        {
            float3 a = chain.RootPosition;
            float3 b = chain.MidPosition;
            float3 c = chain.TipPosition;
            float upper = distance(a, b);
            float lower = distance(b, c);
            float maxReach = upper + lower;

            var reach = new IKReach { MaxReach = maxReach };
            if (upper < Epsilon || lower < Epsilon) return reach;

            // Where the tip is sent: the goal by its weight, eased into reach.
            float positionWeight = saturate(goal.PositionWeight);
            float3 target = lerp(c, goal.Position, positionWeight);
            float targetDistance = length(target - a);
            reach.Distance = targetDistance;
            if (targetDistance > Epsilon)
            {
                float3 direction = (target - a) / targetDistance;
                float travel = SoftReach(targetDistance, maxReach, saturate(goal.Softness) * maxReach);
                travel = max(travel, abs(upper - lower));
                target = a + direction * travel;
                reach.Direction = direction;
                reach.Reached = travel;
                targetDistance = travel;
            }

            float hintWeight = saturate(goal.HintWeight);
            quaternion rootRotation = chain.RootRotation;
            quaternion midRotation = chain.MidRotation;
            quaternion tipRotation = chain.TipRotation;

            // 1. Bend: rotate the lower bone about the middle joint until the root–tip distance matches.
            float3 ab = b - a;
            float3 bc = c - b;
            float oldAngle = TriangleAngle(length(c - a), upper, lower);
            float newAngle = TriangleAngle(targetDistance, upper, lower);
            float3 axis = BendAxis(ab, bc, a, target, goal.Hint, hintWeight, upper * lower);
            quaternion bend = Quat.AxisAngle(axis, oldAngle - newAngle);
            c = b + rotate(bend, bc);
            midRotation = mul(bend, midRotation);
            tipRotation = mul(bend, tipRotation);

            // 2. Swing: turn the whole chain about the root so the tip lies on the target.
            if (targetDistance > Epsilon)
            {
                quaternion swing = FromTo(c - a, target - a);
                rootRotation = mul(swing, rootRotation);
                midRotation = mul(swing, midRotation);
                tipRotation = mul(swing, tipRotation);
                b = a + rotate(swing, b - a);
                c = a + rotate(swing, c - a);
            }

            // 3. Hint: turn the bend plane about the root–tip line toward the hint. Doesn't move the tip.
            if (hintWeight > 0f)
            {
                float3 ac = c - a;
                float acLength = length(ac);
                if (acLength > Epsilon)
                {
                    float3 line = ac / acLength;
                    float3 midOffset = ProjectOnPlane(b - a, line);
                    float3 hintOffset = ProjectOnPlane(goal.Hint - a, line);
                    float fade = smoothstep(HintFadeStart * maxReach, HintFadeEnd * maxReach, length(midOffset));
                    if (fade > 0f && lengthsq(hintOffset) > Epsilon * Epsilon)
                    {
                        float angle = SignedAngle(midOffset, hintOffset, line) * hintWeight * fade;
                        quaternion twist = Quat.AxisAngle(line, angle);
                        rootRotation = mul(twist, rootRotation);
                        midRotation = mul(twist, midRotation);
                        tipRotation = mul(twist, tipRotation);
                        b = a + rotate(twist, b - a);
                    }
                }
            }

            // 4. Tip: the goal's rotation by its weight (otherwise it rides along with the lower bone).
            float rotationWeight = saturate(goal.RotationWeight);
            if (rotationWeight > 0f) tipRotation = slerp(tipRotation, goal.Rotation, rotationWeight);

            chain.MidPosition = b;
            chain.TipPosition = c;
            chain.RootRotation = normalize(rootRotation);
            chain.MidRotation = normalize(midRotation);
            chain.TipRotation = normalize(tipRotation);
            return reach;
        }

        /// <summary>
        /// The axis the middle joint turns about: the current bend plane's normal, so an animated bend is kept. A straight chain has
        /// none; then the hint decides (the middle joint ends up on the hint's side), else the target, else any perpendicular.
        /// </summary>
        private static float3 BendAxis(float3 ab, float3 bc, float3 root, float3 target, float3 hint, float hintWeight, float lengthProduct)
        {
            float minimumSq = StraightSine * StraightSine * lengthProduct * lengthProduct;

            float3 axis = cross(ab, bc);
            if (lengthsq(axis) > minimumSq) return normalize(axis);

            if (hintWeight > 0f)
            {
                axis = cross(hint - root, bc);
                if (lengthsq(axis) > minimumSq) return normalize(axis);
            }

            axis = cross(target - root, bc);
            if (lengthsq(axis) > minimumSq) return normalize(axis);

            return Orthogonal(bc);
        }
    }
}
