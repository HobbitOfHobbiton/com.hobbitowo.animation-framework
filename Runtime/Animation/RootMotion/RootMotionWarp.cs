using UnityEngine;

namespace Hobbitowo.Animation.RootMotion
{
    /// <summary>
    /// Motion warping: plays a clip's root motion while steering it to end on a target point. Every
    /// <see cref="Step"/> applies the frame's root motion in the warp's frame (<see cref="Facing"/>), then a share of
    /// what is still missing — (target − position) − (clip motion still to come) — growing along a smoothstep over the
    /// warp window, so the clip's own motion plays and the correction lands it on the target by the window's end. A sine
    /// arc over the window can lift the body (over an obstacle). Rotation turns to <see cref="Heading"/> before the window:
    /// the facing, plus the clip's own yaw so far when the span follows the clip's turn. The animator gives each frame's
    /// motion in the body's frame as it was that frame, so the clip's progress is read back in that frame less the clip's own
    /// turn so far: while the body still turns toward the facing, motion along its old forward isn't taken for sideways
    /// progress, and a turning clip's motion lands in the frame its displacement was measured in.
    /// Without clip motion (<see cref="RootMotionWarpSpan.UseClip"/> off) it is a timed smoothstep move.
    /// Plain class: one per character, reused for every warp.
    /// </summary>
    public sealed class RootMotionWarp
    {
        // Below it a frame's root motion is mostly the other clips': counting it up by 1/weight would amplify their noise.
        private const float MinClipWeight = 0.05f;

        private RootMotionWarpSpan _span;
        private Vector3 _target, _base, _clipDone;
        private Quaternion _facing;
        private float _elapsed, _clipYaw;

        public bool Active { get; private set; }
        public Vector3 Target => _target;
        /// <summary>The warp's frame: the clip's start forward turned to this.</summary>
        public Quaternion Facing => _facing;
        /// <summary>The clip's yaw so far (degrees, + = right) while it is followed, else 0.</summary>
        public float ClipYaw => _clipYaw;
        /// <summary>Where the body should face now: <see cref="Facing"/> turned by <see cref="ClipYaw"/>.</summary>
        public Quaternion Heading => _facing * Quaternion.Euler(0f, _clipYaw, 0f);
        /// <summary>Clip time / clip length.</summary>
        public float NormalizedTime => _span.Length > 0f ? _elapsed / _span.Length : 1f;
        public RootMotionWarpSpan Span => _span;

        /// <param name="position">Where the character is now.</param>
        /// <param name="target">Where the root should be at the end of the warp window.</param>
        /// <param name="facing">The warp's frame: the clip's forward is turned to this.</param>
        public void Begin(Vector3 position, Vector3 target, Quaternion facing, RootMotionWarpSpan span)
        {
            _span = span;
            _target = target;
            _base = position;
            _facing = facing;
            _clipDone = Vector3.zero;
            _elapsed = 0f;
            _clipYaw = 0f;
            Active = true;
        }

        /// <summary>Moves the target (a lunge homing on a moving victim). Keep the change small once the window has started.</summary>
        public void Retarget(Vector3 target) => _target = target;

        public void Stop() => Active = false;

        /// <summary>
        /// Advances by <paramref name="deltaTime"/> with this frame's root motion. Returns true once <see cref="RootMotionWarpSpan.End"/>
        /// is reached (the warp stops being <see cref="Active"/>).
        /// </summary>
        public bool Step(float deltaTime, Vector3 rootDelta, Quaternion currentRotation, out Vector3 position, out Quaternion rotation) =>
            Step(deltaTime, rootDelta, Quaternion.identity, currentRotation, out position, out rotation);

        /// <inheritdoc cref="Step(float, Vector3, Quaternion, out Vector3, out Quaternion)"/>
        /// <param name="rootRotation">This frame's root rotation (the animator's delta rotation); only its yaw is used,
        /// and only when the span follows the clip's turn.</param>
        public bool Step(float deltaTime, Vector3 rootDelta, Quaternion rootRotation, Quaternion currentRotation,
            out Vector3 position, out Quaternion rotation) =>
            Step(deltaTime, rootDelta, rootRotation, 1f, currentRotation, out position, out rotation);

        /// <inheritdoc cref="Step(float, Vector3, Quaternion, Quaternion, out Vector3, out Quaternion)"/>
        /// <param name="clipWeight">The warped clip's share of this frame's root motion while it crossfades in (or out), 0..1.
        /// The body still moves by <paramref name="rootDelta"/>, but the clip's progress counts it as delta / weight: the
        /// motion the fade held back never comes later, so the correction makes it up within the window. Only when what it
        /// fades from barely moves (an idle): a run's motion would be counted as the clip's. 1 = take the delta as it is.</param>
        public bool Step(float deltaTime, Vector3 rootDelta, Quaternion rootRotation, float clipWeight, Quaternion currentRotation,
            out Vector3 position, out Quaternion rotation)
        {
            var progressScale = 1f / Mathf.Clamp(clipWeight, MinClipWeight, 1f);
            // The clip's start frame as this frame's motion was made in: the body's yaw less the clip's own turn so far.
            var clipFrame = Quaternion.Euler(0f, Yaw(currentRotation) - _clipYaw, 0f);
            var t0 = NormalizedTime;
            _elapsed += deltaTime;
            var rawT1 = NormalizedTime;
            var t1 = Mathf.Min(rawT1, _span.End);
            // The frame that crosses End only moves by the part of it before End: the clip's motion ends there.
            var crossing = rawT1 > _span.End && rawT1 > t0 ? Mathf.Clamp01((_span.End - t0) / (rawT1 - t0)) : 1f;
            rootDelta *= crossing;
            if (_span.UseClip && _span.FollowClipTurn) _clipYaw += Yaw(rootRotation) * crossing * progressScale;

            var clipRemaining = Vector3.zero;
            if (_span.UseClip)
            {
                _clipDone += Quaternion.Inverse(clipFrame) * rootDelta * progressScale;
                _base += rootDelta;
                clipRemaining = _span.ClipMotion - _clipDone;
            }

            var missing = Quaternion.Inverse(_facing) * (_target - _base) - clipRemaining;
            _base += _facing * (missing * Share(t0, t1, _span.WarpStart, _span.WarpEnd));

            var arc = _span.Arc * Mathf.Sin(Mathf.PI * Progress(t1, _span.WarpStart, _span.WarpEnd));
            position = _base + Vector3.up * arc;
            rotation = Quaternion.Slerp(currentRotation, Heading, Share(t0, t1, 0f, Mathf.Max(_span.WarpStart, 0.05f)));

            if (t1 < _span.End) return false;
            Active = false;
            return true;
        }

        /// <summary>A rotation's turn about the vertical, degrees (+ = right).</summary>
        public static float Yaw(Quaternion rotation)
        {
            var forward = rotation * Vector3.forward;
            return forward.x * forward.x + forward.z * forward.z < 1e-8f ? 0f : Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        /// <summary>0..1 through the window, smoothstepped.</summary>
        public static float Progress(float t, float start, float end)
        {
            if (end - start < 1e-4f) return t >= end ? 1f : 0f;
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - start) / (end - start)));
        }

        /// <summary>
        /// The share of a remaining amount to apply from <paramref name="t0"/> to <paramref name="t1"/> so it is all
        /// applied, along the window's smoothstep, by the window's end; everything once past it.
        /// </summary>
        public static float Share(float t0, float t1, float start, float end)
        {
            var w0 = Progress(t0, start, end);
            if (w0 >= 1f - 1e-5f) return 1f;
            return Mathf.Clamp01((Progress(t1, start, end) - w0) / (1f - w0));
        }
    }
}
