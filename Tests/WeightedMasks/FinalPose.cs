#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>
    /// Drives the Animator output with a source once and reads the resulting pose back from the transforms
    /// (<see cref="HumanPoseHandler"/>, muscles in <see cref="HumanTrait.MuscleName"/> order). Slower and slightly lossy
    /// (transform round trip; muscles of absent bones read 0), but it is what the character actually shows.
    /// </summary>
    public static class FinalPose
    {
        public static float[] Muscles(TestHumanoid humanoid, Func<PlayableGraph, Playable> buildSource)
        {
            var graph = PlayableGraph.Create("FinalPose");
            try
            {
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(graph, "Output", humanoid.Animator);
                output.SetSourcePlayable(buildSource(graph));
                graph.Evaluate(0f);

                var handler = new HumanPoseHandler(humanoid.Avatar, humanoid.Root.transform);
                var pose = new HumanPose();
                handler.GetHumanPose(ref pose);
                handler.Dispose();
                return pose.muscles;
            }
            finally
            {
                graph.Destroy();
            }
        }

        public static float Muscle(TestHumanoid humanoid, Func<PlayableGraph, Playable> buildSource, string muscle)
            => Muscles(humanoid, buildSource)[Array.IndexOf(HumanTrait.MuscleName, muscle)];
    }
}
#endif
