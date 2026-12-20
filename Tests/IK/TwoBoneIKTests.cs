using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK.Tests
{
    public class TwoBoneIKTests
    {
        private const float Upper = 0.3f;
        private const float Lower = 0.25f;
        private const float MaxReach = Upper + Lower;
        private const float Tolerance = 1e-4f;

        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
                if (go) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // An arm along +X with the elbow pushed toward +Z (or straight with bend 0).
        private TwoBoneIK MakeArm(float bend = 0.05f)
        {
            var rootGo = new GameObject("Root");
            _created.Add(rootGo);
            var mid = new GameObject("Mid").transform;
            mid.SetParent(rootGo.transform, false);
            mid.localPosition = new Vector3(Mathf.Sqrt(Upper * Upper - bend * bend), 0f, bend);
            var tip = new GameObject("Tip").transform;
            tip.SetParent(mid, false);
            tip.position = mid.position + new Vector3(Mathf.Sqrt(Lower * Lower - bend * bend), 0f, -bend);

            var ik = rootGo.AddComponent<TwoBoneIK>();
            ik.SetBones(rootGo.transform, mid, tip);
            ik.Softness = 0f;
            return ik;
        }

        private static void AssertLengthsKept(TwoBoneIK ik)
        {
            Assert.AreEqual(Upper, Vector3.Distance(ik.Root.position, ik.Mid.position), Tolerance, "upper length");
            Assert.AreEqual(Lower, Vector3.Distance(ik.Mid.position, ik.Tip.position), Tolerance, "lower length");
        }

        private static void AssertClose(Vector3 expected, Vector3 actual, string message = null)
            => Assert.Less(Vector3.Distance(expected, actual), Tolerance, $"{message} expected {expected:F4}, got {actual:F4}");

        [Test]
        public void ReachableTarget_TipLandsOnIt_LengthsKept()
        {
            TwoBoneIK ik = MakeArm();
            var target = new Vector3(0.2f, 0.25f, 0.15f);
            ik.Target.Set(target, Quaternion.identity);
            ik.RotationWeight = 0f;

            ik.Solve();

            AssertClose(target, ik.Tip.position);
            AssertLengthsKept(ik);
            Assert.AreEqual(0f, ik.Reach.Shortfall, Tolerance);
        }

        [Test]
        public void TipRotation_FollowsGoalByWeight()
        {
            TwoBoneIK ik = MakeArm();
            Quaternion goal = Quaternion.Euler(30f, 60f, -20f);
            ik.Target.Set(new Vector3(0.3f, 0.2f, 0f), goal);

            ik.Solve();

            Assert.Less(Quaternion.Angle(goal, ik.Tip.rotation), 0.01f);
        }

        [Test]
        public void OutOfReach_HardClamp_PointsStraightAtTarget()
        {
            TwoBoneIK ik = MakeArm();
            var target = new Vector3(0f, 1f, 0f);
            ik.Target.Set(target);

            ik.Solve();

            AssertClose(new Vector3(0f, MaxReach, 0f), ik.Tip.position, "tip at full extension toward the target");
            AssertLengthsKept(ik);
            Assert.AreEqual(1f - MaxReach, ik.Reach.Shortfall, Tolerance);
            Assert.AreEqual(1f / MaxReach, ik.Reach.Demand, Tolerance);
        }

        [Test]
        public void SoftReach_ExactBelowSoftZone_EasesWithinIt_NeverPastFullExtension()
        {
            const float softShare = 0.1f;
            float soft = softShare * MaxReach;

            Assert.AreEqual(0.3f, IKMath.SoftReach(0.3f, MaxReach, soft), 1e-6f, "below the soft zone");

            float previous = 0f;
            for (float d = 0f; d < 2f; d += 0.01f)
            {
                float reached = IKMath.SoftReach(d, MaxReach, soft);
                Assert.LessOrEqual(reached, d + 1e-6f);
                Assert.LessOrEqual(reached, MaxReach);
                Assert.GreaterOrEqual(reached, previous, "monotonic");
                previous = reached;
            }

            // Slope 1 where easing starts: no kink.
            float start = MaxReach - soft;
            float slope = (IKMath.SoftReach(start + 1e-3f, MaxReach, soft) - IKMath.SoftReach(start, MaxReach, soft)) / 1e-3f;
            Assert.AreEqual(1f, slope, 0.01f);

            TwoBoneIK ik = MakeArm();
            ik.Softness = softShare;
            ik.Target.Set(new Vector3(0f, 0.99f * MaxReach, 0f));
            ik.Solve();
            Assert.Greater(ik.Reach.Shortfall, 0f, "a target inside the soft zone is eased, not reached");
            Assert.AreEqual(ik.Reach.Reached, ik.Tip.position.magnitude, Tolerance);
        }

        [Test]
        public void NoHint_KeepsTheAnimatedBendPlane()
        {
            TwoBoneIK ik = MakeArm();
            ik.Target.Set(new Vector3(0.4f, 0f, 0.1f));

            ik.Solve();

            Assert.AreEqual(0f, ik.Mid.position.y, Tolerance, "elbow stays in the XZ plane it was bent in");
            // Bent toward +Z of the root–tip line before (cross(tip, mid).y < 0), and still after.
            Assert.Less(Vector3.Cross(ik.Tip.position, ik.Mid.position).y, -1e-3f, "and on the same side");
        }

        [Test]
        public void Hint_BendsTheMiddleJointTowardIt()
        {
            TwoBoneIK ik = MakeArm(); // bent toward +Z
            ik.Target.Set(new Vector3(0.4f, 0f, 0f));
            ik.Hint.Set(new Vector3(0.2f, 0f, -1f));

            ik.Solve();

            AssertClose(new Vector3(0.4f, 0f, 0f), ik.Tip.position);
            Assert.Less(ik.Mid.position.z, -0.05f, "elbow flipped to the hint's side");
            Assert.AreEqual(0f, ik.Mid.position.y, Tolerance);
            AssertLengthsKept(ik);
        }

        [Test]
        public void StraightChain_WithHint_BendsTowardIt()
        {
            TwoBoneIK ik = MakeArm(0f);
            ik.Target.Set(new Vector3(0.35f, 0f, 0f));
            ik.Hint.Set(new Vector3(0.2f, 1f, 0f));

            ik.Solve();

            AssertClose(new Vector3(0.35f, 0f, 0f), ik.Tip.position);
            Assert.Greater(ik.Mid.position.y, 0.05f);
            AssertLengthsKept(ik);
        }

        [Test]
        public void StraightChain_NoHint_StillReachesWithoutNaN()
        {
            TwoBoneIK ik = MakeArm(0f);
            ik.Target.Set(new Vector3(0.35f, 0f, 0f));

            ik.Solve();

            AssertClose(new Vector3(0.35f, 0f, 0f), ik.Tip.position);
            AssertLengthsKept(ik);
        }

        [Test]
        public void TargetOnTheRoot_NoNaN()
        {
            TwoBoneIK ik = MakeArm();
            ik.Target.Set(Vector3.zero, Quaternion.identity);
            ik.Hint.Set(new Vector3(0f, 1f, 0f));

            ik.Solve();

            Assert.IsFalse(float.IsNaN(ik.Mid.position.x) || float.IsNaN(ik.Tip.position.x));
            AssertLengthsKept(ik);
        }

        [Test]
        public void Weights_ZeroLeavesThePose_HalfGoesHalfway()
        {
            TwoBoneIK ik = MakeArm();
            Vector3 start = ik.Tip.position;
            Quaternion startRotation = ik.Tip.rotation;
            var target = new Vector3(0.1f, 0.3f, 0.2f);
            ik.Target.Set(target, Quaternion.Euler(0f, 90f, 0f));

            ik.Weight = 0f;
            ik.Solve();
            AssertClose(start, ik.Tip.position, "weight 0");
            Assert.Less(Quaternion.Angle(startRotation, ik.Tip.rotation), 0.01f);

            ik.Weight = 1f;
            ik.Solve(0.5f);
            AssertClose(Vector3.Lerp(start, target, 0.5f), ik.Tip.position, "half weight");
        }

        [Test]
        public void TransformTarget_UsedUntilOverridden()
        {
            TwoBoneIK ik = MakeArm();
            var targetGo = new GameObject("Target");
            _created.Add(targetGo);
            targetGo.transform.position = new Vector3(0.3f, 0.2f, 0f);
            ik.Target.Transform = targetGo.transform;
            ik.RotationWeight = 0f;

            ik.Solve();
            AssertClose(targetGo.transform.position, ik.Tip.position, "transform");

            ik.Target.Set(new Vector3(0.2f, -0.2f, 0.1f));
            ik.Solve();
            AssertClose(new Vector3(0.2f, -0.2f, 0.1f), ik.Tip.position, "override");

            ik.Target.Clear();
            ik.Solve();
            AssertClose(targetGo.transform.position, ik.Tip.position, "back to the transform");
        }

        [Test]
        public void Rig_SolvesInOrder_SkipsDisabled_RespectsWeight()
        {
            TwoBoneIK first = MakeArm();
            var second = first.gameObject.AddComponent<TwoBoneIK>();
            second.SetBones(first.Root, first.Mid, first.Tip);
            second.Softness = 0f;
            var a = new Vector3(0.3f, 0.2f, 0f);
            var b = new Vector3(0.2f, -0.3f, 0.1f);
            first.Target.Set(a);
            second.Target.Set(b);
            first.RotationWeight = second.RotationWeight = 0f;
            Vector3 start = first.Tip.position;

            var rig = first.gameObject.AddComponent<IKRig>();
            rig.UpdateMode = IKUpdateMode.Manual;
            rig.Add(first);
            rig.Add(second);

            rig.Weight = 0f;
            rig.Solve();
            AssertClose(start, first.Tip.position, "rig weight 0");

            rig.Weight = 1f;
            rig.Solve();
            AssertClose(b, first.Tip.position, "the later solver wins");

            second.enabled = false;
            rig.Solve();
            AssertClose(a, first.Tip.position, "disabled solver skipped");
        }

        [Test]
        public void FromTo_HandlesParallelAndOpposite()
        {
            var x = new float3(1f, 0f, 0f);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, IKMath.FromTo(x, x * 3f)), 0.01f);

            quaternion half = IKMath.FromTo(x, -x);
            float3 turned = math.rotate(half, x);
            Assert.Less(math.distance(turned, -x), Tolerance);

            var from = new float3(0.3f, -0.2f, 0.9f);
            var to = new float3(-0.5f, 0.7f, 0.1f);
            float3 rotated = math.rotate(IKMath.FromTo(from, to), math.normalize(from));
            Assert.Less(math.distance(rotated, math.normalize(to)), Tolerance);
        }

        // ---- Natural bend

        private Transform MakeBody(Vector3 position)
        {
            var body = new GameObject("Body");
            _created.Add(body);
            body.transform.position = position;
            return body.transform;
        }

        // Natural mode with only the body direction (no animation pull, no wrist follow), body left of the root.
        private TwoBoneIK MakeNaturalArm(Vector3 direction, float bodyX = -0.2f)
        {
            TwoBoneIK ik = MakeArm();
            ik.BendMode = TwoBoneBendMode.Natural;
            ik.SetBody(MakeBody(new Vector3(bodyX, 0f, 0f)), Quaternion.identity);
            ik.NaturalDirection = direction;
            ik.AnimationBendWeight = 0f;
            ik.TipFollow = 0f;
            ik.RotationWeight = 0f;
            return ik;
        }

        // Where the middle joint sits off the root–tip line.
        private static Vector3 BendDirection(TwoBoneIK ik)
            => Vector3.ProjectOnPlane(ik.Mid.position - ik.Root.position, (ik.Tip.position - ik.Root.position).normalized).normalized;

        private static void AssertDirection(Vector3 expected, Vector3 actual, string message = null)
            => Assert.Greater(Vector3.Dot(expected.normalized, actual), 0.999f, $"{message} expected {expected:F3}, got {actual:F3}");

        [Test]
        public void Natural_BendsTowardTheBodyDirection_NotTheAnimatedPlane()
        {
            TwoBoneIK ik = MakeNaturalArm(Vector3.down);
            var target = new Vector3(0.3f, 0f, 0.25f);
            ik.Target.Set(target, Quaternion.identity);

            ik.Solve();

            AssertClose(target, ik.Tip.position);
            AssertDirection(Vector3.down, BendDirection(ik));
            AssertLengthsKept(ik);
        }

        [Test]
        public void Natural_OutwardMirrorsToTheLimbsSide()
        {
            TwoBoneIK right = MakeNaturalArm(Vector3.right, -0.2f); // body on the left: out = +X
            right.Target.Set(new Vector3(0f, 0f, 0.45f), Quaternion.identity);
            right.Solve();
            AssertDirection(Vector3.right, BendDirection(right), "right-hand limb");

            TwoBoneIK left = MakeNaturalArm(Vector3.right, 0.2f); // body on the right: out = -X
            left.Target.Set(new Vector3(0f, 0f, 0.45f), Quaternion.identity);
            left.Solve();
            AssertDirection(Vector3.left, BendDirection(left), "left-hand limb");
        }

        [Test]
        public void Natural_TipFollow_ATwistedWristSwingsTheElbowRound()
        {
            TwoBoneIK ik = MakeNaturalArm(Vector3.down);
            ik.TipFollow = 1f;
            ik.RotationWeight = 1f;
            // Animated: elbow toward +Z, hand unrotated. The goal hand is twisted -90 degrees about the arm (+X): +Z turns to +Y.
            ik.Target.Set(new Vector3(0.45f, 0f, 0f), Quaternion.AngleAxis(-90f, Vector3.right));

            ik.Solve();

            AssertDirection(Vector3.up, BendDirection(ik));
        }

        [Test]
        public void Natural_HintIsAReference_PullsOnlyByItsWeight()
        {
            TwoBoneIK ik = MakeNaturalArm(Vector3.down);
            ik.Hint.Set(new Vector3(0.2f, 0f, -0.5f));
            ik.Target.Set(new Vector3(0.45f, 0f, 0f), Quaternion.identity);

            ik.Solve();
            AssertDirection(Vector3.down, BendDirection(ik), "reference weight 0");

            ik.ReferenceWeight = 1f;
            ik.Solve();
            AssertDirection(Vector3.back, BendDirection(ik), "reference weight 1");
        }

        // ---- Stretch

        [Test]
        public void Stretch_TipLandsOnAGoalBeyondTheArm_BothBonesByOneFactor()
        {
            TwoBoneIK ik = MakeArm();
            ik.MaxStretch = 1.2f;
            ik.RotationWeight = 0f;
            var target = new Vector3(0.6f, 0f, 0.05f);
            ik.Target.Set(target, Quaternion.identity);

            ik.Solve();

            float factor = target.magnitude / MaxReach;
            AssertClose(target, ik.Tip.position);
            Assert.AreEqual(factor, ik.Stretch, 1e-4f);
            Assert.AreEqual(Upper * factor, Vector3.Distance(ik.Root.position, ik.Mid.position), Tolerance, "upper stretched");
            Assert.AreEqual(Lower * factor, Vector3.Distance(ik.Mid.position, ik.Tip.position), Tolerance, "lower stretched");
        }

        [Test]
        public void Stretch_IsCapped_ThenTheTipFallsShort()
        {
            TwoBoneIK ik = MakeArm();
            ik.MaxStretch = 1.1f;
            ik.RotationWeight = 0f;
            ik.Target.Set(new Vector3(0.9f, 0f, 0f), Quaternion.identity);

            ik.Solve();

            Assert.AreEqual(1.1f, ik.Stretch, 1e-5f);
            AssertClose(new Vector3(MaxReach * 1.1f, 0f, 0f), ik.Tip.position);
        }

        [Test]
        public void Stretch_IsUndone_ByTheNextSolveInReach_AndAtZeroWeight()
        {
            TwoBoneIK ik = MakeArm();
            ik.MaxStretch = 1.2f;
            ik.RotationWeight = 0f;
            ik.Target.Set(new Vector3(0.62f, 0f, 0f), Quaternion.identity);
            ik.Solve();
            Assert.Greater(ik.Stretch, 1.1f);

            ik.Target.Set(new Vector3(0.3f, 0.2f, 0f), Quaternion.identity);
            ik.Solve();
            Assert.AreEqual(1f, ik.Stretch);
            AssertLengthsKept(ik);

            ik.Target.Set(new Vector3(0.62f, 0f, 0f), Quaternion.identity);
            ik.Solve();
            ik.Weight = 0f;
            ik.Solve();
            AssertLengthsKept(ik);
        }

        [Test]
        public void Stretch_LeavesBonesAnimationRewroteAlone()
        {
            TwoBoneIK ik = MakeArm();
            ik.MaxStretch = 1.2f;
            ik.RotationWeight = 0f;
            ik.Target.Set(new Vector3(0.62f, 0f, 0f), Quaternion.identity);
            ik.Solve();

            var animated = new Vector3(0.28f, 0f, 0.05f); // "animation" writes the elbow somewhere new
            ik.Mid.localPosition = animated;
            ik.RestoreStretch();

            AssertClose(animated, ik.Mid.localPosition);
        }
    }
}
