using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.IK.Tests
{
    public class BodyPullIKTests
    {
        private const float ArmLength = 0.55f;

        private readonly List<GameObject> _created = new();
        private Transform _hips, _spine;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
                if (go) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // Hips at the origin, spine 0.2 up, a shoulder 0.5 up; arms point along ±X (0.3 + 0.25, slightly bent).
        private BodyPullIK MakeBody()
        {
            var root = new GameObject("Hips");
            _created.Add(root);
            _hips = root.transform;
            _spine = Child(_hips, "Spine", new Vector3(0f, 0.2f, 0f));

            var pull = root.AddComponent<BodyPullIK>();
            pull.Translate = _hips;
            pull.Lean = null;
            pull.SmoothTime = 0f;
            pull.MaxTranslation = 1f;
            return pull;
        }

        private TwoBoneIK AddArm(BodyPullIK pull, float side, Vector3 goal)
        {
            Transform shoulder = Child(_spine, "Shoulder", new Vector3(0f, 0.3f, 0f));
            Transform elbow = Child(shoulder, "Elbow", new Vector3(side * 0.3f, 0f, 0.01f));
            Transform hand = Child(elbow, "Hand", new Vector3(side * 0.25f, 0f, -0.01f));
            var arm = shoulder.gameObject.AddComponent<TwoBoneIK>();
            arm.SetBones(shoulder, elbow, hand);
            arm.Target.Set(goal);
            pull.Limbs.Add(new BodyPullIK.Limb(arm));
            return arm;
        }

        private static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = localPosition;
            return child;
        }

        [Test]
        public void GoalWithinComfortableReach_NothingMoves()
        {
            BodyPullIK pull = MakeBody();
            AddArm(pull, 1f, new Vector3(0.3f, 0.5f, 0.1f));

            pull.Solve();

            Assert.AreEqual(Vector3.zero, _hips.position);
        }

        [Test]
        public void Translate_MovesTheExcessAlongTheLimb_ThenTheLimbReachesComfortably()
        {
            BodyPullIK pull = MakeBody();
            TwoBoneIK arm = AddArm(pull, 1f, new Vector3(1f, 0.5f, 0f));

            pull.Solve();
            arm.Solve();

            float excess = 1f - pull.ComfortReach * ArmLength;
            Assert.AreEqual(excess, _hips.position.x, 1e-3f);
            Assert.AreEqual(0f, _hips.position.y, 1e-5f);
            Assert.AreEqual(0f, arm.Reach.Shortfall, 1e-4f, "the arm reaches after the body came closer");
        }

        [Test]
        public void Translate_NeverPassesItsCap()
        {
            BodyPullIK pull = MakeBody();
            pull.MaxTranslation = 0.1f;
            AddArm(pull, 1f, new Vector3(3f, 0.5f, 0f));

            pull.Solve();

            Assert.That(_hips.position.x, Is.GreaterThan(0.09f).And.LessThanOrEqualTo(0.1f));
        }

        [Test]
        public void OppositePulls_Cancel()
        {
            BodyPullIK pull = MakeBody();
            AddArm(pull, 1f, new Vector3(1f, 0.5f, 0f));
            AddArm(pull, -1f, new Vector3(-1f, 0.5f, 0f));

            pull.Solve();

            Assert.Less(_hips.position.magnitude, 1e-4f);
        }

        [Test]
        public void Lean_IsCappedAndTowardThePull_TranslateTakesTheRest()
        {
            BodyPullIK pull = MakeBody();
            pull.Lean = _spine;
            pull.LeanShare = 1f;
            pull.MaxLeanAngle = 10f;
            AddArm(pull, 1f, new Vector3(1f, 0.5f, 0f));

            pull.Solve();

            Assert.AreEqual(10f, pull.LeanAngle, 0.01f);
            Assert.AreEqual(10f, Quaternion.Angle(Quaternion.identity, _spine.localRotation), 0.01f);
            Assert.Greater(_spine.TransformPoint(new Vector3(0f, 0.3f, 0f)).x - _hips.position.x, 0f, "leans toward +X");

            float leanCarried = 0.3f * Mathf.Sin(10f * Mathf.Deg2Rad);
            float excess = 1f - pull.ComfortReach * ArmLength;
            Assert.AreEqual(excess - leanCarried, _hips.position.x, 0.01f, "translation covers what the lean didn't");
        }

        [Test]
        public void AxisScale_BlocksAnAxis()
        {
            BodyPullIK pull = MakeBody();
            pull.Space = _hips;
            pull.AxisScale = new Vector3(1f, 0f, 1f);
            AddArm(pull, 1f, new Vector3(0f, 1.5f, 0f)); // straight up, out of reach

            pull.Solve();

            Assert.Less(_hips.position.magnitude, 1e-4f);
        }
    }
}
