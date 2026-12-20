#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    public class WeightedLayerMixerTests
    {
        private const string Spine = "Spine Front-Back";
        private const string Arm = "Left Arm Down-Up";
        private const string Leg = "Left Upper Leg Front-Back";
        private const double SampleTime = 0.5;
        private const float Tolerance = 0.01f;

        private TestHumanoid _humanoid;
        private AnimationClip _base;
        private AnimationClip _overlay;
        private AnimationClip _second;
        private AnimationClip _additive;
        private WeightedAvatarMask _mask;
        private AvatarMask _unityMask;

        [SetUp]
        public void SetUp()
        {
            _humanoid = new TestHumanoid();
            _base = TestHumanoid.MuscleClip("Base", (Spine, 0.2f, 0.2f), (Arm, 0.1f, 0.1f), (Leg, 0.3f, 0.3f));
            _overlay = TestHumanoid.MuscleClip("Overlay", (Spine, 0.6f, 0.6f), (Arm, 0.9f, 0.9f), (Leg, -0.5f, -0.5f));
            _second = TestHumanoid.MuscleClip("Second", (Spine, -0.4f, -0.4f), (Arm, -0.2f, -0.2f), (Leg, 0f, 0f));
            _additive = TestHumanoid.MuscleClip("Additive", (Spine, 0.3f, 0.8f), (Arm, 0f, 0.4f));
            TestHumanoid.SetAdditiveReference(_additive, 0f);

            _mask = ScriptableObject.CreateInstance<WeightedAvatarMask>();
            _mask.ApplyPreset(WeightedAvatarMask.Preset.None);
            var regions = _mask.Regions;
            regions.Spine = 0.25f;
            regions.LeftArm = 1f;
            _mask.SetRegions(regions);

            _unityMask = new AvatarMask();
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                _unityMask.SetHumanoidBodyPartActive(part, part is AvatarMaskBodyPart.Body or AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm);
        }

        [TearDown]
        public void TearDown()
        {
            _humanoid.Dispose();
            foreach (var o in new UnityEngine.Object[] { _base, _overlay, _second, _additive, _mask, _unityMask })
                UnityEngine.Object.DestroyImmediate(o);
        }

        [TestCase(1f, 0.3f, 0.9f)]
        [TestCase(0.5f, 0.25f, 0.5f)]
        public void OverrideBlendsByMaskTimesLayerWeight(float layerWeight, float spine, float arm)
        {
            var values = Mix(2, (mixer, g) =>
            {
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                mixer.ConnectInput(1, StreamProbe.Clip(g, _overlay, SampleTime), 0, layerWeight);
                mixer.SetLayerMask(1, _mask);
            });

            Assert.AreEqual(spine, values[0], Tolerance, "spine: lerp(0.2, 0.6, 0.25 x weight)");
            Assert.AreEqual(arm, values[1], Tolerance, "arm: lerp(0.1, 0.9, 1 x weight)");
            Assert.AreEqual(0.3f, values[2], Tolerance, "leg: mask 0 keeps the base");
        }

        /// <summary>
        /// Compared at the Animator output (<see cref="FinalPose"/>): with Root off — as in a typical upper-body mask —
        /// Unity's layer is invisible to a probe job mid-graph (see AvatarMaskPartMappingTests).
        /// </summary>
        [TestCase(1f)]
        [TestCase(0.7f)]
        public void BinaryAvatarMaskMatchesUnity(float layerWeight)
        {
            float[] ours;
            try
            {
                ours = FinalPose.Muscles(_humanoid, g =>
                {
                    var mixer = Track(WeightedLayerMixer.Create(g, _humanoid.Animator, 2));
                    mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                    mixer.ConnectInput(1, StreamProbe.Clip(g, _overlay, SampleTime), 0, layerWeight);
                    mixer.SetLayerMaskFromAvatarMask(1, _unityMask);
                    return mixer.Playable;
                });
            }
            finally
            {
                DisposeTracked();
            }

            var unity = FinalPose.Muscles(_humanoid, g =>
            {
                var mixer = AnimationLayerMixerPlayable.Create(g, 2);
                g.Connect(StreamProbe.Clip(g, _base, SampleTime), 0, mixer, 0);
                g.Connect(StreamProbe.Clip(g, _overlay, SampleTime), 0, mixer, 1);
                mixer.SetInputWeight(0, 1f);
                mixer.SetInputWeight(1, layerWeight);
                mixer.SetLayerMaskFromAvatarMask(1, _unityMask);
                return mixer;
            });

            for (int i = 0; i < unity.Length; i++)
                Assert.AreEqual(unity[i], ours[i], 0.02f, HumanTrait.MuscleName[i]);
            Assert.AreNotEqual(0f, unity[System.Array.IndexOf(HumanTrait.MuscleName, Arm)], "sanity: the overlay reached the arm");
        }

        [TestCase(1f)]
        [TestCase(0.5f)]
        public void AdditiveWithoutMaskMatchesUnity(float layerWeight)
        {
            var muscles = StreamProbe.AllMuscles();
            var ours = StreamProbe.Read(_humanoid.Animator, g =>
            {
                var mixer = Track(WeightedLayerMixer.Create(g, _humanoid.Animator, 2));
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                mixer.ConnectInput(1, StreamProbe.Clip(g, _additive, SampleTime), 0, layerWeight);
                mixer.SetLayerAdditive(1, true);
                return mixer.Playable;
            }, muscles);
            DisposeTracked();

            var unity = StreamProbe.Read(_humanoid.Animator, g =>
            {
                var mixer = AnimationLayerMixerPlayable.Create(g, 2);
                g.Connect(StreamProbe.Clip(g, _base, SampleTime), 0, mixer, 0);
                g.Connect(StreamProbe.Clip(g, _additive, SampleTime), 0, mixer, 1);
                mixer.SetInputWeight(0, 1f);
                mixer.SetInputWeight(1, layerWeight);
                mixer.SetLayerAdditive(1, true);
                return mixer;
            }, muscles);

            for (int i = 0; i < muscles.Length; i++)
                Assert.AreEqual(unity[i], ours[i], Tolerance, muscles[i].name);
        }

        [Test]
        public void AdditiveScalesItsDeltaByTheMask()
        {
            var values = Mix(2, (mixer, g) =>
            {
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                mixer.ConnectInput(1, StreamProbe.Clip(g, _additive, SampleTime));
                mixer.SetLayerAdditive(1, true);
                mixer.SetLayerMask(1, _mask);
            });

            Assert.AreEqual(0.2f + 0.25f * 0.25f, values[0], Tolerance, "spine: base + delta 0.25 x mask 0.25");
            Assert.AreEqual(0.1f + 0.2f, values[1], Tolerance, "arm: base + delta 0.2 x mask 1");
        }

        [Test]
        public void UnconnectedLayerIsIgnoredWhateverItsWeight()
        {
            var values = Mix(3, (mixer, g) =>
            {
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                mixer.SetInputWeight(1, 1f);
                mixer.ConnectInput(2, StreamProbe.Clip(g, _overlay, SampleTime));
                mixer.DisconnectInput(2);
            });

            Assert.AreEqual(0.2f, values[0], Tolerance);
            Assert.AreEqual(0.1f, values[1], Tolerance);
        }

        /// <summary>
        /// A layer whose source is an empty mixer (the sequencer's pose layer between poses) must not override the base
        /// with the all-zero pose the job would read from it - Unity's layer mixer skips it, so does ours.
        /// </summary>
        [Test]
        public void LayerWithEmptySubMixerIsIgnored()
        {
            var values = Mix(2, (mixer, g) =>
            {
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                mixer.ConnectInput(1, AnimationLayerMixerPlayable.Create(g, 2), 0, 1f);
            });

            Assert.AreEqual(0.2f, values[0], Tolerance, "spine keeps the base");
            Assert.AreEqual(0.3f, values[2], Tolerance, "leg keeps the base");
        }

        /// <summary>Content is refreshed on evaluation: a clip connected into the sub-mixer after the layer was wired counts.</summary>
        [TestCase(1f, 0.6f)]
        [TestCase(0.5f, 0.4f)]
        public void SubMixerContentScalesTheLayer(float innerWeight, float spine)
        {
            var values = Mix(2, (mixer, g) =>
            {
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                var inner = AnimationLayerMixerPlayable.Create(g, 2);
                mixer.ConnectInput(1, inner, 0, 1f);
                g.Connect(StreamProbe.Clip(g, _overlay, SampleTime), 0, inner, 0);
                inner.SetInputWeight(0, innerWeight);
            });

            Assert.AreEqual(spine, values[0], Tolerance, "spine: lerp(0.2, 0.6, inner weight)");
        }

        [Test]
        public void LayersFoldInOrderAndNullMaskIsFullBody()
        {
            var values = Mix(3, (mixer, g) =>
            {
                mixer.ConnectInput(0, StreamProbe.Clip(g, _base, SampleTime));
                mixer.ConnectInput(1, StreamProbe.Clip(g, _overlay, SampleTime));
                mixer.ConnectInput(2, StreamProbe.Clip(g, _second, SampleTime), 0, 0.5f);
            });

            Assert.AreEqual(Mathf.Lerp(0.6f, -0.4f, 0.5f), values[0], Tolerance, "spine: overlay, then half of second");
            Assert.AreEqual(Mathf.Lerp(-0.5f, 0f, 0.5f), values[2], Tolerance, "leg: no mask = whole body");
        }

        [Test]
        public void MaskEditsArePickedUpBySync()
        {
            var graph = PlayableGraph.Create("SyncTest");
            try
            {
                var mixer = Track(WeightedLayerMixer.Create(graph, _humanoid.Animator, 2));
                mixer.SetLayerMask(1, _mask);
                Assert.IsFalse(mixer.SyncMasks(), "nothing changed yet");

                var regions = _mask.Regions;
                regions.LeftLeg = 1f;
                _mask.SetRegions(regions);
                Assert.IsTrue(mixer.SyncMasks(), "edit detected");
                Assert.IsFalse(mixer.SyncMasks(), "applied once");
            }
            finally
            {
                graph.Destroy();
                DisposeTracked();
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private WeightedLayerMixer _tracked;

        private WeightedLayerMixer Track(WeightedLayerMixer mixer) => _tracked = mixer;

        private void DisposeTracked()
        {
            _tracked?.Dispose();
            _tracked = null;
        }

        /// <summary>Builds a mixer, lets the test wire it, and returns Spine, Arm, Leg.</summary>
        private float[] Mix(int layers, Action<WeightedLayerMixer, PlayableGraph> setup)
        {
            try
            {
                return StreamProbe.Read(_humanoid.Animator, g =>
                {
                    var mixer = Track(WeightedLayerMixer.Create(g, _humanoid.Animator, layers));
                    setup(mixer, g);
                    return mixer.Playable;
                }, StreamProbe.Muscle(Spine), StreamProbe.Muscle(Arm), StreamProbe.Muscle(Leg));
            }
            finally
            {
                DisposeTracked();
            }
        }
    }
}
#endif
