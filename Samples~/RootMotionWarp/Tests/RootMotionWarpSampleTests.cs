using System.Collections;
using System.Linq;
using Hobbitowo.Animation.RootMotion;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Hobbitowo.Animation.Samples.Tests.SampleTestUtility;

namespace Hobbitowo.Animation.Samples.Tests
{
    public class RootMotionWarpSampleTests
    {
        private const string SceneGuid = "6a1717221e91439f811da7048b5022aa";

        [UnityTest]
        public IEnumerator LandsEveryMoveOnItsTarget()
        {
            yield return LoadScene(SceneGuid);
            try
            {
                var sample = LoadedScene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<RootMotionWarpSample>()).Single();
                foreach (var move in new[] { sample.Roll, sample.Dash, sample.Climb })
                {
                    Vector3 baked = RootMotionClip.Displacement(move.clip, 1f);
                    Assert.Less(Vector3.Distance(baked, move.clipMotion), 0.001f, $"{move.label}: the scene's clip motion {move.clipMotion:F4} is stale, Displacement gives {baked:F4}");
                    Assert.Greater(baked.magnitude, 0.3f, $"{move.label} travels {baked:F2}: not a root-motion clip?");
                }
                Assert.AreEqual(3, sample.Markers.Length);
                yield return Frames(5);

                var runs = new[] { (sample.Roll, sample.Markers[0]), (sample.Dash, sample.Markers[1]), (sample.Roll, sample.Markers[2]), (sample.Climb, sample.Ledge) };
                foreach (var (move, target) in runs)
                {
                    Vector3 from = sample.transform.position;
                    Assert.IsTrue(sample.Play(move, target), move.label);
                    yield return UntilIdle(sample);
                    float miss = Vector3.Distance(sample.transform.position, target.position);
                    Assert.Less(miss, 0.05f, $"{move.label} from {from:F2} to {target.name} {target.position:F2}: landed at {sample.transform.position:F3}");
                    AssertUpright(sample.GetComponent<Animator>(), $"after {move.label}");
                }

                // Plain root motion travels the clip's own distance instead.
                sample.ResetPosition();
                sample.Warp = false;
                yield return Frames(20); // the last move's fade out
                Vector3 start = sample.transform.position;
                Assert.IsTrue(sample.Play(sample.Roll, sample.Markers[0]));
                yield return UntilIdle(sample);
                float travelled = Vector3.ProjectOnPlane(sample.transform.position - start, Vector3.up).magnitude;
                float authored = Vector3.ProjectOnPlane(sample.Roll.clipMotion, Vector3.up).magnitude * sample.GetComponent<Animator>().humanScale;
                Assert.AreEqual(authored, travelled, 0.3f, "without the warp the roll travels about its authored distance (less what the crossfade in holds back)");
                Assert.Greater(Vector3.Distance(sample.transform.position, sample.Markers[0].position), 1f, "and misses the target");
            }
            finally
            {
                UnloadScene();
            }
            yield return null;
        }

        private static IEnumerator UntilIdle(RootMotionWarpSample sample)
        {
            float timeout = Time.time + 10f;
            while (sample.Busy && Time.time < timeout) yield return null;
            Assert.IsFalse(sample.Busy, "the move never ended");
        }
    }
}
