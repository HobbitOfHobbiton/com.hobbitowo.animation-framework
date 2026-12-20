#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>
    /// How Unity's <see cref="AvatarMask"/> body parts map onto muscles, checked against
    /// <see cref="WeightedAvatarMask.ImportFrom"/>, plus a Unity quirk found on the way (2026-11-12).
    /// Base clip = every muscle 0, overlay = every muscle 0.5.
    /// </summary>
    public class AvatarMaskPartMappingTests
    {
        private const float Tolerance = 0.02f;

        private TestHumanoid _humanoid;
        private MuscleHandle[] _muscles;
        private AnimationClip _base;
        private AnimationClip _overlay;

        [SetUp]
        public void SetUp()
        {
            _humanoid = new TestHumanoid();
            _muscles = StreamProbe.AllMuscles();
            _overlay = TestHumanoid.MuscleClip("All", _muscles.Select(m => (m.name, 0.5f, 0.5f)).ToArray());
            _base = TestHumanoid.MuscleClip("Zero", _muscles.Select(m => (m.name, 0f, 0f)).ToArray());
        }

        [TearDown]
        public void TearDown()
        {
            _humanoid.Dispose();
            Object.DestroyImmediate(_overlay);
            Object.DestroyImmediate(_base);
        }

        /// <summary>
        /// For every body part (with Root on, see the quirk below): the muscles Unity lets through are exactly the ones
        /// <see cref="WeightedAvatarMask.ImportFrom"/> gives weight 1. Parts the test humanoid has no bones for (fingers)
        /// let nothing through and are skipped.
        /// </summary>
        [Test]
        public void ImportedRegionsMatchUnityBodyParts()
        {
            var names = _muscles.Select(m => m.name).ToArray();
            var regions = _muscles.Select(HumanoidRegions.Of).ToArray();
            for (var part = AvatarMaskBodyPart.Body; part < AvatarMaskBodyPart.LastBodyPart; part++)
            {
                var mask = PartsMask(p => p == part || p == AvatarMaskBodyPart.Root);
                var weighted = ScriptableObject.CreateInstance<WeightedAvatarMask>();
                try
                {
                    var values = StreamProbe.Read(_humanoid.Animator, g => UnityLayer(g, mask), _muscles);
                    var unity = new HashSet<string>(names.Where((_, i) => Mathf.Abs(values[i] - 0.5f) < Tolerance));
                    if (unity.Count == 0)
                        continue;

                    weighted.ImportFrom(mask, false);
                    var ours = new HashSet<string>(names.Where((n, i) => weighted.GetMuscleWeight(n, regions[i]) > 0.5f));
                    CollectionAssert.IsSubsetOf(unity, ours, $"{part}: Unity passes muscles our import leaves out");
                    var extra = ours.Except(unity).ToList();
                    CollectionAssert.IsEmpty(extra, $"{part}: our import passes muscles Unity doesn't");
                }
                finally
                {
                    Object.DestroyImmediate(mask);
                    Object.DestroyImmediate(weighted);
                }
            }
        }

        /// <summary>
        /// Quirk: with the Root part OFF, a Unity layer mixer's humanoid layer is invisible to a job reading the mixer's
        /// stream (it sees the base), although the same graph drives the Animator output correctly. So never put a Unity
        /// layer mixer with a Root-off mask upstream of a job — compare against Unity at the output instead.
        /// </summary>
        [Test]
        public void RootOffUnityLayerIsInvisibleToDownstreamJobsButAppliedAtTheOutput()
        {
            var mask = PartsMask(p => p != AvatarMaskBodyPart.Root);
            try
            {
                int spine = System.Array.FindIndex(_muscles, m => m.name == "Spine Front-Back");
                var seenByJob = StreamProbe.Read(_humanoid.Animator, g => UnityLayer(g, mask), _muscles)[spine];
                var atOutput = FinalPose.Muscle(_humanoid, g => UnityLayer(g, mask), "Spine Front-Back");

                Assert.AreEqual(0f, seenByJob, Tolerance, "a downstream job sees the base");
                Assert.AreEqual(0.5f, atOutput, Tolerance, "the output gets the layer");
            }
            finally
            {
                Object.DestroyImmediate(mask);
            }
        }

        private Playable UnityLayer(PlayableGraph graph, AvatarMask mask)
        {
            var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(StreamProbe.Clip(graph, _base, 0.5), 0, mixer, 0);
            graph.Connect(StreamProbe.Clip(graph, _overlay, 0.5), 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 1f);
            mixer.SetLayerMaskFromAvatarMask(1, mask);
            return mixer;
        }

        private static AvatarMask PartsMask(System.Func<AvatarMaskBodyPart, bool> active)
        {
            var mask = new AvatarMask();
            for (var p = AvatarMaskBodyPart.Root; p < AvatarMaskBodyPart.LastBodyPart; p++)
                mask.SetHumanoidBodyPartActive(p, active(p));
            return mask;
        }
    }
}
#endif
