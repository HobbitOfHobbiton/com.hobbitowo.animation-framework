#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>`LayerMixer.Create` and the generic (non-humanoid) fallback.</summary>
    public class LayerMixerFactoryTests
    {
        [Test]
        public void HumanoidGetsTheWeightedMixerGenericGetsUnitys()
        {
            using var humanoid = new TestHumanoid();
            var generic = new GameObject("Generic").AddComponent<Animator>();
            var graph = PlayableGraph.Create("Factory");
            ILayerMixer weighted = null, unity = null;
            try
            {
                weighted = LayerMixer.Create(graph, humanoid.Animator, 3);
                unity = LayerMixer.Create(graph, generic, 3);
                Assert.IsInstanceOf<WeightedLayerMixer>(weighted);
                Assert.IsInstanceOf<UnityLayerMixer>(unity);
                Assert.AreEqual(3, weighted.LayerCount);
                Assert.AreEqual(3, unity.LayerCount);
            }
            finally
            {
                graph.Destroy();
                weighted?.Dispose();
                unity?.Dispose();
                Object.DestroyImmediate(generic.gameObject);
            }
        }

        /// <summary>The Unity fallback reduces a weighted mask to on/off at 0.5, region averages per body part.</summary>
        [Test]
        public void UnityFallbackReducesWeightedMaskToBinary()
        {
            using var humanoid = new TestHumanoid();
            var mask = ScriptableObject.CreateInstance<WeightedAvatarMask>(); // upper-body ramp: body avg 0.52, legs 0
            var overlay = TestHumanoid.MuscleClip("Overlay", ("Spine Front-Back", 0.5f, 0.5f), ("Left Upper Leg Front-Back", 0.5f, 0.5f));
            var baseClip = TestHumanoid.MuscleClip("Base", ("Spine Front-Back", 0f, 0f), ("Left Upper Leg Front-Back", 0f, 0f));
            UnityLayerMixer mixer = null;
            try
            {
                var muscles = FinalPose.Muscles(humanoid, g =>
                {
                    mixer = new UnityLayerMixer(g, 2);
                    mixer.ConnectInput(0, StreamProbe.Clip(g, baseClip, 0.5));
                    mixer.ConnectInput(1, StreamProbe.Clip(g, overlay, 0.5));
                    mixer.SetLayerMask(1, mask);
                    return mixer.Playable;
                });
                Assert.AreEqual(0.5f, muscles[System.Array.IndexOf(HumanTrait.MuscleName, "Spine Front-Back")], 0.02f, "body on");
                Assert.AreEqual(0f, muscles[System.Array.IndexOf(HumanTrait.MuscleName, "Left Upper Leg Front-Back")], 0.02f, "legs off");
            }
            finally
            {
                mixer?.Dispose();
                Object.DestroyImmediate(mask);
                Object.DestroyImmediate(overlay);
                Object.DestroyImmediate(baseClip);
            }
        }
    }
}
#endif
