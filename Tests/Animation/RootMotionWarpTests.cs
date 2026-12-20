using Hobbitowo.Animation.RootMotion;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.Animation.Tests
{
    /// <summary><see cref="RootMotionWarp"/>: clip motion kept, the difference to the target blended in over the window.</summary>
    public sealed class RootMotionWarpTests
    {
        private const float Dt = 1f / 60f;

        /// <summary>Runs a 1 s clip that moves <paramref name="clipSpeed"/> m/s along the warp's forward; returns the last position.</summary>
        private static Vector3 Run(RootMotionWarp warp, Vector3 clipVelocity, Quaternion facing, float until,
            System.Action<float, Vector3> each = null)
        {
            var position = Vector3.zero;
            var rotation = Quaternion.identity;
            for (var i = 0; i < 1000 && warp.Active && warp.NormalizedTime < until; i++)
            {
                warp.Step(Dt, facing * clipVelocity * Dt, rotation, out position, out rotation);
                each?.Invoke(warp.NormalizedTime, position);
            }
            return position;
        }

        [Test]
        public void WithoutClip_EndsOnTheTarget()
        {
            var warp = new RootMotionWarp();
            var target = new Vector3(3f, 1f, 4f);
            warp.Begin(Vector3.zero, target, Quaternion.identity, new RootMotionWarpSpan(1f, Vector3.zero, 0f, 1f, 1f, useClip: false));

            var end = Run(warp, Vector3.zero, Quaternion.identity, 2f);

            Assert.That(Vector3.Distance(end, target), Is.LessThan(1e-3f));
            Assert.IsFalse(warp.Active);
        }

        [Test]
        public void ClipThatLandsOnTheTarget_IsLeftAlone()
        {
            var warp = new RootMotionWarp();
            warp.Begin(Vector3.zero, new Vector3(0f, 0f, 5f), Quaternion.identity, new RootMotionWarpSpan(1f, new Vector3(0f, 0f, 5f), 0.1f, 0.6f, 1f));

            Run(warp, new Vector3(0f, 0f, 5f), Quaternion.identity, 2f, (t, position) =>
                Assert.That(position.z, Is.EqualTo(5f * Mathf.Min(t, 1f)).Within(0.02f), $"at {t:0.00}"));
        }

        [Test]
        public void ShortTarget_IsReachedByTheWindowsEnd_AndTheClipPlaysOnAfter()
        {
            var warp = new RootMotionWarp();
            var facing = Quaternion.Euler(0f, 90f, 0f); // along +X
            // Clip goes 5 m by End (1.0); target 3 m: by the window's end (0.6) the root must be where the clip's
            // remaining 2 m will carry it to 3 m.
            warp.Begin(Vector3.zero, new Vector3(3f, 0f, 0f), facing, new RootMotionWarpSpan(1f, new Vector3(0f, 0f, 5f), 0.1f, 0.6f, 1f));

            var atWindowEnd = Run(warp, new Vector3(0f, 0f, 5f), facing, 0.6f);
            Assert.That(atWindowEnd.x, Is.EqualTo(3f - 5f * (1f - warp.NormalizedTime)).Within(0.05f));

            var end = Run(warp, new Vector3(0f, 0f, 5f), facing, 2f);
            Assert.That(Vector3.Distance(end, new Vector3(3f, 0f, 0f)), Is.LessThan(0.02f));
        }

        [Test]
        public void TurnsToFacing_BeforeTheWindow()
        {
            var warp = new RootMotionWarp();
            var facing = Quaternion.Euler(0f, 90f, 0f);
            warp.Begin(Vector3.zero, Vector3.zero, facing, new RootMotionWarpSpan(1f, Vector3.zero, 0.25f, 0.5f, 1f, useClip: false));

            var rotation = Quaternion.identity;
            while (warp.NormalizedTime < 0.26f) warp.Step(Dt, Vector3.zero, rotation, out _, out rotation);

            Assert.That(Quaternion.Angle(rotation, facing), Is.LessThan(0.5f));
        }

        /// <summary>
        /// A 1 s clip that turns 90° right while walking 1 m/s along its own forward, fed as an animator would: the
        /// frame's motion in the body's current frame, plus the frame's turn.
        /// </summary>
        private static Vector3 RunTurning(RootMotionWarp warp, out Quaternion rotation)
        {
            var position = Vector3.zero;
            rotation = Quaternion.identity;
            var turn = Quaternion.Euler(0f, 90f * Dt, 0f);
            for (var i = 0; i < 1000 && warp.Active; i++)
                warp.Step(Dt, rotation * Vector3.forward * Dt, turn, rotation, out position, out rotation);
            return position;
        }

        // A quarter circle at 1 m/s in 1 s: radius 2/π, ending (r, 0, r) from the start.
        private static readonly Vector3 QuarterCircle = new Vector3(1f, 0f, 1f) * (2f / Mathf.PI);

        [Test]
        public void FollowClipTurn_TurnsWithTheClip_AndLandsWhereTheClipDoes()
        {
            var warp = new RootMotionWarp();
            warp.Begin(Vector3.zero, QuarterCircle, Quaternion.identity,
                new RootMotionWarpSpan(1f, QuarterCircle, 0.1f, 0.6f, 1f, followClipTurn: true));

            var end = RunTurning(warp, out var rotation);

            Assert.That(Quaternion.Angle(rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(1f));
            Assert.That(Vector3.Distance(end, QuarterCircle), Is.LessThan(0.03f));
        }

        [Test]
        public void FollowClipTurn_StillWarpsOntoTheTarget()
        {
            var warp = new RootMotionWarp();
            var target = QuarterCircle + new Vector3(0.5f, 0f, -0.3f);
            warp.Begin(Vector3.zero, target, Quaternion.identity,
                new RootMotionWarpSpan(1f, QuarterCircle, 0.1f, 0.6f, 1f, followClipTurn: true));

            var end = RunTurning(warp, out _);

            Assert.That(Vector3.Distance(end, target), Is.LessThan(0.03f));
        }

        [Test]
        public void WithoutFollowClipTurn_HoldsTheFacing()
        {
            var warp = new RootMotionWarp();
            warp.Begin(Vector3.zero, Vector3.zero, Quaternion.identity, new RootMotionWarpSpan(1f, Vector3.zero, 0.1f, 0.6f, 1f));

            RunTurning(warp, out var rotation);

            Assert.That(warp.ClipYaw, Is.EqualTo(0f));
            Assert.That(Quaternion.Angle(rotation, Quaternion.identity), Is.LessThan(0.5f));
        }

        [Test]
        public void Arc_LiftsMostMidWindow_AndLandsLevel()
        {
            var warp = new RootMotionWarp();
            warp.Begin(Vector3.zero, new Vector3(0f, 0f, 4f), Quaternion.identity, new RootMotionWarpSpan(1f, Vector3.zero, 0f, 1f, 1f, arc: 1.5f, useClip: false));

            var highest = 0f;
            var end = Run(warp, Vector3.zero, Quaternion.identity, 2f, (_, position) => highest = Mathf.Max(highest, position.y));

            Assert.That(highest, Is.EqualTo(1.5f).Within(0.05f));
            Assert.That(end.y, Is.EqualTo(0f).Within(1e-3f));
        }
    }
}
