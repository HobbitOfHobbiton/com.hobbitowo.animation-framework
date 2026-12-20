using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks
{
    /// <summary>
    /// The two-layer case of <see cref="WeightedLayerMixer"/>: input 0 = base, input 1 = an overlay through a
    /// <see cref="WeightedAvatarMask"/>. Dispose it after the graph is destroyed.
    /// </summary>
    public sealed class HumanoidMaskMixer : IDisposable
    {
        public const int BaseInput = 0;
        public const int OverlayInput = 1;

        public WeightedLayerMixer Mixer { get; }
        public AnimationScriptPlayable Playable => Mixer.Playable;
        public WeightedAvatarMask Mask => Mixer.GetLayerMask(OverlayInput);
        public IReadOnlyList<string> BoundPaths => Mixer.BoundPaths;

        /// <summary>Fades the whole overlay.</summary>
        public float OverlayWeight
        {
            get => Mixer.GetInputWeight(OverlayInput);
            set => Mixer.SetInputWeight(OverlayInput, value);
        }

        public bool OverlayAdditive
        {
            get => Mixer.IsLayerAdditive(OverlayInput);
            set => Mixer.SetLayerAdditive(OverlayInput, value);
        }

        public static HumanoidMaskMixer Create(PlayableGraph graph, Animator animator, WeightedAvatarMask mask = null)
            => new(WeightedLayerMixer.Create(graph, animator, 2), mask);

        private HumanoidMaskMixer(WeightedLayerMixer mixer, WeightedAvatarMask mask)
        {
            Mixer = mixer;
            Mixer.SetLayerMask(OverlayInput, mask);
        }

        /// <summary>Connects both inputs; the base gets weight 1, the overlay <paramref name="overlayWeight"/>.</summary>
        public void ConnectInputs(Playable basePose, Playable overlay, float overlayWeight = 1f)
        {
            Mixer.ConnectInput(BaseInput, basePose, 0, 1f);
            Mixer.ConnectInput(OverlayInput, overlay, 0, overlayWeight);
        }

        /// <summary>Null = the overlay covers the whole body.</summary>
        public void SetMask(WeightedAvatarMask mask) => Mixer.SetLayerMask(OverlayInput, mask);

        /// <summary>Re-applies the mask if it was edited since; cheap, call it every frame while tuning.</summary>
        public bool SyncMask() => Mixer.SyncMasks();

        public void Dispose() => Mixer.Dispose();
    }
}
