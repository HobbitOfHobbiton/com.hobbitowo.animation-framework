using System.Collections;
using System.Linq;
using Hobbitowo.WeightedMasks.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Hobbitowo.Animation.Samples.Tests.SampleTestUtility;

namespace Hobbitowo.Animation.Samples.Tests
{
    public class WeightedMasksSampleTests
    {
        private const string SceneGuid = "42ef2deefe9e0fa4ba3fd813f89738ac";

        [UnityTest]
        public IEnumerator SceneLoads_AndTheUpperBodyPresetMatchesUnitysMask()
        {
            yield return LoadScene(SceneGuid);
            try
            {
                var rigs = LoadedScene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<WeightedMaskComparison>())
                    .ToDictionary(r => r.CurrentMode);
                Assert.That(rigs.Keys, Is.EquivalentTo(new[]
                    { WeightedMaskComparison.Mode.UnityAvatarMask, WeightedMaskComparison.Mode.Binary, WeightedMaskComparison.Mode.Weighted }));
                yield return Frames(10);

                foreach (var rig in rigs.Values) AssertUpright(rig.GetComponent<Animator>(), rig.CurrentMode.ToString());
                var unity = rigs[WeightedMaskComparison.Mode.UnityAvatarMask].GetComponent<Animator>();
                var binary = rigs[WeightedMaskComparison.Mode.Binary].GetComponent<Animator>();
                foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftUpperLeg })
                {
                    // Exact parity is the package's WeightedMasks tests' job; this catches the sample's wiring (a wrong mask or clip
                    // is tens of degrees off). Two independent graphs on a fast jog drift a degree or two apart between runs.
                    float angle = Quaternion.Angle(unity.GetBoneTransform(bone).localRotation, binary.GetBoneTransform(bone).localRotation);
                    Assert.Less(angle, 3f, $"{bone}: the upper body preset should pose it as Unity's mask does");
                }
            }
            finally
            {
                UnloadScene();
            }
            yield return null;
        }
    }
}
