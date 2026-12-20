using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.IK.Tests
{
    public class AimIKTests
    {
        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
                if (go) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // `count` bones stacked on one point (child local position zero unless `spacing`), pointer = the last bone, aiming +Z.
        private AimIK MakeChain(int count, float spacing = 0f)
        {
            var root = new GameObject("Bone0");
            _created.Add(root);
            var bones = new List<Transform> { root.transform };
            for (int i = 1; i < count; i++)
            {
                var bone = new GameObject($"Bone{i}").transform;
                bone.SetParent(bones[i - 1], false);
                bone.localPosition = new Vector3(0f, spacing, 0f);
                bones.Add(bone);
            }

            var aim = root.AddComponent<AimIK>();
            foreach (Transform bone in bones) aim.Bones.Add(new IKBone(bone));
            aim.Iterations = 1;
            return aim;
        }

        private static Transform Bone(AimIK aim, int index) => aim.Bones[index].Transform;

        [Test]
        public void EqualWeights_SplitTheTurn_LastBoneClosesIt()
        {
            AimIK aim = MakeChain(2);
            aim.Target.Set(new Vector3(5f, 0f, 0f));

            aim.Solve();

            Assert.AreEqual(45f, Quaternion.Angle(Quaternion.identity, Bone(aim, 0).rotation), 0.01f, "first bone takes half");
            Assert.AreEqual(90f, Quaternion.Angle(Quaternion.identity, Bone(aim, 1).rotation), 0.01f, "the pointer turns all the way");
            Assert.Less(Vector3.Angle(Bone(aim, 1).forward, Vector3.right), 0.01f);
            Assert.Less(aim.Result.Error, 1e-3f);
        }

        [Test]
        public void Limits_PassWhatABoneCantTakeOn_AndReportTheRest()
        {
            AimIK aim = MakeChain(2);
            aim.Bones[0].MaxAngle = 20f;
            aim.Target.Set(new Vector3(5f, 0f, 0f));

            aim.Solve();

            Assert.AreEqual(20f, Quaternion.Angle(Quaternion.identity, Bone(aim, 0).rotation), 0.01f);
            Assert.Less(Vector3.Angle(Bone(aim, 1).forward, Vector3.right), 0.01f, "the second bone takes the rest");

            AimIK limited = MakeChain(2);
            limited.Bones[0].MaxAngle = 20f;
            limited.Bones[1].MaxAngle = 30f;
            limited.Target.Set(new Vector3(5f, 0f, 0f));

            limited.Solve();

            Assert.AreEqual(50f, Vector3.Angle(Vector3.forward, Bone(limited, 1).forward), 0.01f);
            Assert.AreEqual(40f, limited.Result.Error * Mathf.Rad2Deg, 0.05f);
        }

        [Test]
        public void LimitsAreLocal_ParentTurnDoesntCountAgainstTheChild()
        {
            AimIK aim = MakeChain(3);
            aim.Bones[0].MaxAngle = 30f;
            aim.Bones[1].MaxAngle = 30f;
            aim.Bones[2].MaxAngle = 30f;
            aim.Target.Set(new Vector3(5f, 0f, 0f));

            aim.Solve();

            Assert.Less(Vector3.Angle(Bone(aim, 2).forward, Vector3.right), 0.01f, "3 × 30° reaches 90°");
            Assert.AreEqual(30f, Quaternion.Angle(Bone(aim, 0).rotation, Bone(aim, 1).rotation), 0.01f);
            Assert.AreEqual(30f, Quaternion.Angle(Bone(aim, 1).rotation, Bone(aim, 2).rotation), 0.01f);
        }

        [Test]
        public void OffsetPointer_ConvergesOntoTheTarget()
        {
            AimIK aim = MakeChain(2, 0.2f);
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(Bone(aim, 1), false);
            muzzle.localPosition = new Vector3(0.3f, 0.1f, 0.2f);
            aim.Aim = muzzle;
            aim.Iterations = 3;
            var target = new Vector3(3f, 1f, 4f);
            aim.Target.Set(target);

            aim.Solve();

            Vector3 toTarget = target - muzzle.position;
            float missed = Vector3.Cross(muzzle.forward, toTarget).magnitude; // distance of the target from the ray
            Assert.Less(missed, 0.005f);
            Assert.Greater(Vector3.Dot(muzzle.forward, toTarget), 0f);
        }

        [Test]
        public void Weight_TurnsPartOfTheWay()
        {
            AimIK aim = MakeChain(1);
            aim.Target.Set(new Vector3(5f, 0f, 0f));

            aim.Solve(0.5f);

            Assert.AreEqual(45f, Vector3.Angle(Vector3.forward, Bone(aim, 0).forward), 0.01f);
        }

        [Test]
        public void Pole_RollsThePointerUpright()
        {
            AimIK aim = MakeChain(1);
            aim.Target.Set(new Vector3(0f, 0f, 5f));
            aim.Pole.Set(new Vector3(1f, 0f, 2f));

            aim.Solve();

            Assert.Less(Vector3.Angle(Bone(aim, 0).forward, Vector3.forward), 0.01f, "aim kept");
            Assert.Less(Vector3.Angle(Bone(aim, 0).up, Vector3.right), 0.01f, "up rolled to the pole");
        }

        [Test]
        public void Fade_TargetBehindLeavesThePose()
        {
            AimIK aim = MakeChain(2);
            aim.SetFade(90f, 120f);
            aim.Target.Set(new Vector3(0.1f, 0f, -5f));

            aim.Solve();

            Assert.AreEqual(0f, aim.Result.Weight);
            Assert.Less(Quaternion.Angle(Quaternion.identity, Bone(aim, 1).rotation), 0.001f);

            aim.Target.Set(new Vector3(5f, 0f, 5f)); // 45°: full weight
            aim.Solve();
            Assert.AreEqual(1f, aim.Result.Weight, 1e-5f);
        }

        [Test]
        public void ZeroWeightBones_LeaveTheTurnToTheOthers()
        {
            AimIK aim = MakeChain(3);
            aim.Bones[0].Weight = 0f;
            aim.Bones[2].Weight = 0f;
            aim.Target.Set(new Vector3(0f, 5f, 0f));

            aim.Solve();

            Assert.Less(Quaternion.Angle(Quaternion.identity, Bone(aim, 0).rotation), 0.001f);
            Assert.AreEqual(0f, Quaternion.Angle(Bone(aim, 1).rotation, Bone(aim, 2).rotation), 0.01f);
            Assert.Less(Vector3.Angle(Bone(aim, 2).forward, Vector3.up), 0.01f);
        }
    }
}
