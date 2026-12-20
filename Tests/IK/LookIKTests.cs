using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.IK.Tests
{
    public class LookIKTests
    {
        private readonly List<GameObject> _created = new();
        private Transform _spine, _neck, _head, _leftEye, _rightEye;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
                if (go) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // Spine at 1 m, neck, head, two eyes; the character faces +Z.
        private LookIK MakeCharacter()
        {
            var root = new GameObject("Spine");
            _created.Add(root);
            _spine = root.transform;
            _spine.position = new Vector3(0f, 1f, 0f);
            _neck = Child(_spine, "Neck", new Vector3(0f, 0.5f, 0f));
            _head = Child(_neck, "Head", new Vector3(0f, 0.15f, 0f));
            _leftEye = Child(_head, "LeftEye", new Vector3(-0.03f, 0.05f, 0.08f));
            _rightEye = Child(_head, "RightEye", new Vector3(0.03f, 0.05f, 0.08f));

            var look = root.AddComponent<LookIK>();
            look.Bones.Add(new IKBone(_spine, 0.3f, 20f));
            look.Bones.Add(new IKBone(_neck, 0.3f, 30f));
            look.Bones.Add(new IKBone(_head, 0.4f, 40f));
            look.Eyes.Add(new IKEye(_leftEye, Vector3.forward));
            look.Eyes.Add(new IKEye(_rightEye, Vector3.forward));
            look.Iterations = 3;
            return look;
        }

        private static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = localPosition;
            return child;
        }

        private Vector3 EyeCentre => (_leftEye.position + _rightEye.position) * 0.5f;

        [Test]
        public void TargetWithinLimits_HeadAndEyesLookAtIt()
        {
            LookIK look = MakeCharacter();
            var target = new Vector3(2f, 1.9f, 2.5f);
            look.Target.Set(target);

            look.Solve();

            Vector3 toTarget = target - EyeCentre;
            Assert.Less(Vector3.Cross(_head.forward, toTarget).magnitude, 0.01f, "the look ray from between the eyes hits the target");
            Assert.Less(Vector3.Angle(_leftEye.forward, target - _leftEye.position), 0.05f);
            Assert.Less(Vector3.Angle(_rightEye.forward, target - _rightEye.position), 0.05f);
        }

        [Test]
        public void TargetPastTheLimits_HeadStopsAtThemAndTheEyesAddTheirs()
        {
            LookIK look = MakeCharacter();
            look.SetFade(180f, 180f);
            var target = new Vector3(20f, 1.7f, -20f); // 135° to the right, level

            look.Target.Set(target);
            look.Solve();

            Assert.AreEqual(90f, Vector3.Angle(Vector3.forward, _head.forward), 0.1f, "20 + 30 + 40");
            Assert.AreEqual(15f, Vector3.Angle(_leftEye.forward, target - _leftEye.position), 0.5f, "135 − 90 − 30");
        }

        [Test]
        public void TargetBehind_FadesOut()
        {
            LookIK look = MakeCharacter();
            look.Target.Set(new Vector3(0f, 1.7f, -5f));

            look.Solve();

            Assert.AreEqual(0f, look.Result.Weight);
            Assert.Less(Vector3.Angle(Vector3.forward, _head.forward), 0.001f);

            look.Target.Set(new Vector3(5f, 1.7f, -5f * Mathf.Tan(30f * Mathf.Deg2Rad)));
            look.Solve();
            Assert.That(look.Result.Weight, Is.GreaterThan(0f).And.LessThan(1f), "120°: partly faded");
        }

        [Test]
        public void Upright_RollsTheHeadLevel()
        {
            LookIK look = MakeCharacter();
            _head.localRotation = Quaternion.Euler(0f, 0f, 25f);
            look.UprightWeight = 1f;
            look.Target.Set(EyeCentre + new Vector3(0f, 0f, 5f));

            look.Solve();

            Assert.Less(Vector3.Angle(_head.up, Vector3.up), 0.5f);
        }
    }
}
