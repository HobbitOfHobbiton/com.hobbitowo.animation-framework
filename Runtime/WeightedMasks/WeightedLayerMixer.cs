using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// A drop-in for <see cref="AnimationLayerMixerPlayable"/> on humanoids whose layer masks are weighted
    /// (<see cref="WeightedAvatarMask"/>; Unity <see cref="AvatarMask"/>s are converted to 0/1). Layer 0 is the base;
    /// every further layer overrides or adds by its input weight × its mask weights (see <see cref="WeightedLayerMixerJob"/>).
    /// <para>
    /// Each layer reaches the job through its own adapter — a 2-input <see cref="AnimationLayerMixerPlayable"/> with an
    /// empty base and the source on layer 1 — which passes the pose through for override layers and turns it into the
    /// delta from the clip's additive reference pose for additive layers. The graph owns the playables (destroying it
    /// destroys them); this object owns the native data and converted masks: <see cref="Dispose"/> it afterwards.
    /// </para>
    /// </summary>
    public sealed class WeightedLayerMixer : ILayerMixer
    {
        private readonly Animator _animator;
        private readonly HashSet<Transform> _humanBones;
        private readonly string[] _muscleNames;
        private readonly HumanoidRegion[] _muscleRegions;

        private readonly AnimationLayerMixerPlayable[] _adapters;
        private readonly Playable[] _sources;
        private readonly WeightedAvatarMask[] _masks;
        private readonly int[] _maskVersions;
        private readonly Dictionary<AvatarMask, WeightedAvatarMask> _converted = new();
        private readonly List<string> _boundPaths = new();

        private NativeArray<int> _layerFlags;
        private NativeArray<MuscleHandle> _muscles;
        private NativeArray<float> _muscleWeights;
        private NativeArray<float> _bodyWeights;
        private readonly TransformStreamHandle _hips;
        private NativeArray<float> _rootMotionWeights;
        private NativeArray<float4> _goalWeights;
        private NativeArray<TransformStreamHandle> _transforms;
        private NativeArray<float> _transformWeights;
        private NativeArray<float> _pose;
        private NativeArray<float> _layerContent;

        public AnimationScriptPlayable Playable { get; }
        Playable ILayerMixer.Playable => Playable;
        public int LayerCount => _adapters.Length;
        public int MuscleCount => _muscles.Length;

        /// <summary>Paths of the masks' transforms that resolved to non-human bones and are blended (union over all layers).</summary>
        public IReadOnlyList<string> BoundPaths => _boundPaths;

        public static WeightedLayerMixer Create(PlayableGraph graph, Animator animator, int layerCount)
        {
            if (!animator)
                throw new ArgumentNullException(nameof(animator));
            if (!animator.isHuman)
                throw new ArgumentException($"{animator.name} has no humanoid avatar.", nameof(animator));
            if (layerCount < 1)
                throw new ArgumentOutOfRangeException(nameof(layerCount));
            return new WeightedLayerMixer(graph, animator, layerCount);
        }

        private WeightedLayerMixer(PlayableGraph graph, Animator animator, int layerCount)
        {
            _animator = animator;
            _humanBones = HumanBones(animator);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips); // none when the rig's hierarchy is optimized away
            if (hips)
                _hips = animator.BindStreamTransform(hips);

            var handles = new MuscleHandle[MuscleHandle.muscleHandleCount];
            MuscleHandle.GetMuscleHandles(handles);
            _muscleNames = new string[handles.Length];
            _muscleRegions = new HumanoidRegion[handles.Length];
            for (int i = 0; i < handles.Length; i++)
            {
                _muscleNames[i] = handles[i].name;
                _muscleRegions[i] = HumanoidRegions.Of(handles[i]);
            }

            _muscles = new NativeArray<MuscleHandle>(handles, Allocator.Persistent);
            _pose = new NativeArray<float>(handles.Length, Allocator.Persistent);
            _layerFlags = new NativeArray<int>(layerCount, Allocator.Persistent);
            _muscleWeights = new NativeArray<float>(layerCount * handles.Length, Allocator.Persistent);
            _bodyWeights = new NativeArray<float>(layerCount, Allocator.Persistent);
            _rootMotionWeights = new NativeArray<float>(layerCount, Allocator.Persistent);
            _goalWeights = new NativeArray<float4>(layerCount, Allocator.Persistent);
            _transforms = new NativeArray<TransformStreamHandle>(0, Allocator.Persistent);
            _transformWeights = new NativeArray<float>(0, Allocator.Persistent);
            _layerContent = new NativeArray<float>(layerCount, Allocator.Persistent);

            _adapters = new AnimationLayerMixerPlayable[layerCount];
            _sources = new Playable[layerCount];
            _masks = new WeightedAvatarMask[layerCount];
            _maskVersions = new int[layerCount];

            Playable = AnimationScriptPlayable.Create(graph, default(WeightedLayerMixerJob), layerCount);
            Playable.SetProcessInputs(false);
            for (int layer = 0; layer < layerCount; layer++)
            {
                var adapter = AnimationLayerMixerPlayable.Create(graph, 2);
                adapter.SetInputWeight(0, 1f);
                adapter.SetInputWeight(1, 1f);
                graph.Connect(adapter, 0, Playable, layer);
                Playable.SetInputWeight(layer, 0f);
                _adapters[layer] = adapter;
                _sources[layer] = UnityEngine.Playables.Playable.Null;
            }

            // Refreshes the layer contents on every evaluation of the graph (main thread, before the job runs), so
            // changes deep in a layer's subtree - a sub-mixer losing its clip, a crossfade inside it - are seen too.
            var probe = ScriptPlayable<LayerContentProbe>.Create(graph);
            probe.GetBehaviour().Mixer = this;
            ScriptPlayableOutput.Create(graph, nameof(WeightedLayerMixer)).SetSourcePlayable(probe);

            ApplyMasks();
        }

        // ── Inputs ───────────────────────────────────────────────────────────

        public void ConnectInput(int layer, Playable source, int sourceOutputPort = 0, float weight = 1f)
        {
            DisconnectInput(layer);
            Playable.GetGraph().Connect(source, sourceOutputPort, _adapters[layer], 1);
            _adapters[layer].SetInputWeight(1, 1f);
            _sources[layer] = source;
            _layerFlags[layer] |= WeightedLayerMixerJob.ConnectedFlag;
            SetInputWeight(layer, weight);
            RefreshLayerContent();
        }

        /// <summary>Disconnects the layer's source (the layer is then ignored whatever its weight).</summary>
        public void DisconnectInput(int layer)
        {
            if (_sources[layer].IsValid())
                _adapters[layer].DisconnectInput(1);
            _sources[layer] = UnityEngine.Playables.Playable.Null;
            _layerFlags[layer] &= ~WeightedLayerMixerJob.ConnectedFlag;
            if (_layerContent.IsCreated)
                _layerContent[layer] = 0f;
        }

        /// <summary>The layer's source, or <see cref="UnityEngine.Playables.Playable.Null"/>.</summary>
        public Playable GetInput(int layer) => _sources[layer];
        public bool IsConnected(int layer) => _sources[layer].IsValid();

        public float GetInputWeight(int layer) => Playable.GetInputWeight(layer);
        public void SetInputWeight(int layer, float weight) => Playable.SetInputWeight(layer, weight);

        // ── Layer settings ───────────────────────────────────────────────────

        public bool IsLayerAdditive(int layer) => (_layerFlags[layer] & WeightedLayerMixerJob.AdditiveFlag) != 0;

        public void SetLayerAdditive(int layer, bool additive)
        {
            _adapters[layer].SetLayerAdditive(1, additive);
            if (additive)
                _layerFlags[layer] |= WeightedLayerMixerJob.AdditiveFlag;
            else
                _layerFlags[layer] &= ~WeightedLayerMixerJob.AdditiveFlag;
        }

        public WeightedAvatarMask GetLayerMask(int layer) => _masks[layer];

        /// <summary>Null = the whole body (like Unity's layer mixer without a mask). Ignored on layer 0.</summary>
        public void SetLayerMask(int layer, WeightedAvatarMask mask)
        {
            // The sequencer sets a mask on every connect; skip the full re-resolve when nothing changed.
            if (_masks[layer] == mask && (!mask || mask.Version == _maskVersions[layer]))
                return;
            _masks[layer] = mask;
            ApplyMasks();
        }

        /// <summary>
        /// Uses a Unity mask as 0/1 weights (converted once per mask and cached). Transforms are left out unless asked
        /// for — an AvatarMask usually lists every bone, and every bound transform becomes Animator-driven.
        /// </summary>
        public void SetLayerMaskFromAvatarMask(int layer, AvatarMask mask, bool includeTransforms = false)
        {
            if (!mask)
            {
                SetLayerMask(layer, null);
                return;
            }

            if (!_converted.TryGetValue(mask, out var weighted))
            {
                weighted = ScriptableObject.CreateInstance<WeightedAvatarMask>();
                weighted.name = $"{mask.name} (weighted)";
                weighted.hideFlags = HideFlags.DontSave;
                weighted.ImportFrom(mask, includeTransforms);
                _converted[mask] = weighted;
            }
            SetLayerMask(layer, weighted);
        }

        /// <summary>Re-applies masks edited since (their <see cref="WeightedAvatarMask.Version"/> changed). Cheap; call per frame while tuning.</summary>
        public bool SyncMasks()
        {
            RefreshLayerContent();
            for (int layer = 0; layer < _masks.Length; layer++)
            {
                var mask = _masks[layer];
                if (mask && mask.Version != _maskVersions[layer])
                {
                    ApplyMasks();
                    return true;
                }
            }
            return false;
        }

        public void Dispose()
        {
            foreach (var weighted in _converted.Values)
            {
                if (!weighted)
                    continue;
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(weighted);
                else
                    UnityEngine.Object.DestroyImmediate(weighted);
            }
            _converted.Clear();

            if (_layerFlags.IsCreated) _layerFlags.Dispose();
            if (_muscles.IsCreated) _muscles.Dispose();
            if (_muscleWeights.IsCreated) _muscleWeights.Dispose();
            if (_bodyWeights.IsCreated) _bodyWeights.Dispose();
            if (_rootMotionWeights.IsCreated) _rootMotionWeights.Dispose();
            if (_goalWeights.IsCreated) _goalWeights.Dispose();
            if (_transforms.IsCreated) _transforms.Dispose();
            if (_transformWeights.IsCreated) _transformWeights.Dispose();
            if (_pose.IsCreated) _pose.Dispose();
            if (_layerContent.IsCreated) _layerContent.Dispose();
        }

        // ── Layer content ────────────────────────────────────────────────────

        /// <summary>
        /// Recomputes how much animation each layer's source carries (see <see cref="WeightedLayerMixerJob.LayerContent"/>).
        /// Runs on every graph evaluation by itself; public for callers that rewire a subtree and evaluate in between.
        /// </summary>
        public void RefreshLayerContent()
        {
            if (!_layerContent.IsCreated)
                return;
            for (int layer = 0; layer < _sources.Length; layer++)
                _layerContent[layer] = _sources[layer].IsValid() ? ContentOf(_sources[layer], 0) : 0f;
        }

        /// <summary>
        /// 1 for anything that produces a pose itself (clip, controller, job), the weighted sum of the inputs for
        /// Unity's mixers (clamped to 1; an empty mixer = 0).
        /// </summary>
        private static float ContentOf(Playable playable, int depth)
        {
            if (!playable.IsValid())
                return 0f;
            var type = playable.GetPlayableType();
            if (type != typeof(AnimationMixerPlayable) && type != typeof(AnimationLayerMixerPlayable))
                return 1f;
            if (depth > 32)
                return 1f;

            float sum = 0f;
            int count = playable.GetInputCount();
            for (int i = 0; i < count && sum < 1f; i++)
            {
                float w = playable.GetInputWeight(i);
                if (w > 0f)
                    sum += w * ContentOf(playable.GetInput(i), depth + 1);
            }
            return math.min(sum, 1f);
        }

        private sealed class LayerContentProbe : PlayableBehaviour
        {
            public WeightedLayerMixer Mixer;
            public override void PrepareFrame(Playable playable, FrameData info) => Mixer?.RefreshLayerContent();
        }

        // ── Mask resolution ──────────────────────────────────────────────────

        private void ApplyMasks()
        {
            int muscleCount = _muscles.Length;
            for (int layer = 0; layer < _masks.Length; layer++)
            {
                var mask = _masks[layer];
                _maskVersions[layer] = mask ? mask.Version : 0;

                int offset = layer * muscleCount;
                for (int m = 0; m < muscleCount; m++)
                    _muscleWeights[offset + m] = mask ? mask.GetMuscleWeight(_muscleNames[m], _muscleRegions[m]) : 1f;

                _bodyWeights[layer] = mask ? mask.BodyWeight : 1f;
                _rootMotionWeights[layer] = mask ? mask.RootMotionWeight : 1f;
                _goalWeights[layer] = mask
                    ? new float4(mask.GetGoalWeight(AvatarIKGoal.LeftFoot), mask.GetGoalWeight(AvatarIKGoal.RightFoot),
                        mask.GetGoalWeight(AvatarIKGoal.LeftHand), mask.GetGoalWeight(AvatarIKGoal.RightHand))
                    : new float4(1f);
            }

            ApplyTransforms();
            PushJob();
        }

        private void ApplyTransforms()
        {
            // Union of every layer's resolvable non-human transforms, in first-seen order.
            var paths = new List<string>();
            var transforms = new List<Transform>();
            var root = _animator.transform;
            foreach (var mask in _masks)
            {
                if (!mask)
                    continue;
                foreach (var entry in mask.Transforms)
                {
                    if (string.IsNullOrEmpty(entry.Path) || paths.Contains(entry.Path))
                        continue;
                    var t = root.Find(entry.Path);
                    if (!t)
                    {
                        Debug.LogWarning($"[{nameof(WeightedLayerMixer)}] '{mask.name}': no transform '{entry.Path}' under {root.name}.", mask);
                        continue;
                    }
                    // Human bones are carried by muscles; binding them would fight the humanoid solve.
                    if (_humanBones.Contains(t) || t == root)
                        continue;
                    paths.Add(entry.Path);
                    transforms.Add(t);
                }
            }

            if (!SamePaths(paths))
            {
                _transforms.Dispose();
                _transforms = new NativeArray<TransformStreamHandle>(transforms.Count, Allocator.Persistent);
                for (int i = 0; i < transforms.Count; i++)
                    _transforms[i] = _animator.BindStreamTransform(transforms[i]);
                _boundPaths.Clear();
                _boundPaths.AddRange(paths);
            }

            int count = paths.Count;
            if (_transformWeights.Length != _masks.Length * count)
            {
                _transformWeights.Dispose();
                _transformWeights = new NativeArray<float>(_masks.Length * count, Allocator.Persistent);
            }
            for (int layer = 0; layer < _masks.Length; layer++)
            {
                var mask = _masks[layer];
                for (int k = 0; k < count; k++)
                    _transformWeights[layer * count + k] = mask ? WeightOf(mask, paths[k]) : 0f;
            }
        }

        private static float WeightOf(WeightedAvatarMask mask, string path)
        {
            foreach (var entry in mask.Transforms)
                if (entry.Path == path)
                    return entry.Weight;
            return 0f;
        }

        private bool SamePaths(List<string> paths)
        {
            if (paths.Count != _boundPaths.Count)
                return false;
            for (int i = 0; i < paths.Count; i++)
                if (paths[i] != _boundPaths[i])
                    return false;
            return true;
        }

        private void PushJob()
        {
            Playable.SetJobData(new WeightedLayerMixerJob
            {
                LayerFlags = _layerFlags,
                Muscles = _muscles,
                MuscleWeights = _muscleWeights,
                BodyWeights = _bodyWeights,
                Hips = _hips,
                RootMotionWeights = _rootMotionWeights,
                GoalWeights = _goalWeights,
                Transforms = _transforms,
                TransformWeights = _transformWeights,
                Pose = _pose,
                LayerContent = _layerContent,
            });
        }

        private static HashSet<Transform> HumanBones(Animator animator)
        {
            var bones = new HashSet<Transform>();
            for (var bone = HumanBodyBones.Hips; bone < HumanBodyBones.LastBone; bone++)
            {
                var t = animator.GetBoneTransform(bone);
                if (t)
                    bones.Add(t);
            }
            return bones;
        }
    }
}
