using UnityEngine;

namespace Hobbitowo.Animation.RootMotion
{
    /// <summary>How a <see cref="RootMotionWarp"/> runs: the clip's motion and timing, in normalized clip time.</summary>
    public readonly struct RootMotionWarpSpan
    {
        public RootMotionWarpSpan(float length, Vector3 clipMotion, float warpStart, float warpEnd, float end,
            float arc = 0f, bool useClip = true, bool followClipTurn = false)
        {
            Length = Mathf.Max(length, 1e-3f);
            ClipMotion = clipMotion;
            WarpStart = Mathf.Min(warpStart, warpEnd);
            WarpEnd = Mathf.Max(warpStart, warpEnd);
            End = Mathf.Clamp(end, 0.01f, 1f);
            Arc = arc;
            UseClip = useClip;
            FollowClipTurn = followClipTurn;
        }

        /// <summary>Clip length, seconds.</summary>
        public float Length { get; }
        /// <summary>The clip's root motion from its start to <see cref="End"/>, in its own frame (<see cref="RootMotionClip.Displacement"/>).</summary>
        public Vector3 ClipMotion { get; }
        public float WarpStart { get; }
        public float WarpEnd { get; }
        /// <summary>Where the warp ends (control goes back), normalized.</summary>
        public float End { get; }
        /// <summary>Peak height of the sine lift over the warp window, metres.</summary>
        public float Arc { get; }
        /// <summary>Apply the animator's root motion; off = a timed move with no clip.</summary>
        public bool UseClip { get; }
        /// <summary>
        /// Turn the body with the clip's root rotation (its yaw added to <see cref="RootMotionWarp.Facing"/>) instead of
        /// holding the facing — for clips that turn as they move, like a side swipe. Needs <see cref="UseClip"/>.
        /// </summary>
        public bool FollowClipTurn { get; }
    }
}
