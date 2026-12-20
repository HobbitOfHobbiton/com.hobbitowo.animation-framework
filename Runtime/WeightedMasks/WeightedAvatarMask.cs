using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// An avatar mask with weights instead of on/off. Humanoid: a weight per <see cref="HumanoidRegion"/>, optionally
    /// overridden per muscle (stored by muscle name, so it survives Unity reordering muscles), plus hips, root motion
    /// and the four IK goals. Generic: transforms by path relative to the Animator, each with its own weight — for a
    /// humanoid these are the non-human bones (twist, attach, props) the clips animate.
    /// Applied by <see cref="HumanoidMaskMixer"/>; <see cref="Version"/> changes on every edit so a running mixer can
    /// pick edits up (<see cref="HumanoidMaskMixer.SyncMask"/>).
    /// </summary>
    [CreateAssetMenu(menuName = "Hobbitowo/Weighted Avatar Mask", fileName = "WeightedAvatarMask")]
    public class WeightedAvatarMask : ScriptableObject
    {
        public enum Preset
        {
            /// <summary>Spine 0.25 → chest 0.5 → upper chest 0.8 → neck 0.9 → head, arms 1; legs, hips, root 0.</summary>
            UpperBodyRamp,
            /// <summary>Like Unity's upper-body mask: everything above the hips 1.</summary>
            UpperBody,
            ArmsOnly,
            FullBody,
            None,
        }

        [Serializable]
        public struct MuscleWeight
        {
            public string Muscle;
            [Range(0, 1)] public float Weight;
        }

        [Serializable]
        public struct TransformWeight
        {
            public string Path;
            [Range(0, 1)] public float Weight;
        }

        [SerializeField] private HumanoidRegionWeights _regions = PresetRegions(Preset.UpperBodyRamp);
        [SerializeField] private List<MuscleWeight> _muscleOverrides = new();

        [Tooltip("Hips position and rotation.")]
        [SerializeField, Range(0, 1)] private float _body;
        [SerializeField, Range(0, 1)] private float _rootMotion;
        [SerializeField, Range(0, 1)] private float _leftFootGoal;
        [SerializeField, Range(0, 1)] private float _rightFootGoal;
        [SerializeField, Range(0, 1)] private float _leftHandGoal = 1f;
        [SerializeField, Range(0, 1)] private float _rightHandGoal = 1f;

        [SerializeField] private List<TransformWeight> _transforms = new();

        private static int s_nextVersion = 1;

        /// <summary>Changes on every edit (inspector, undo, API); never persisted.</summary>
        public int Version { get; private set; }

        public HumanoidRegionWeights Regions => _regions;
        public IReadOnlyList<MuscleWeight> MuscleOverrides => _muscleOverrides;
        public IReadOnlyList<TransformWeight> Transforms => _transforms;
        public float BodyWeight => _body;
        public float RootMotionWeight => _rootMotion;

        public float GetGoalWeight(AvatarIKGoal goal) => goal switch
        {
            AvatarIKGoal.LeftFoot => _leftFootGoal,
            AvatarIKGoal.RightFoot => _rightFootGoal,
            AvatarIKGoal.LeftHand => _leftHandGoal,
            _ => _rightHandGoal,
        };

        /// <summary>The override for this muscle if there is one, else its region's weight.</summary>
        public float GetMuscleWeight(MuscleHandle muscle) => GetMuscleWeight(muscle.name, HumanoidRegions.Of(muscle));

        public float GetMuscleWeight(string muscleName, HumanoidRegion region)
            => TryGetOverride(muscleName, out float weight) ? weight : _regions[region];

        public bool TryGetOverride(string muscleName, out float weight)
        {
            foreach (var entry in _muscleOverrides)
            {
                if (entry.Muscle == muscleName)
                {
                    weight = entry.Weight;
                    return true;
                }
            }
            weight = 0f;
            return false;
        }

        public void SetRegions(HumanoidRegionWeights regions)
        {
            _regions = regions;
            MarkChanged();
        }

        public void SetMuscleOverride(string muscleName, float weight)
        {
            var entry = new MuscleWeight { Muscle = muscleName, Weight = Mathf.Clamp01(weight) };
            int index = _muscleOverrides.FindIndex(e => e.Muscle == muscleName);
            if (index >= 0)
                _muscleOverrides[index] = entry;
            else
                _muscleOverrides.Add(entry);
            MarkChanged();
        }

        public void ClearMuscleOverride(string muscleName)
        {
            if (_muscleOverrides.RemoveAll(e => e.Muscle == muscleName) > 0)
                MarkChanged();
        }

        public void SetBodyWeights(float body, float rootMotion)
        {
            _body = Mathf.Clamp01(body);
            _rootMotion = Mathf.Clamp01(rootMotion);
            MarkChanged();
        }

        public void SetGoalWeight(AvatarIKGoal goal, float weight)
        {
            weight = Mathf.Clamp01(weight);
            switch (goal)
            {
                case AvatarIKGoal.LeftFoot: _leftFootGoal = weight; break;
                case AvatarIKGoal.RightFoot: _rightFootGoal = weight; break;
                case AvatarIKGoal.LeftHand: _leftHandGoal = weight; break;
                default: _rightHandGoal = weight; break;
            }
            MarkChanged();
        }

        public void SetTransformWeight(string path, float weight)
        {
            var entry = new TransformWeight { Path = path, Weight = Mathf.Clamp01(weight) };
            int index = _transforms.FindIndex(e => e.Path == path);
            if (index >= 0)
                _transforms[index] = entry;
            else
                _transforms.Add(entry);
            MarkChanged();
        }

        public void RemoveTransform(string path)
        {
            if (_transforms.RemoveAll(e => e.Path == path) > 0)
                MarkChanged();
        }

        /// <summary>Sets regions, hips, root motion and goals; clears muscle overrides; leaves transforms alone.</summary>
        public void ApplyPreset(Preset preset)
        {
            _regions = PresetRegions(preset);
            _muscleOverrides.Clear();
            bool full = preset == Preset.FullBody;
            bool hands = preset != Preset.None;
            _body = _rootMotion = full ? 1f : 0f;
            _leftFootGoal = _rightFootGoal = full ? 1f : 0f;
            _leftHandGoal = _rightHandGoal = hands ? 1f : 0f;
            MarkChanged();
        }

        public static HumanoidRegionWeights PresetRegions(Preset preset)
        {
            switch (preset)
            {
                case Preset.UpperBodyRamp:
                    var ramp = HumanoidRegionWeights.All(1f);
                    ramp.Spine = 0.25f;
                    ramp.Chest = 0.5f;
                    ramp.UpperChest = 0.8f;
                    ramp.Neck = 0.9f;
                    ramp.LeftLeg = ramp.RightLeg = 0f;
                    return ramp;
                case Preset.UpperBody:
                    var upper = HumanoidRegionWeights.All(1f);
                    upper.LeftLeg = upper.RightLeg = 0f;
                    return upper;
                case Preset.ArmsOnly:
                    return new HumanoidRegionWeights { LeftArm = 1f, RightArm = 1f, LeftFingers = 1f, RightFingers = 1f };
                case Preset.FullBody:
                    return HumanoidRegionWeights.All(1f);
                default:
                    return default;
            }
        }

        /// <summary>
        /// Takes a Unity <see cref="AvatarMask"/> as a 0/1 starting point: humanoid body parts map onto regions
        /// (Body → spine/chest/upper chest, Root → hips + root motion, Head → neck/head, IK parts → goals).
        /// Transforms are optional — an AvatarMask usually lists every bone, and every bound transform becomes
        /// Animator-driven.
        /// </summary>
        public void ImportFrom(AvatarMask mask, bool includeTransforms)
        {
            if (!mask)
                return;

            float Part(AvatarMaskBodyPart part) => mask.GetHumanoidBodyPartActive(part) ? 1f : 0f;

            _regions = new HumanoidRegionWeights
            {
                Spine = Part(AvatarMaskBodyPart.Body),
                Chest = Part(AvatarMaskBodyPart.Body),
                UpperChest = Part(AvatarMaskBodyPart.Body),
                Neck = Part(AvatarMaskBodyPart.Head),
                Head = Part(AvatarMaskBodyPart.Head),
                LeftArm = Part(AvatarMaskBodyPart.LeftArm),
                RightArm = Part(AvatarMaskBodyPart.RightArm),
                LeftFingers = Part(AvatarMaskBodyPart.LeftFingers),
                RightFingers = Part(AvatarMaskBodyPart.RightFingers),
                LeftLeg = Part(AvatarMaskBodyPart.LeftLeg),
                RightLeg = Part(AvatarMaskBodyPart.RightLeg),
            };
            _muscleOverrides.Clear();
            _body = _rootMotion = Part(AvatarMaskBodyPart.Root); // Unity's Body part is the torso only: the hips go with Root
            _leftFootGoal = Part(AvatarMaskBodyPart.LeftFootIK);
            _rightFootGoal = Part(AvatarMaskBodyPart.RightFootIK);
            _leftHandGoal = Part(AvatarMaskBodyPart.LeftHandIK);
            _rightHandGoal = Part(AvatarMaskBodyPart.RightHandIK);

            if (includeTransforms)
            {
                _transforms.Clear();
                for (int i = 0; i < mask.transformCount; i++)
                {
                    string path = mask.GetTransformPath(i);
                    if (!string.IsNullOrEmpty(path))
                        _transforms.Add(new TransformWeight { Path = path, Weight = mask.GetTransformActive(i) ? 1f : 0f });
                }
            }
            MarkChanged();
        }

        /// <summary>Bumps <see cref="Version"/>; call after editing the serialized data directly (editor tools, undo).</summary>
        public void MarkChanged() => Version = s_nextVersion++;

        private void OnEnable() => MarkChanged();
        private void OnValidate() => MarkChanged();
    }
}
