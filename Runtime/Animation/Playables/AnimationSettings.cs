using Hobbitowo.WeightedMasks;
using UnityEngine;
using UnityEngine.Serialization;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>What a wrapper's voice does at the end of its run.</summary>
    public enum AnimationEnd
    {
        /// <summary>Keeps its last moment until replaced or stopped (sequence parts, death poses).</summary>
        Hold = 0,
        /// <summary>A one-shot: fades out by its blend curve and goes.</summary>
        BlendOut = 1,
    }

    /// <summary>How a wrapper plays on its layer: speed, end, and blending (additive, mask).</summary>
    [System.Serializable]
    public class AnimationSettings
    {
        [SerializeField, Range(0.01f, 5f), FormerlySerializedAs("<Speed>k__BackingField")]
        private float speed = 1f;

        [SerializeField, Tooltip("Blend Out: a one-shot that fades out by its blend curve and goes. Hold: keeps its last moment until replaced or stopped.")]
        [FormerlySerializedAs("<BlendOutOnFinished>k__BackingField")]
        private AnimationEnd end = AnimationEnd.BlendOut;

        [SerializeField, Tooltip("Added on top of the layers below instead of replacing them.")]
        [FormerlySerializedAs("<IsAdditive>k__BackingField")]
        private bool additive;

        [SerializeField, Tooltip("None: the runner's default mask.")]
        [FormerlySerializedAs("<AvatarMask>k__BackingField")]
        private AvatarMask avatarMask;

        [SerializeField, Tooltip("Weighted mask (humanoids): wins over Avatar Mask when set. On a generic rig it is reduced to on/off.")]
        [FormerlySerializedAs("<WeightedMask>k__BackingField")]
        private WeightedAvatarMask weightedMask;

        public float Speed => speed;
        public AnimationEnd End => end;
        /// <summary>Ends by blending out (<see cref="AnimationEnd.BlendOut"/>) rather than holding.</summary>
        public bool IsOneShot => end == AnimationEnd.BlendOut;
        public bool IsAdditive => additive;
        public AvatarMask AvatarMask => avatarMask;
        public WeightedAvatarMask WeightedMask => weightedMask;
    }
}
