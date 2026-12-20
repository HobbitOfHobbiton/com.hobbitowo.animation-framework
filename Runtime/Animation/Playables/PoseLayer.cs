using Hobbitowo.WeightedMasks;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// The runner's pose layer: one wrapper's clip held under the voices as a standing pose (an item's idle grip), until
    /// replaced or released. Its slot stays connected to the top mixer while empty — it then carries no pose, so both layer
    /// mixers skip it. The sequencer sets the layer's mask and additive flag from the wrapper.
    /// </summary>
    internal sealed class PoseLayer
    {
        /// <summary>Top-mixer layer it sits on (right above the controllers).</summary>
        public const int Layer = 1;

        private readonly PlayableGraph _graph;
        private readonly AnimationMixerPlayable _slot;
        private AnimationClipPlayable _clip;

        /// <summary>The wrapper whose pose is held; null when empty.</summary>
        public AnimationWrapper Wrapper { get; private set; }

        public PoseLayer(ILayerMixer mixer)
        {
            _graph = mixer.Playable.GetGraph();
            _slot = AnimationMixerPlayable.Create(_graph, 1);
            mixer.ConnectInput(Layer, _slot, 0, 1f);
        }

        /// <summary>Holds <paramref name="wrapper"/>'s clip instead of whatever was held; false (and empty) when it has no clip.</summary>
        public bool Hold(AnimationWrapper wrapper)
        {
            Release();
            if (!wrapper.HasClip) return false;
            _clip = AnimationClipPlayable.Create(_graph, wrapper.Clip);
            _clip.SetSpeed(wrapper.Settings.Speed);
            _slot.ConnectInput(0, _clip, 0, 1f);
            Wrapper = wrapper;
            return true;
        }

        /// <summary>Empties the layer; false when it was empty already.</summary>
        public bool Release()
        {
            if (!_clip.IsValid()) return false;
            _slot.DisconnectInput(0);
            _graph.DestroyPlayable(_clip);
            Wrapper = null;
            return true;
        }

        /// <summary>The held clip back to its start (previews replaying a timeline).</summary>
        public void Rewind()
        {
            if (_clip.IsValid()) _clip.SetTime(0);
        }
    }
}
