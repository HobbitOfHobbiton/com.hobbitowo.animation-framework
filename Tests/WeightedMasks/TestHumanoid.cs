#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.WeightedMasks.Tests
{
    /// <summary>
    /// A minimal humanoid built in code (T-pose skeleton + <see cref="AvatarBuilder.BuildHumanAvatar"/>) and humanoid
    /// clips made of muscle curves — so the package's tests need no licensed model or clip. Transform names equal
    /// their <see cref="HumanBodyBones"/> names.
    /// </summary>
    public sealed class TestHumanoid : System.IDisposable
    {
        public GameObject Root { get; }
        public Animator Animator { get; }
        public Avatar Avatar { get; }

        private static readonly (string name, string parent, Vector3 position)[] Bones =
        {
            ("Hips", null, new Vector3(0f, 1f, 0f)),
            ("Spine", "Hips", new Vector3(0f, 0.1f, 0f)),
            ("Chest", "Spine", new Vector3(0f, 0.15f, 0f)),
            ("Neck", "Chest", new Vector3(0f, 0.25f, 0f)),
            ("Head", "Neck", new Vector3(0f, 0.1f, 0f)),
            ("LeftShoulder", "Chest", new Vector3(-0.05f, 0.2f, 0f)),
            ("LeftUpperArm", "LeftShoulder", new Vector3(-0.1f, 0f, 0f)),
            ("LeftLowerArm", "LeftUpperArm", new Vector3(-0.25f, 0f, 0f)),
            ("LeftHand", "LeftLowerArm", new Vector3(-0.25f, 0f, 0f)),
            ("RightShoulder", "Chest", new Vector3(0.05f, 0.2f, 0f)),
            ("RightUpperArm", "RightShoulder", new Vector3(0.1f, 0f, 0f)),
            ("RightLowerArm", "RightUpperArm", new Vector3(0.25f, 0f, 0f)),
            ("RightHand", "RightLowerArm", new Vector3(0.25f, 0f, 0f)),
            ("LeftUpperLeg", "Hips", new Vector3(-0.1f, -0.05f, 0f)),
            ("LeftLowerLeg", "LeftUpperLeg", new Vector3(0f, -0.45f, 0f)),
            ("LeftFoot", "LeftLowerLeg", new Vector3(0f, -0.45f, 0f)),
            ("RightUpperLeg", "Hips", new Vector3(0.1f, -0.05f, 0f)),
            ("RightLowerLeg", "RightUpperLeg", new Vector3(0f, -0.45f, 0f)),
            ("RightFoot", "RightLowerLeg", new Vector3(0f, -0.45f, 0f)),
        };

        public TestHumanoid()
        {
            Root = new GameObject("TestHumanoid");
            var transforms = new Dictionary<string, Transform>();
            var skeleton = new List<SkeletonBone> { Skeleton(Root.transform) };
            var human = new List<HumanBone>();

            foreach (var (boneName, parent, position) in Bones)
            {
                var t = new GameObject(boneName).transform;
                t.SetParent(parent == null ? Root.transform : transforms[parent], false);
                t.localPosition = position;
                transforms[boneName] = t;
                skeleton.Add(Skeleton(t));
                human.Add(new HumanBone { boneName = boneName, humanName = boneName, limit = new HumanLimit { useDefaultValues = true } });
            }

            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
            };
            Avatar = AvatarBuilder.BuildHumanAvatar(Root, description);
            Avatar.name = "TestHumanoidAvatar";

            Animator = Root.AddComponent<Animator>();
            Animator.avatar = Avatar;
            Animator.applyRootMotion = false;
        }

        /// <summary>A humanoid clip, one second long, with linear curves per muscle (name → value at 0 and at 1).</summary>
        public static AnimationClip MuscleClip(string name, params (string muscle, float start, float end)[] curves)
        {
            var clip = new AnimationClip { name = name };
            foreach (var (muscle, start, end) in curves)
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), muscle), AnimationCurve.Linear(0f, start, 1f, end));
            return clip;
        }

        /// <summary>Makes the clip's additive reference pose its own frame at <paramref name="time"/>.</summary>
        public static void SetAdditiveReference(AnimationClip clip, float time)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.hasAdditiveReferencePose = true;
            settings.additiveReferencePoseClip = clip;
            settings.additiveReferencePoseTime = time;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        /// <summary>Bake Into Pose for rotation and position: the body motion stays in the pose instead of becoming root motion.</summary>
        public static void BakeRootIntoPose(AnimationClip clip)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopBlendOrientation = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        public void Dispose()
        {
            Object.DestroyImmediate(Root);
            Object.DestroyImmediate(Avatar);
        }

        private static SkeletonBone Skeleton(Transform t) => new()
        {
            name = t.name,
            position = t.localPosition,
            rotation = t.localRotation,
            scale = t.localScale,
        };
    }
}
#endif
