using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// The layer-mixer surface shared by <see cref="WeightedLayerMixer"/> (humanoids, weighted masks) and
    /// <see cref="UnityLayerMixer"/> (any rig, Unity's binary masks), so code that drives layers doesn't care which one
    /// it got — see <see cref="LayerMixer.Create"/>. Layer 0 is the base. The graph owns the playables; dispose the mixer
    /// after the graph.
    /// </summary>
    public interface ILayerMixer : IDisposable
    {
        /// <summary>The playable to connect onwards (an output, another mixer).</summary>
        Playable Playable { get; }
        int LayerCount { get; }

        void ConnectInput(int layer, Playable source, int sourceOutputPort = 0, float weight = 1f);
        void DisconnectInput(int layer);
        /// <summary>The layer's source, or <see cref="UnityEngine.Playables.Playable.Null"/>.</summary>
        Playable GetInput(int layer);

        float GetInputWeight(int layer);
        void SetInputWeight(int layer, float weight);

        bool IsLayerAdditive(int layer);
        void SetLayerAdditive(int layer, bool additive);

        /// <summary>Null = the whole body.</summary>
        void SetLayerMask(int layer, WeightedAvatarMask mask);
        /// <summary>Null = the whole body.</summary>
        void SetLayerMaskFromAvatarMask(int layer, AvatarMask mask, bool includeTransforms = false);

        /// <summary>Re-applies masks edited since they were set. Cheap; call once per frame or evaluation.</summary>
        bool SyncMasks();
    }

    public static class LayerMixer
    {
        /// <summary>A <see cref="WeightedLayerMixer"/> for a humanoid Animator, else a <see cref="UnityLayerMixer"/>.</summary>
        public static ILayerMixer Create(PlayableGraph graph, Animator animator, int layerCount)
            => animator && animator.isHuman
                ? WeightedLayerMixer.Create(graph, animator, layerCount)
                : new UnityLayerMixer(graph, layerCount);
    }
}
