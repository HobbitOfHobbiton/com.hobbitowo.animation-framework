#if UNITY_EDITOR
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>
    /// Investigation (2026-11-12), kept as regression: what does an animation job receive from an input Unity treats
    /// as additive? Base clip: Spine Front-Back constant 0.2. Additive clip: 0.3 → 0.8 over one second, reference pose
    /// at t = 0, sampled at t = 0.5 → absolute 0.55, delta 0.25, Unity's base + additive 0.45.
    /// Findings: a job reads the clip's ABSOLUTE pose — the additive reference is applied by the layer mixer, not the
    /// clip playable. A layer mixer with an empty base and the clip on an additive layer hands the job the pure delta
    /// (an empty layer mixer is the all-zero muscle pose). <see cref="WeightedLayerMixer"/> is built on that.
    /// </summary>
    public class AdditiveStreamTests
    {
        private const string Muscle = "Spine Front-Back";
        private const double SampleTime = 0.5;
        private const float Tolerance = 0.01f;

        private TestHumanoid _humanoid;
        private AnimationClip _base;
        private AnimationClip _additive;

        [SetUp]
        public void SetUp()
        {
            _humanoid = new TestHumanoid();
            _base = TestHumanoid.MuscleClip("Base", (Muscle, 0.2f, 0.2f));
            _additive = TestHumanoid.MuscleClip("Additive", (Muscle, 0.3f, 0.8f));
            TestHumanoid.SetAdditiveReference(_additive, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            _humanoid.Dispose();
            Object.DestroyImmediate(_base);
            Object.DestroyImmediate(_additive);
        }

        [Test]
        public void SetupIsHumanoid()
        {
            Assert.IsTrue(_humanoid.Avatar.isValid, "avatar valid");
            Assert.IsTrue(_humanoid.Avatar.isHuman, "avatar human");
            Assert.IsTrue(_humanoid.Animator.isHuman, "animator human");
            Assert.IsTrue(_base.humanMotion, "clip is humanoid");
        }

        [Test]
        public void JobSeesAbsolutePoseFromClipAndDeltaFromAdditiveOverEmpty()
        {
            float plainBase = Measure(g => StreamProbe.Clip(g, _base, SampleTime));
            float unityAdditive = Measure(g => UnityAdditive(g, 1f));
            float unityAdditiveHalf = Measure(g => UnityAdditive(g, 0.5f));
            float rawAdditiveClip = Measure(g => StreamProbe.Clip(g, _additive, SampleTime));
            float referenceFrame = Measure(g => StreamProbe.Clip(g, _additive, 0.0));
            float additiveOverEmpty = Measure(g => AdditiveOverEmpty(g, _additive, SampleTime));

            string report = string.Format(CultureInfo.InvariantCulture,
                "base={0:F3} unityAdditive={1:F3} unityAdditive@0.5={2:F3} rawAdditiveClip={3:F3} referenceFrame={4:F3} additiveOverEmpty={5:F3}",
                plainBase, unityAdditive, unityAdditiveHalf, rawAdditiveClip, referenceFrame, additiveOverEmpty);

            Assert.AreEqual(0.55f, rawAdditiveClip, Tolerance, "plain clip input is absolute: " + report);
            Assert.AreEqual(0.45f, unityAdditive, Tolerance, "Unity additive = base + (clip - reference): " + report);
            Assert.AreEqual(0.325f, unityAdditiveHalf, Tolerance, "Unity additive scales the delta by the layer weight: " + report);
            Assert.AreEqual(0.25f, additiveOverEmpty, Tolerance, "additive over an empty layer mixer = the delta: " + report);
            Assert.AreEqual(unityAdditive, plainBase + additiveOverEmpty, Tolerance, "base + delta reproduces Unity: " + report);
        }

        /// <summary>The empty-base trick is only a pure delta if an empty layer mixer is the all-zero muscle pose.</summary>
        [Test]
        public void EmptyLayerMixerIsTheZeroMusclePose()
        {
            var handles = StreamProbe.AllMuscles();
            var values = StreamProbe.Read(_humanoid.Animator, EmptyLayerMixer, handles);
            for (int i = 0; i < handles.Length; i++)
                Assert.AreEqual(0f, values[i], Tolerance, handles[i].name);
        }

        [Test, Explicit("Inconclusive: the test clip's RootQ curves never reach the probe (identity even without the additive layer). Needs a real clip.")]
        public void AdditiveOverEmptyBodyRotation()
        {
            var clip = TestHumanoid.MuscleClip("BodyTurn", ("RootQ.y", 0f, 0.3826834f), ("RootQ.w", 1f, 0.9238795f));
            TestHumanoid.SetAdditiveReference(clip, 0f);
            TestHumanoid.BakeRootIntoPose(clip);
            try
            {
                var empty = StreamProbe.Read(_humanoid.Animator, EmptyLayerMixer);
                var atReference = StreamProbe.Read(_humanoid.Animator, g => AdditiveOverEmpty(g, clip, 0.0));
                var atEnd = StreamProbe.Read(_humanoid.Animator, g => AdditiveOverEmpty(g, clip, 1.0));
                Assert.Pass(string.Format(CultureInfo.InvariantCulture,
                    "body rotation: empty ({0:F3},{1:F3},{2:F3},{3:F3}) | at reference ({4:F3},{5:F3},{6:F3},{7:F3}) | at end ({8:F3},{9:F3},{10:F3},{11:F3}) | clip turns 45 deg about Y",
                    empty[0], empty[1], empty[2], empty[3], atReference[0], atReference[1], atReference[2], atReference[3],
                    atEnd[0], atEnd[1], atEnd[2], atEnd[3]));
            }
            finally
            {
                Object.DestroyImmediate(clip);
            }
        }

        private float Measure(System.Func<PlayableGraph, Playable> buildSource)
            => StreamProbe.ReadMuscle(_humanoid.Animator, buildSource, Muscle);

        private Playable UnityAdditive(PlayableGraph graph, float weight)
        {
            var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(StreamProbe.Clip(graph, _base, SampleTime), 0, mixer, 0);
            graph.Connect(StreamProbe.Clip(graph, _additive, SampleTime), 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, weight);
            mixer.SetLayerAdditive(1, true);
            return mixer;
        }

        private static Playable AdditiveOverEmpty(PlayableGraph graph, AnimationClip clip, double time)
        {
            var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(StreamProbe.Clip(graph, clip, time), 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 1f);
            mixer.SetLayerAdditive(1, true);
            return mixer;
        }

        private static Playable EmptyLayerMixer(PlayableGraph graph)
        {
            var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
            mixer.SetInputWeight(0, 1f);
            return mixer;
        }
    }
}
#endif
