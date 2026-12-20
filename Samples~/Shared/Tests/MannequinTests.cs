using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Hobbitowo.Animation.Samples.Tests.SampleTestUtility;

namespace Hobbitowo.Animation.Samples.Tests
{
    /// <summary>The trimmed Quaternius mannequin imports as a valid humanoid, facing +Z, with every clip the samples use.</summary>
    public class MannequinTests
    {
        private static readonly string[] Loops =
            { "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Sprint_Loop", "Crouch_Idle_Loop", "Crouch_Fwd_Loop", "Sword_Idle", "Pistol_Idle_Loop" };
        private static readonly string[] OneShots =
        {
            "Interact", "PickUp_Table", "Punch_Jab", "Punch_Cross", "Hit_Chest", "Death01", "Pistol_Aim_Down", "Pistol_Aim_Neutral",
            "Pistol_Aim_Up", "Pistol_Shoot", "Roll", "Sword_Dash", "ClimbUp_1m",
        };

        [Test]
        public void Mannequin_IsAValidHumanoid()
        {
            var avatar = AssetDatabase.LoadAllAssetsAtPath(MannequinPath).OfType<Avatar>().SingleOrDefault();
            Assert.IsNotNull(avatar, "no avatar imported");
            Assert.IsTrue(avatar.isValid, "avatar invalid");
            Assert.IsTrue(avatar.isHuman, "avatar not humanoid");
        }

        [Test]
        public void Mannequin_HasEveryClip_LoopsLooping()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(MannequinPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);
            Assert.That(clips.Keys, Is.EquivalentTo(Loops.Concat(OneShots)));
            foreach (var name in Loops) Assert.IsTrue(clips[name].isLooping, name);
            foreach (var name in OneShots) Assert.IsFalse(clips[name].isLooping, name);
            foreach (var clip in clips.Values)
            {
                Assert.IsTrue(clip.isHumanMotion, clip.name);
                Assert.Greater(clip.length, 0.1f, clip.name);
            }
        }

        [Test]
        public void Mannequin_TravelsOnlyInTheRootMotionClips()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(MannequinPath).OfType<AnimationClip>().ToDictionary(c => c.name);
            foreach (var name in new[] { "Roll", "Sword_Dash", "ClimbUp_1m" })
                Assert.Greater(clips[name].averageSpeed.magnitude * clips[name].length, 1f, name);
            foreach (var name in new[] { "Walk_Loop", "Idle_Loop", "Interact" })
                Assert.Less(clips[name].averageSpeed.magnitude * clips[name].length, 0.05f, name);
        }

        /// <summary>The samples' cameras look down -Z at the characters, so the mannequin must face +Z (its left foot on -X).</summary>
        [Test]
        public void Mannequin_FacesPositiveZ()
        {
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MannequinPath));
            try
            {
                var animator = instance.GetComponent<Animator>();
                Vector3 left = animator.GetBoneTransform(HumanBodyBones.LeftFoot).position;
                Vector3 right = animator.GetBoneTransform(HumanBodyBones.RightFoot).position;
                Assert.Less(left.x, right.x, $"left foot {left:F2}, right foot {right:F2}");
                Transform toes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                if (toes) Assert.Greater(toes.position.z, left.z, "the toes point forward");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        /// <summary>The trimmed re-export keeps the source pack's scale, facing and bone axes (when the pack is in the project).</summary>
        [Test]
        public void Mannequin_RestPose_MatchesTheSourcePack()
        {
            var source = AssetDatabase.FindAssets("UAL1_Standard t:Model").Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => System.IO.Path.GetFileNameWithoutExtension(p) == "UAL1_Standard").Select(AssetDatabase.LoadAssetAtPath<GameObject>).FirstOrDefault();
            if (!source) Assert.Ignore("the Quaternius source pack (UAL1_Standard) isn't in this project");
            var trimmed = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MannequinPath));
            var original = Object.Instantiate(source);
            try
            {
                var a = trimmed.GetComponent<Animator>();
                var b = original.GetComponent<Animator>();
                foreach (var bone in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightFoot })
                {
                    Transform ta = a.GetBoneTransform(bone), tb = b.GetBoneTransform(bone);
                    Assert.Less(Vector3.Distance(ta.position, tb.position), 0.01f, $"{bone} position {ta.position:F3} vs {tb.position:F3}");
                    Assert.Less(Quaternion.Angle(ta.rotation, tb.rotation), 1f, $"{bone} rotation {ta.rotation.eulerAngles:F1} vs {tb.rotation.eulerAngles:F1}");
                }
                Assert.AreEqual(b.humanScale, a.humanScale, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(trimmed);
                Object.DestroyImmediate(original);
            }
        }
    }
}
