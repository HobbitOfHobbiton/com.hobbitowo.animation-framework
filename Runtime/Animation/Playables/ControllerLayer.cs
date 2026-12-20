using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>One Animator Controller of a <see cref="ControllerLayer"/>, with its weight in the layer.</summary>
    public sealed class LayerController
    {
        internal readonly HashSet<int> Parameters = new();
        internal float Rate;
        internal UniTaskCompletionSource Settled;

        public RuntimeAnimatorController Controller { get; }
        /// <summary>To read its state; set parameters through the layer, which keeps every controller in step.</summary>
        public AnimatorControllerPlayable Playable { get; internal set; }
        /// <summary>0..1 over everything below it (the default controller is always 1).</summary>
        public float Weight { get; internal set; }
        /// <summary>Where <see cref="Weight"/> is heading: 1 while playing, 0 while stopping.</summary>
        public float Target { get; internal set; }
        public bool IsStopping => Target <= 0f;

        internal LayerController(RuntimeAnimatorController controller, float weight)
        {
            Controller = controller;
            Weight = weight;
            Target = weight;
        }
    }

    /// <summary>
    /// The runner's bottom layer: the default controller with override controllers stacked over it (an item's locomotion
    /// set, say), newest on top. Weights move only in <see cref="Advance"/>, from the runner's graph update, so previews
    /// replay them exactly (no timers). Playing an override fades it in over the others, which go once it covers them;
    /// stopping fades every override out from its current weight. Parameters and controller layer weights set here reach
    /// every controller that has them, and a controller joining later starts with the last values set.
    /// </summary>
    public class ControllerLayer
    {
        private readonly PlayableGraph _graph;
        private readonly AnimationLayerMixerPlayable _mixer;
        private readonly LayerController _default;
        private readonly List<LayerController> _overrides = new();
        private readonly List<UniTaskCompletionSource> _pendingCompletions = new();
        private readonly CancellationTokenRegistration _ownerRegistration;

        private readonly Dictionary<int, float> _floats = new();
        private readonly Dictionary<int, int> _integers = new();
        private readonly Dictionary<int, bool> _bools = new();
        private readonly Dictionary<int, float> _layerWeights = new();

        /// <summary>The layer's output, for the runner's top mixer.</summary>
        public Playable Output => _mixer;
        public AnimatorControllerPlayable DefaultPlayable => _default.Playable;
        /// <summary>The override controllers, oldest (lowest) first.</summary>
        public IReadOnlyList<LayerController> Overrides => _overrides;

        public ControllerLayer(PlayableGraph graph, RuntimeAnimatorController defaultController, CancellationToken ownerToken)
        {
            _graph = graph;
            _mixer = AnimationLayerMixerPlayable.Create(graph, 1);
            _default = new LayerController(defaultController, 1f);
            Connect(_default);
            Repack();

            // The owner going away ends every awaited fade (nothing may touch the graph by then).
            if (ownerToken.CanBeCanceled)
                _ownerRegistration = ownerToken.Register(Abandon);
        }

        public void Destroy()
        {
            _ownerRegistration.Dispose();
            Abandon();
        }

        #region Overrides
        /// <summary>Fades <paramref name="controller"/> in over everything playing; completes once it is at full weight (or gone).</summary>
        public UniTask Play(RuntimeAnimatorController controller, float blendDuration)
        {
            if (!controller) return UniTask.CompletedTask;

            var added = new LayerController(controller, 0f) { Settled = new UniTaskCompletionSource() };
            Connect(added);
            _overrides.Add(added);
            Fade(added, 1f, blendDuration);
            Repack();

            var completion = added.Settled.Task;
            Resolve();
            FlushCompletions();
            return completion;
        }

        /// <summary>Puts <paramref name="controller"/> at full weight at once, replacing every override; null only removes them.</summary>
        public void Set(RuntimeAnimatorController controller)
        {
            RemoveAll();
            if (controller)
            {
                var added = new LayerController(controller, 1f);
                Connect(added);
                _overrides.Add(added);
            }
            Repack();
            FlushCompletions();
        }

        /// <summary>Fades every override out from its current weight; completes once they are all gone.</summary>
        public UniTask Stop(float blendDuration)
        {
            if (_overrides.Count == 0) return UniTask.CompletedTask;

            var completions = new List<UniTask>(_overrides.Count);
            foreach (var entry in _overrides)
            {
                // A fade-in still awaited now ends in removal: its awaiter resumes then.
                entry.Settled ??= new UniTaskCompletionSource();
                completions.Add(entry.Settled.Task);
                Fade(entry, 0f, blendDuration);
            }

            Resolve();
            FlushCompletions();
            return UniTask.WhenAll(completions);
        }

        /// <summary>Removes every override at once.</summary>
        public void ForceStop()
        {
            if (_overrides.Count == 0) return;
            RemoveAll();
            Repack();
            FlushCompletions();
        }

        /// <summary>
        /// Moves the override weights on by <paramref name="deltaTime"/> (right before the runner evaluates the graph).
        /// Awaiters of the fades it ends resume at <see cref="FlushCompletions"/>, after evaluating.
        /// </summary>
        public void Advance(float deltaTime)
        {
            if (_overrides.Count == 0) return;
            foreach (var entry in _overrides)
                entry.Weight = Mathf.MoveTowards(entry.Weight, entry.Target, entry.Rate * deltaTime);
            Resolve();
        }

        /// <summary>
        /// Back to the start for previews: fades jump to their ends, every controller restarts in its default state with
        /// default parameters (the values set so far are forgotten).
        /// </summary>
        public void Restart()
        {
            foreach (var entry in _overrides) entry.Weight = entry.Target;
            Resolve();

            _floats.Clear();
            _integers.Clear();
            _bools.Clear();
            _layerWeights.Clear();

            DisconnectAll();
            Recreate(_default);
            foreach (var entry in _overrides) Recreate(entry);
            Repack();
            FlushCompletions();
        }

        private void Recreate(LayerController entry)
        {
            _graph.DestroyPlayable(entry.Playable);
            Connect(entry);
        }

        private static void Fade(LayerController entry, float target, float duration)
        {
            entry.Target = target;
            if (duration > 0f) entry.Rate = 1f / duration;
            else entry.Weight = target;
        }

        // Settles fades that arrived, drops what faded out or lies under a full-weight override, writes the weights.
        private void Resolve()
        {
            int covering = -1;
            for (int i = _overrides.Count - 1; i >= 0; i--)
            {
                if (_overrides[i].Weight < 1f) continue;
                covering = i;
                break;
            }

            bool removed = false;
            for (int i = _overrides.Count - 1; i >= 0; i--)
            {
                var entry = _overrides[i];
                if (i < covering || (entry.IsStopping && entry.Weight <= 0f))
                {
                    _overrides.RemoveAt(i);
                    Remove(entry);
                    removed = true;
                }
                else if (entry.Weight == entry.Target)
                {
                    QueueSettled(entry);
                }
            }

            if (removed) Repack();
            else ApplyWeights();
        }

        private void RemoveAll()
        {
            foreach (var entry in _overrides) Remove(entry);
            _overrides.Clear();
        }

        private void Remove(LayerController entry)
        {
            QueueSettled(entry);
            DisconnectAll();
            _graph.DestroyPlayable(entry.Playable);
        }

        private void QueueSettled(LayerController entry)
        {
            if (entry.Settled == null) return;
            _pendingCompletions.Add(entry.Settled);
            entry.Settled = null;
        }

        /// <summary>
        /// Resumes the awaiters of every fade that ended. Continuations may play, stop or destroy the runner — nothing may
        /// touch the graph after this in the same call.
        /// </summary>
        internal void FlushCompletions()
        {
            if (_pendingCompletions.Count == 0) return;
            var batch = _pendingCompletions.ToArray();
            _pendingCompletions.Clear();
            foreach (var completion in batch) completion.TrySetResult();
        }

        // Ends every awaited fade without touching the graph (the owner is gone).
        private void Abandon()
        {
            foreach (var entry in _overrides) QueueSettled(entry);
            _overrides.Clear();
            FlushCompletions();
        }
        #endregion

        #region Mixer
        // A new playable for the entry, with the parameters set so far; connected by the next Repack.
        private void Connect(LayerController entry)
        {
            entry.Playable = AnimatorControllerPlayable.Create(_graph, entry.Controller);
            entry.Parameters.Clear();
            for (int i = 0; i < entry.Playable.GetParameterCount(); i++)
                entry.Parameters.Add(entry.Playable.GetParameter(i).nameHash);

            foreach (var (hash, value) in _floats) TrySetFloat(entry, hash, value);
            foreach (var (hash, value) in _integers) TrySetInteger(entry, hash, value);
            foreach (var (hash, value) in _bools) TrySetBool(entry, hash, value);
            foreach (var (layer, weight) in _layerWeights) TrySetLayerWeight(entry, layer, weight);
        }

        private void DisconnectAll()
        {
            for (int i = 0; i < _mixer.GetInputCount(); i++)
            {
                if (_mixer.GetInput(i).IsValid()) _mixer.DisconnectInput(i);
            }
        }

        // Default on input 0, overrides above it in order, no gaps.
        private void Repack()
        {
            DisconnectAll();
            _mixer.SetInputCount(1 + _overrides.Count);
            _mixer.ConnectInput(0, _default.Playable, 0, 1f);
            for (int i = 0; i < _overrides.Count; i++)
                _mixer.ConnectInput(i + 1, _overrides[i].Playable, 0, _overrides[i].Weight);
        }

        private void ApplyWeights()
        {
            for (int i = 0; i < _overrides.Count; i++)
                _mixer.SetInputWeight(i + 1, _overrides[i].Weight);
        }
        #endregion

        #region Parameters
        public void SetFloat(int nameHash, float value)
        {
            _floats[nameHash] = value;
            TrySetFloat(_default, nameHash, value);
            foreach (var entry in _overrides) TrySetFloat(entry, nameHash, value);
        }

        public void SetInteger(int nameHash, int value)
        {
            _integers[nameHash] = value;
            TrySetInteger(_default, nameHash, value);
            foreach (var entry in _overrides) TrySetInteger(entry, nameHash, value);
        }

        public void SetBool(int nameHash, bool value)
        {
            _bools[nameHash] = value;
            TrySetBool(_default, nameHash, value);
            foreach (var entry in _overrides) TrySetBool(entry, nameHash, value);
        }

        /// <summary>The weight of a layer inside the controllers (not of a controller in this layer).</summary>
        public void SetLayerWeight(int layerIndex, float weight)
        {
            _layerWeights[layerIndex] = weight;
            TrySetLayerWeight(_default, layerIndex, weight);
            foreach (var entry in _overrides) TrySetLayerWeight(entry, layerIndex, weight);
        }

        private static void TrySetFloat(LayerController entry, int hash, float value)
        {
            if (entry.Parameters.Contains(hash)) entry.Playable.SetFloat(hash, value);
        }

        private static void TrySetInteger(LayerController entry, int hash, int value)
        {
            if (entry.Parameters.Contains(hash)) entry.Playable.SetInteger(hash, value);
        }

        private static void TrySetBool(LayerController entry, int hash, bool value)
        {
            if (entry.Parameters.Contains(hash)) entry.Playable.SetBool(hash, value);
        }

        private static void TrySetLayerWeight(LayerController entry, int layerIndex, float weight)
        {
            if (layerIndex < entry.Playable.GetLayerCount()) entry.Playable.SetLayerWeight(layerIndex, weight);
        }
        #endregion
    }
}
