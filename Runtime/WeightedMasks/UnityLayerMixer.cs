using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// <see cref="ILayerMixer"/> over Unity's own <see cref="AnimationLayerMixerPlayable"/> — the fallback for rigs the
    /// weighted mixer can't drive (generic). A <see cref="WeightedAvatarMask"/> is reduced to Unity's on/off mask: a body
    /// part is on when its regions average at least 0.5, a transform when its weight is at least 0.5; per-muscle
    /// overrides are ignored.
    /// </summary>
    public sealed class UnityLayerMixer : ILayerMixer
    {
        private readonly AnimationLayerMixerPlayable _mixer;
        private readonly bool[] _additive;
        private readonly WeightedAvatarMask[] _weightedMasks;
        private readonly int[] _versions;
        private readonly Dictionary<WeightedAvatarMask, AvatarMask> _reduced = new();
        private AvatarMask _fullBody;

        public Playable Playable => _mixer;
        public AnimationLayerMixerPlayable Mixer => _mixer;
        public int LayerCount => _mixer.GetInputCount();

        public UnityLayerMixer(PlayableGraph graph, int layerCount)
        {
            _mixer = AnimationLayerMixerPlayable.Create(graph, layerCount);
            _additive = new bool[layerCount];
            _weightedMasks = new WeightedAvatarMask[layerCount];
            _versions = new int[layerCount];
        }

        public void ConnectInput(int layer, Playable source, int sourceOutputPort = 0, float weight = 1f)
        {
            if (_mixer.GetInput(layer).IsValid())
                _mixer.DisconnectInput(layer);
            _mixer.ConnectInput(layer, source, sourceOutputPort, weight);
        }

        public void DisconnectInput(int layer) => _mixer.DisconnectInput(layer);
        public Playable GetInput(int layer) => _mixer.GetInput(layer);

        public float GetInputWeight(int layer) => _mixer.GetInputWeight(layer);
        public void SetInputWeight(int layer, float weight) => _mixer.SetInputWeight(layer, weight);

        public bool IsLayerAdditive(int layer) => _additive[layer];

        public void SetLayerAdditive(int layer, bool additive)
        {
            _additive[layer] = additive;
            _mixer.SetLayerAdditive((uint)layer, additive);
        }

        public void SetLayerMask(int layer, WeightedAvatarMask mask)
        {
            _weightedMasks[layer] = mask;
            _versions[layer] = mask ? mask.Version : 0;
            _mixer.SetLayerMaskFromAvatarMask((uint)layer, mask ? Reduce(mask, rebuild: false) : FullBody());
        }

        public void SetLayerMaskFromAvatarMask(int layer, AvatarMask mask, bool includeTransforms = false)
        {
            _weightedMasks[layer] = null;
            _mixer.SetLayerMaskFromAvatarMask((uint)layer, mask ? mask : FullBody());
        }

        public bool SyncMasks()
        {
            bool changed = false;
            for (int layer = 0; layer < _weightedMasks.Length; layer++)
            {
                var mask = _weightedMasks[layer];
                if (!mask || mask.Version == _versions[layer])
                    continue;
                _versions[layer] = mask.Version;
                _mixer.SetLayerMaskFromAvatarMask((uint)layer, Reduce(mask, rebuild: true));
                changed = true;
            }
            return changed;
        }

        public void Dispose()
        {
            foreach (var mask in _reduced.Values)
                Destroy(mask);
            _reduced.Clear();
            Destroy(_fullBody);
        }

        private AvatarMask Reduce(WeightedAvatarMask mask, bool rebuild)
        {
            if (_reduced.TryGetValue(mask, out var reduced) && !rebuild)
                return reduced;
            if (!reduced)
            {
                reduced = new AvatarMask { name = $"{mask.name} (binary)", hideFlags = HideFlags.DontSave };
                _reduced[mask] = reduced;
            }

            var r = mask.Regions;
            bool On(float weight) => weight >= 0.5f;
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, On(mask.RootMotionWeight));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, On((r.Spine + r.Chest + r.UpperChest) / 3f));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, On((r.Neck + r.Head) / 2f));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, On(r.LeftArm));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, On(r.RightArm));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, On(r.LeftFingers));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, On(r.RightFingers));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, On(r.LeftLeg));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, On(r.RightLeg));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, On(mask.GetGoalWeight(AvatarIKGoal.LeftFoot)));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, On(mask.GetGoalWeight(AvatarIKGoal.RightFoot)));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, On(mask.GetGoalWeight(AvatarIKGoal.LeftHand)));
            reduced.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, On(mask.GetGoalWeight(AvatarIKGoal.RightHand)));

            reduced.transformCount = mask.Transforms.Count;
            for (int i = 0; i < mask.Transforms.Count; i++)
            {
                reduced.SetTransformPath(i, mask.Transforms[i].Path);
                reduced.SetTransformActive(i, On(mask.Transforms[i].Weight));
            }
            return reduced;
        }

        private AvatarMask FullBody()
        {
            if (_fullBody)
                return _fullBody;
            _fullBody = new AvatarMask { name = "Full Body", hideFlags = HideFlags.DontSave };
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
                _fullBody.SetHumanoidBodyPartActive(part, true);
            return _fullBody;
        }

        private static void Destroy(Object obj)
        {
            if (!obj)
                return;
            if (Application.isPlaying)
                Object.Destroy(obj);
            else
                Object.DestroyImmediate(obj);
        }
    }
}
