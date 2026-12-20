using Hobbitowo.Animation.Springs;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.Animation.Tests
{
    public class SpringTests
    {
        [TestCase(0.2f, TestName = "Step_MatchesTheSpringEquation_UnderDamped")]
        [TestCase(1f, TestName = "Step_MatchesTheSpringEquation_CriticallyDamped")]
        [TestCase(2f, TestName = "Step_MatchesTheSpringEquation_OverDamped")]
        public void Step_MatchesTheSpringEquation(float damping)
        {
            const float frequency = 15f, target = 2f;
            var spring = new FloatSpring(frequency, damping);

            // x'' = -f^2 (x - target) - 2 d f x', integrated in tiny steps
            double position = 0, velocity = 0;
            const double step = 1e-6;
            for (int i = 0; i < 100_000; i++)
            {
                velocity += step * (-frequency * frequency * (position - target) - 2 * damping * frequency * velocity);
                position += step * velocity;
            }

            Assert.AreEqual(position, spring.Step(target, 0.1f), 1e-3);
            Assert.AreEqual(velocity, spring.Velocity, 1e-2);
        }

        [Test]
        public void Step_EndsInTheSamePlace_WhateverTheFrameRate()
        {
            var slow = new FloatSpring(20f, 0.3f);
            var fast = new FloatSpring(20f, 0.3f);
            slow.Step(1f, 0.2f);
            for (int i = 0; i < 20; i++) fast.Step(1f, 0.01f);
            Assert.AreEqual(slow.Value, fast.Value, 1e-4f);
        }

        [Test]
        public void Settle_LeavesNoMotion()
        {
            var spring = new Vector3Spring();
            spring.Step(Vector3.one * 5f, 0.05f);
            var rest = new Vector3(1f, -2f, 3f);
            spring.Settle(rest);
            Assert.AreEqual(rest, spring.Value);
            Assert.Less(Vector3.Distance(rest, spring.Step(rest, 0.1f)), 1e-5f);
        }

        // Prefabs and scene overrides are tuned under these names: renaming a field resets them to the defaults silently.
        [Test]
        public void SavedTuning_KeepsItsNames()
        {
            var scaled = JsonUtility.FromJson<ScaledVector3Spring>(
                "{\"multiplier\":{\"x\":2,\"y\":-1,\"z\":0.5},\"xSpring\":{\"frequency\":0},\"ySpring\":{\"frequency\":20,\"damping\":0.3}}");
            Assert.AreEqual(new Vector3(2f, -1f, 0.5f), scaled.Settle(Vector3.one));
            scaled.Settle(Vector3.zero);

            var expected = new FloatSpring(20f, 0.3f).Step(-1f, 0.05f);
            var value = scaled.Step(Vector3.one, 0.05f);
            Assert.AreEqual(0f, value.x, "frequency 0 never moves");
            Assert.AreEqual(expected, value.y, 1e-6f);

            var plain = JsonUtility.FromJson<Vector3Spring>("{\"y\":{\"frequency\":20,\"damping\":0.3}}");
            Assert.AreEqual(-expected, plain.Step(Vector3.one, 0.05f).y, 1e-6f);
        }
    }
}
