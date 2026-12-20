using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;

namespace Hobbitowo.WeightedMasks.Tests
{
    public class WeightedAvatarMaskTests
    {
        private WeightedAvatarMask _mask;

        [SetUp]
        public void SetUp() => _mask = ScriptableObject.CreateInstance<WeightedAvatarMask>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_mask);

        [Test]
        public void EveryMuscleMapsToTheRegionOfItsName()
        {
            var handles = new MuscleHandle[MuscleHandle.muscleHandleCount];
            MuscleHandle.GetMuscleHandles(handles);
            foreach (var handle in handles)
            {
                var region = HumanoidRegions.Of(handle);
                string name = handle.name;
                if (name.StartsWith("Spine")) Assert.AreEqual(HumanoidRegion.Spine, region, name);
                else if (name.StartsWith("Chest")) Assert.AreEqual(HumanoidRegion.Chest, region, name);
                else if (name.StartsWith("UpperChest")) Assert.AreEqual(HumanoidRegion.UpperChest, region, name);
                else if (name.StartsWith("Neck")) Assert.AreEqual(HumanoidRegion.Neck, region, name);
                else if (name.StartsWith("LeftHand.")) Assert.AreEqual(HumanoidRegion.LeftFingers, region, name);
                else if (name.StartsWith("RightHand.")) Assert.AreEqual(HumanoidRegion.RightFingers, region, name);
                else if (name.Contains("Leg") || name.Contains("Foot") || name.Contains("Toes"))
                    Assert.AreEqual(name.StartsWith("Left") ? HumanoidRegion.LeftLeg : HumanoidRegion.RightLeg, region, name);
                else if (name.Contains("Arm") || name.Contains("arm") || name.Contains("Shoulder") || name.Contains("Hand"))
                    Assert.AreEqual(name.StartsWith("Left") ? HumanoidRegion.LeftArm : HumanoidRegion.RightArm, region, name);
                else Assert.AreEqual(HumanoidRegion.Head, region, name);
            }
        }

        [Test]
        public void UpperBodyRampIsTheDefault()
        {
            Assert.AreEqual(0.25f, _mask.Regions.Spine);
            Assert.AreEqual(1f, _mask.Regions.LeftArm);
            Assert.AreEqual(0f, _mask.Regions.RightLeg);
            Assert.AreEqual(0f, _mask.BodyWeight);
        }

        [Test]
        public void OverrideWinsOverRegionAndClearsBack()
        {
            _mask.SetMuscleOverride("Spine Twist Left-Right", 0.9f);
            Assert.AreEqual(0.9f, _mask.GetMuscleWeight("Spine Twist Left-Right", HumanoidRegion.Spine));
            Assert.AreEqual(0.25f, _mask.GetMuscleWeight("Spine Front-Back", HumanoidRegion.Spine));

            _mask.ClearMuscleOverride("Spine Twist Left-Right");
            Assert.AreEqual(0.25f, _mask.GetMuscleWeight("Spine Twist Left-Right", HumanoidRegion.Spine));
        }

        [Test]
        public void ChainGradientIsLinearAndLeavesTheRestAlone()
        {
            var regions = HumanoidRegionWeights.All(0.5f);
            regions.SetChainGradient(HumanoidRegion.Spine, HumanoidRegion.UpperChest, 0f, 1f);
            Assert.AreEqual(0f, regions.Spine);
            Assert.AreEqual(0.5f, regions.Chest);
            Assert.AreEqual(1f, regions.UpperChest);
            Assert.AreEqual(0.5f, regions.Neck);
            Assert.AreEqual(0.5f, regions.LeftArm);
        }

        [Test]
        public void PresetClearsOverridesButKeepsTransforms()
        {
            _mask.SetMuscleOverride("Neck Nod Down-Up", 0f);
            _mask.SetTransformWeight("Hips/weapon_R", 1f);
            _mask.ApplyPreset(WeightedAvatarMask.Preset.ArmsOnly);

            Assert.IsEmpty(_mask.MuscleOverrides);
            Assert.AreEqual(1, _mask.Transforms.Count);
            Assert.AreEqual(0f, _mask.Regions.Spine);
            Assert.AreEqual(1f, _mask.GetGoalWeight(AvatarIKGoal.RightHand));
        }

        [Test]
        public void EveryEditChangesTheVersion()
        {
            int version = _mask.Version;
            _mask.SetBodyWeights(1f, 0f);
            Assert.AreNotEqual(version, _mask.Version);
            version = _mask.Version;
            _mask.SetTransformWeight("A", 0.5f);
            Assert.AreNotEqual(version, _mask.Version);
        }
    }
}
