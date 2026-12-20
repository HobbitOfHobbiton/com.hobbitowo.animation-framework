using System.Collections;
using System.Linq;
using Cysharp.Threading.Tasks;
using Hobbitowo.Animation.Playables;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Hobbitowo.Animation.Samples.Tests.SampleTestUtility;

namespace Hobbitowo.Animation.Samples.Tests
{
    public class PlayableRunnerSampleTests
    {
        private const string PrefabGuid = "bceeee5a89214c08b53461c6971f7434";
        private const string SceneGuid = "39be2efe2a02483e8049c125aa7d4a32";

        [UnityTest]
        public IEnumerator PlaysEveryAction_WithoutErrors()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf(PrefabGuid));
            Assert.IsNotNull(prefab, "no prefab");
            var instance = Object.Instantiate(prefab);
            try
            {
                var sample = instance.GetComponent<PlayableRunnerSample>();
                Assert.IsNotNull(sample, "the sample isn't on the prefab's root");
                Assert.IsTrue(instance.GetComponent<Animator>().isHuman);

                sample.Speed = 3f;
                yield return Frames(10);
                AssertUpright(instance.GetComponent<Animator>(), "jogging");
                sample.ToggleCrouch();
                sample.ToggleSword();
                yield return Frames(10);
                sample.ToggleCrouch();
                sample.ToggleSword();

                foreach (var name in new[] { "Jab", "Cross", "SwordPose" }) Wrapper(name);
                var combo = sample.Combo();
                yield return Frames(5);
                Assert.AreEqual(UniTaskStatus.Pending, combo.Status, "the combo runs on");
                foreach (var name in new[] { "Interact", "PickUp", "Hit", "Death" })
                {
                    sample.Play(Wrapper(name)).Forget();
                    yield return Frames(5);
                }
                sample.StopOneShots();
                yield return Frames(30);
            }
            finally
            {
                Object.Destroy(instance);
            }
        }

        [UnityTest]
        public IEnumerator SceneLoads_AndRuns()
        {
            yield return LoadScene(SceneGuid);
            try
            {
                var samples = LoadedScene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<PlayableRunnerSample>()).ToArray();
                Assert.AreEqual(1, samples.Length);
                Assert.IsTrue(LoadedScene.GetRootGameObjects().Any(go => go.GetComponentInChildren<Camera>()), "no camera");
                yield return Frames(10);
            }
            finally
            {
                UnloadScene();
            }
            yield return null;
        }

        private static AnimationWrapper Wrapper(string name)
        {
            string folder = System.IO.Path.GetDirectoryName(PathOf(PrefabGuid)).Replace('\\', '/');
            var wrapper = AssetDatabase.LoadAssetAtPath<AnimationWrapper>($"{folder}/Wrappers/{name}.asset");
            Assert.IsNotNull(wrapper, name);
            Assert.IsTrue(wrapper.HasClip, name + " has no clip");
            return wrapper;
        }
    }
}
