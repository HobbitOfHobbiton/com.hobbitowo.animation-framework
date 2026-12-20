using Hobbitowo.Animation.Curves;
using Hobbitowo.Animation.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.Animation.Tests
{
    public class LoopingCurveTests
    {
        [TestCase(0f, 0f)]
        [TestCase(0.25f, 0.25f)]
        [TestCase(1f, 1f)]
        [TestCase(1.25f, 0.25f)]
        [TestCase(2f, 1f)]
        [TestCase(-0.25f, 0.75f)]
        [TestCase(-1f, 0f)]
        public void WrapPhase_EndsACycleOnItsLastKey(float cycles, float expected) =>
            Assert.AreEqual(expected, LoopingCurve.WrapPhase(cycles), 1e-6f);

        // Wrappers and profiles are saved under these names: renaming a field resets them silently.
        private static Curve3D FromJson(AnimationCurve shape)
        {
            string curve = JsonUtility.ToJson(new Shape { _curve = shape }).TrimStart('{').TrimEnd('}');
            string axis = "{\"_enabled\":true,\"_phaseOffset\":0.25,\"_curveMultiplier\":-10,\"_cycleMultiplier\":2," + curve + "}}";
            return JsonUtility.FromJson<Curve3D>(
                "{\"_xCurve\":" + axis + ",\"_yCurve\":" + axis.Replace("true", "false") + "}");
        }

        [System.Serializable]
        private class Shape
        {
            public AnimationCurve _curve;
        }

        [Test]
        public void SavedSettings_ScaleShiftAndRepeatEachAxis()
        {
            var curve = FromJson(AnimationCurve.Linear(0f, 0f, 1f, 1f));
            Assert.AreEqual(-2.5f, curve.Evaluate(0f).x, 1e-4f, "starts a quarter in, scaled by -10");
            Assert.AreEqual(-4.5f, curve.Evaluate(0.1f).x, 1e-4f, "two cycles over 0..1");
            Assert.AreEqual(-0.5f, curve.Evaluate(0.4f).x, 1e-4f, "into the second cycle");
            Assert.AreEqual(0f, curve.Evaluate(0.1f).y, "switched off");
            Assert.AreEqual(0f, curve.Evaluate(0.1f).z, "no curve drawn");
        }

        [Test]
        public void InspectorPreview_EndsWhereTheCurveEnds()
        {
            var samples = LoopingCurvePreview.Sample(AnimationCurve.Linear(0f, 0f, 1f, 1f), true, 0f, 3f, 1f);
            Assert.AreEqual(3f, samples[^1], 1e-4f);
        }
    }
}
