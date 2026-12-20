using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.IK.Tests
{
    public class FootPlacementIKTests
    {
        // Far from anything else a test scene might hold.
        private static readonly Vector3 Origin = new(500f, -300f, 500f);

        private readonly List<GameObject> _created = new();
        private Transform _root, _pelvis;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
                if (go) Object.DestroyImmediate(go);
            _created.Clear();
        }

        // Root on the ground plane at Origin, pelvis 1 m up, legs at x = ±0.1 with the ankles 0.1 m above the plane.
        private FootPlacementIK MakeCharacter()
        {
            var root = new GameObject("Character");
            _created.Add(root);
            _root = root.transform;
            _root.position = Origin;
            _pelvis = Child(_root, "Pelvis", new Vector3(0f, 1f, 0f));

            var feet = root.AddComponent<FootPlacementIK>();
            feet.Root = _root;
            feet.Pelvis = _pelvis;
            feet.SetSmoothing(0f, 0f);
            feet.Feet.Add(new FootPlacementIK.Foot(MakeLeg(-0.1f)));
            feet.Feet.Add(new FootPlacementIK.Foot(MakeLeg(0.1f)));
            return feet;
        }

        private TwoBoneIK MakeLeg(float x)
        {
            Transform hip = Child(_pelvis, "Hip", new Vector3(x, -0.05f, 0f));
            Transform knee = Child(hip, "Knee", new Vector3(0f, -0.45f, 0.03f));
            Transform ankle = Child(knee, "Ankle", new Vector3(0f, -0.4f, -0.03f));
            var leg = hip.gameObject.AddComponent<TwoBoneIK>();
            leg.SetBones(hip, knee, ankle);
            leg.Softness = 0f;
            return leg;
        }

        private static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = localPosition;
            return child;
        }

        // A box whose top face passes through `top` (relative to Origin), tilted about Z by `tilt` degrees.
        private void Ground(Vector3 top, float tilt = 0f, Transform parent = null)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            if (!parent) _created.Add(box);
            box.transform.SetParent(parent, true);
            box.transform.localScale = new Vector3(0.18f, 0.2f, 1f);
            box.transform.rotation = Quaternion.Euler(0f, 0f, tilt);
            box.transform.position = Origin + top - box.transform.up * 0.1f;
            Physics.SyncTransforms();
        }

        private TwoBoneIK Leg(FootPlacementIK feet, int index) => feet.Feet[index].Leg;

        [Test]
        public void StepDown_PelvisDropsToTheLowerFoot_FeetLandOnTheirGround()
        {
            FootPlacementIK feet = MakeCharacter();
            Ground(new Vector3(-0.1f, 0f, 0f));
            Ground(new Vector3(0.1f, -0.2f, 0f));
            Quaternion leftRotation = Leg(feet, 0).Tip.rotation;

            feet.Solve();

            Assert.AreEqual(-0.2f, feet.PelvisOffset, 1e-4f);
            Assert.AreEqual(Origin.y + 0.8f, _pelvis.position.y, 1e-4f);
            Assert.AreEqual(Origin.y + 0.1f, Leg(feet, 0).Tip.position.y, 1e-4f, "left ankle stays over its ground");
            Assert.AreEqual(Origin.y - 0.1f, Leg(feet, 1).Tip.position.y, 1e-4f, "right ankle goes down with its ground");
            Assert.Less(Quaternion.Angle(leftRotation, Leg(feet, 0).Tip.rotation), 0.01f, "flat ground: foot not turned");
        }

        [Test]
        public void Slope_AlignsTheFoot_WithinItsLimit()
        {
            FootPlacementIK feet = MakeCharacter();
            Ground(new Vector3(-0.1f, 0f, 0f));
            Ground(new Vector3(0.1f, 0f, 0f), 20f);
            Quaternion before = Leg(feet, 1).Tip.rotation;

            feet.Solve();

            Assert.AreEqual(20f, Quaternion.Angle(before, Leg(feet, 1).Tip.rotation), 0.05f);

            feet.MaxFootAngle = 10f;
            Leg(feet, 1).Tip.rotation = before;
            feet.Solve();
            Assert.AreEqual(10f, Quaternion.Angle(before, Leg(feet, 1).Tip.rotation), 0.05f);
        }

        [Test]
        public void NoGround_LeavesThePose()
        {
            FootPlacementIK feet = MakeCharacter();
            Vector3 left = Leg(feet, 0).Tip.position;

            feet.Solve();

            Assert.AreEqual(0f, feet.PelvisOffset);
            Assert.AreEqual(Origin.y + 1f, _pelvis.position.y, 1e-5f);
            Assert.Less(Vector3.Distance(left, Leg(feet, 0).Tip.position), 1e-5f);
        }

        [Test]
        public void OwnColliders_AreNotGround()
        {
            FootPlacementIK feet = MakeCharacter();
            Ground(new Vector3(-0.1f, 0.1f, 0f), 0f, _root); // part of the character
            Ground(new Vector3(-0.1f, -0.15f, 0f));
            Ground(new Vector3(0.1f, 0f, 0f));

            feet.Solve();

            Assert.AreEqual(-0.15f, feet.Feet[0].Offset, 1e-4f);
        }

        [Test]
        public void Weight_ScalesEveryOffset()
        {
            FootPlacementIK feet = MakeCharacter();
            Ground(new Vector3(-0.1f, 0f, 0f));
            Ground(new Vector3(0.1f, -0.2f, 0f));

            feet.Solve(0.5f);

            Assert.AreEqual(Origin.y + 0.9f, _pelvis.position.y, 1e-4f);
            Assert.AreEqual(Origin.y, Leg(feet, 1).Tip.position.y, 1e-4f);
        }

        [Test]
        public void BothFeetHigher_PelvisStays_UnlessLiftIsAllowed()
        {
            FootPlacementIK feet = MakeCharacter();
            Ground(new Vector3(-0.1f, 0.1f, 0f));
            Ground(new Vector3(0.1f, 0.15f, 0f));

            feet.Solve();

            Assert.AreEqual(Origin.y + 1f, _pelvis.position.y, 1e-4f, "lift weight 0: the pelvis only lowers");
            Assert.AreEqual(Origin.y + 0.2f, Leg(feet, 0).Tip.position.y, 1e-4f, "the foot still steps up onto its ground");

            feet.PelvisLiftWeight = 1f;
            feet.ResetSmoothing();
            _pelvis.position = Origin + Vector3.up;
            feet.Solve();

            Assert.AreEqual(Origin.y + 1.1f, _pelvis.position.y, 1e-4f, "lift weight 1: rises by the lowest foot");
        }

        [Test]
        public void FootRadius_BridgesACrack_ARayFallsIn()
        {
            FootPlacementIK feet = MakeCharacter();
            // A 4 cm crack under the left foot (x = -0.1), deeper ground below it; the right foot on flat ground.
            Block(new Vector3(-0.17f, 0f, 0f), 0.1f);
            Block(new Vector3(-0.03f, 0f, 0f), 0.1f);
            Block(new Vector3(-0.1f, -0.3f, 0f), 0.3f);
            Ground(new Vector3(0.1f, 0f, 0f));

            feet.Solve();
            Assert.AreEqual(-0.3f, feet.Feet[0].Offset, 1e-4f, "a ray drops into the crack");

            feet.FootRadius = 0.05f;
            feet.ResetSmoothing();
            feet.Solve();
            Assert.AreEqual(0f, feet.Feet[0].Offset, 0.01f, "a sphere rests on the edges");
        }

        // A box of the given width (x) whose top face is level at `top` (relative to Origin).
        private void Block(Vector3 top, float width)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _created.Add(box);
            box.transform.localScale = new Vector3(width, 0.2f, 1f);
            box.transform.position = Origin + top - Vector3.up * 0.1f;
            Physics.SyncTransforms();
        }

        [Test]
        public void RigCollection_LeavesOutTheLegs()
        {
            FootPlacementIK feet = MakeCharacter();
            var owned = new List<IKSolver>();
            feet.GetOwnedSolvers(owned);

            CollectionAssert.AreEquivalent(new IKSolver[] { Leg(feet, 0), Leg(feet, 1) }, owned);
        }
    }
}
