#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>
    /// The humanoid body frame is an average over the whole body, not the hips: Unity solves the hips from it and the torso
    /// muscles. A layer bending the torso with the body frame held would tilt the pelvis, legs and all, the other way.
    /// Read from the transforms, with the character standing somewhere in the world.
    /// </summary>
    public class HipsHoldTests
    {
        private const string Spine = "Spine Front-Back";
        private const string Twist = "Spine Twist Left-Right";
        private const string Arm = "Left Arm Down-Up";
        private const string Leg = "Left Upper Leg Front-Back";

        private TestHumanoid _humanoid;
        private AnimationClip _base, _overlay, _additive;
        private WeightedAvatarMask _mask;
        private WeightedLayerMixer _mixer;
        private Transform _hips, _foot;

        [SetUp]
        public void SetUp()
        {
            _humanoid = new TestHumanoid();
            _humanoid.Root.transform.SetPositionAndRotation(new Vector3(5f, 2f, -3f), Quaternion.Euler(0f, 70f, 0f));
            _hips = _humanoid.Animator.GetBoneTransform(HumanBodyBones.Hips);
            _foot = _humanoid.Animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _base = TestHumanoid.MuscleClip("Base", (Spine, 0.1f, 0.1f), (Arm, 0.1f, 0.1f), (Leg, 0.3f, 0.3f));
            _overlay = TestHumanoid.MuscleClip("Overlay", (Spine, 0.9f, 0.9f), (Twist, 0.8f, 0.8f), (Arm, 0.9f, 0.9f), (Leg, -0.5f, -0.5f));
            _additive = TestHumanoid.MuscleClip("Additive", (Spine, 0f, 1f), (Twist, 0f, 1f));
            TestHumanoid.SetAdditiveReference(_additive, 0f);

            _mask = ScriptableObject.CreateInstance<WeightedAvatarMask>();
            _mask.ApplyPreset(WeightedAvatarMask.Preset.None);
            var regions = _mask.Regions;
            regions.Spine = 1f;
            regions.LeftArm = 1f;
            _mask.SetRegions(regions);
        }

        [TearDown]
        public void TearDown()
        {
            _humanoid.Dispose();
            foreach (var o in new UnityEngine.Object[] { _base, _overlay, _additive, _mask }) UnityEngine.Object.DestroyImmediate(o);
        }

        [TestCase(1f, false)]
        [TestCase(0.5f, false)]
        [TestCase(1f, true)]
        public void TorsoLayer_LeavesHipsAndLegsWhereTheBaseHasThem(float weight, bool additive)
        {
            var (hips, foot) = Ours(null, 0f, false, null);
            var (layeredHips, layeredFoot) = Ours(additive ? _additive : _overlay, weight, additive, _mask);
            Assert.Less(Quaternion.Angle(hips.rotation, layeredHips.rotation), 0.2f, "hips rotation");
            Assert.Less(Vector3.Distance(hips.position, layeredHips.position), 0.002f, "hips position");
            Assert.Less(Vector3.Distance(foot.position, layeredFoot.position), 0.005f, "foot");
        }

        [Test]
        public void UnmaskedLayer_BringsItsOwnHips()
        {
            var (alone, _) = Unity(_overlay, null, 0f, null);
            var (layered, _) = Ours(_overlay, 1f, false, null);
            Assert.Less(Quaternion.Angle(alone.rotation, layered.rotation), 0.2f, "hips rotation");
            Assert.Less(Vector3.Distance(alone.position, layered.position), 0.002f, "hips position");
        }

        [TestCase(1f, false)]
        [TestCase(0.6f, false)]
        [TestCase(1f, true)]
        public void MaskedLayer_PlacesHipsAndHeadLikeUnity(float weight, bool root)
        {
            var unityMask = new AvatarMask();
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                unityMask.SetHumanoidBodyPartActive(part, part is AvatarMaskBodyPart.Body or AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.Root && root);
            _mask.ImportFrom(unityMask, false);
            var head = _humanoid.Animator.GetBoneTransform(HumanBodyBones.Head);

            var (unityHips, _) = Unity(_base, _overlay, weight, unityMask);
            var unityHead = new Pose(head.position, head.rotation);
            var (hips, _) = Ours(_overlay, weight, false, _mask);
            UnityEngine.Object.DestroyImmediate(unityMask);

            Assert.Less(Quaternion.Angle(unityHips.rotation, hips.rotation), 0.2f, "hips rotation");
            Assert.Less(Vector3.Distance(unityHips.position, hips.position), 0.002f, "hips position");
            Assert.Less(Quaternion.Angle(unityHead.rotation, head.rotation), 1f, "head rotation");
            Assert.Less(Vector3.Distance(unityHead.position, head.position), 0.01f, "head position");
        }

        private (Pose Hips, Pose Foot) Ours(AnimationClip layer, float weight, bool additive, WeightedAvatarMask mask)
        {
            try
            {
                return Evaluate(graph =>
                {
                    _mixer = WeightedLayerMixer.Create(graph, _humanoid.Animator, 2);
                    _mixer.ConnectInput(0, StreamProbe.Clip(graph, _base, 0.5));
                    if (layer)
                    {
                        _mixer.ConnectInput(1, StreamProbe.Clip(graph, layer, 0.5), 0, weight);
                        _mixer.SetLayerAdditive(1, additive);
                        _mixer.SetLayerMask(1, mask);
                    }
                    return _mixer.Playable;
                });
            }
            finally
            {
                _mixer?.Dispose();
                _mixer = null;
            }
        }

        private (Pose Hips, Pose Foot) Unity(AnimationClip basePose, AnimationClip layer, float weight, AvatarMask mask)
            => Evaluate(graph =>
            {
                var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
                graph.Connect(StreamProbe.Clip(graph, basePose, 0.5), 0, mixer, 0);
                mixer.SetInputWeight(0, 1f);
                if (layer)
                {
                    graph.Connect(StreamProbe.Clip(graph, layer, 0.5), 0, mixer, 1);
                    mixer.SetInputWeight(1, weight);
                    if (mask) mixer.SetLayerMaskFromAvatarMask(1, mask);
                }
                return mixer;
            });

        private (Pose Hips, Pose Foot) Evaluate(Func<PlayableGraph, Playable> build)
        {
            FinalPose.Muscles(_humanoid, build);
            return (new Pose(_hips.position, _hips.rotation), new Pose(_foot.position, _foot.rotation));
        }
    }
}
#endif
