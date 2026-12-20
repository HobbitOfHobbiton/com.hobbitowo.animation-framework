using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hobbitowo.Animation.Samples.Tests
{
    /// <summary>
    /// Helpers for the samples' tests. Assets are found by GUID, so the tests work wherever the Package Manager imported the
    /// samples (their metas travel with them).
    /// </summary>
    public static class SampleTestUtility
    {
        public const string MannequinGuid = "9b7ebf6832eb4f40b27413bf00e54226";

        public static string MannequinPath => PathOf(MannequinGuid);

        /// <summary>The asset's path; fails the test when it isn't imported (import Shared Content with the sample).</summary>
        public static string PathOf(string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Assert.IsFalse(string.IsNullOrEmpty(path), $"asset {guid} isn't in the project: import Shared Content and this sample");
            return path;
        }

        /// <summary>Loads the scene additively in Play mode; <see cref="LoadedScene"/> is it afterwards.</summary>
        public static IEnumerator LoadScene(string guid)
        {
            string path = PathOf(guid);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive));
            LoadedScene = SceneManager.GetSceneByPath(path);
            Assert.IsTrue(LoadedScene.isLoaded, path);
        }

        public static Scene LoadedScene { get; private set; }

        public static void UnloadScene()
        {
            if (LoadedScene.IsValid() && LoadedScene.isLoaded) SceneManager.UnloadSceneAsync(LoadedScene);
        }

        public static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>Standing, not tipped over: the head well above the character's root and above the hips.</summary>
        public static void AssertUpright(Animator animator, string when)
        {
            Vector3 root = animator.transform.position;
            Vector3 head = animator.GetBoneTransform(HumanBodyBones.Head).position;
            Vector3 hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
            Assert.Greater(head.y - root.y, 1.2f, $"{when}: head at {head:F2}, root at {root:F2}");
            Assert.Greater(head.y - hips.y, 0.4f, $"{when}: head at {head:F2}, hips at {hips:F2}");
        }
    }
}
