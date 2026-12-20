using System;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>
    /// Reads what an animation job would receive: builds a source in a fresh manual graph, puts a probe job after it,
    /// evaluates once and returns the probe's input muscles followed by body rotation (xyzw) and position (xyz).
    /// </summary>
    public static class StreamProbe
    {
        public const int BodyValues = 7;

        private struct ProbeJob : IAnimationJob
        {
            [ReadOnly] public NativeArray<MuscleHandle> Muscles;
            public NativeArray<float> Result; // muscles, body rot xyzw, body pos xyz, valid flag

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                var input = stream.GetInputStream(0);
                if (!input.isValid)
                    return;
                var human = input.AsHuman();
                int n = Muscles.Length;
                for (int i = 0; i < n; i++)
                    Result[i] = human.GetMuscle(Muscles[i]);
                var q = human.bodyLocalRotation;
                var p = human.bodyLocalPosition;
                Result[n] = q.x; Result[n + 1] = q.y; Result[n + 2] = q.z; Result[n + 3] = q.w;
                Result[n + 4] = p.x; Result[n + 5] = p.y; Result[n + 6] = p.z;
                Result[n + 7] = 1f;
            }
        }

        public static float[] Read(Animator animator, Func<PlayableGraph, Playable> buildSource, params MuscleHandle[] muscles)
        {
            var graph = PlayableGraph.Create("StreamProbe");
            var handles = new NativeArray<MuscleHandle>(muscles, Allocator.Persistent);
            var result = new NativeArray<float>(muscles.Length + BodyValues + 1, Allocator.Persistent);
            try
            {
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(graph, "Output", animator);
                var probe = AnimationScriptPlayable.Create(graph, new ProbeJob { Muscles = handles, Result = result }, 1);
                probe.SetProcessInputs(false);
                graph.Connect(buildSource(graph), 0, probe, 0);
                probe.SetInputWeight(0, 1f);
                output.SetSourcePlayable(probe);
                graph.Evaluate(0f);
                Assert.AreEqual(1f, result[muscles.Length + BodyValues], "probe ran with a valid input stream");
                return result.ToArray();
            }
            finally
            {
                graph.Destroy();
                handles.Dispose();
                result.Dispose();
            }
        }

        /// <summary>One muscle's value.</summary>
        public static float ReadMuscle(Animator animator, Func<PlayableGraph, Playable> buildSource, string muscle)
            => Read(animator, buildSource, Muscle(muscle))[0];

        public static MuscleHandle Muscle(string name)
        {
            var handles = new MuscleHandle[MuscleHandle.muscleHandleCount];
            MuscleHandle.GetMuscleHandles(handles);
            foreach (var handle in handles)
                if (handle.name == name)
                    return handle;
            throw new ArgumentException($"No muscle '{name}'.");
        }

        public static MuscleHandle[] AllMuscles()
        {
            var handles = new MuscleHandle[MuscleHandle.muscleHandleCount];
            MuscleHandle.GetMuscleHandles(handles);
            return handles;
        }

        /// <summary>A paused clip playable at <paramref name="time"/>, without foot IK.</summary>
        public static Playable Clip(PlayableGraph graph, AnimationClip clip, double time)
        {
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            playable.SetTime(time);
            playable.Pause();
            return playable;
        }
    }
}
