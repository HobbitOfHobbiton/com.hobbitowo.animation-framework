using System.Collections.Generic;
using System.Linq;
using Hobbitowo.Animation.Editor;
using Hobbitowo.Animation.Editor.Preview;
using Hobbitowo.Animation.Playables;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Tests
{
    /// <summary>The animation preview's curve panel without its GUI: key edits, finding a wrapper's curves, progress ↔ curve time.</summary>
    public class CurveEditingTests
    {
        private static AnimationCurve Curve(params (float Time, float Value)[] keys)
        {
            var curve = new AnimationCurve();
            foreach (var (time, value) in keys) CurveKeys.Add(curve, time, value);
            return curve;
        }

        private static float[] Times(AnimationCurve curve) => curve.keys.Select(key => key.time).ToArray();

        [Test]
        public void Move_PastANeighbour_KeepsKeysSorted_AndTheSelectionOnTheMovedKey()
        {
            var source = Curve((0f, 0f), (0.25f, 1f), (0.5f, 2f), (1f, 3f));
            var selected = new List<int> { 1 };
            var curve = CurveKeys.Move(source, selected, 0.5f, 10f);

            CollectionAssert.AreEqual(new[] { 0f, 0.5f, 0.75f, 1f }, Times(curve));
            CollectionAssert.AreEqual(new[] { 2 }, selected);
            Assert.AreEqual(11f, curve[2].value, 1e-4f);
            Assert.AreEqual(4, source.length, "the source stays as it was");
            Assert.AreEqual(0.25f, source[1].time);
        }

        [Test]
        public void Move_StaysWithinTheRun_AndReplacesAKeyItLandsOn()
        {
            var source = Curve((0f, 0f), (0.5f, 1f), (1f, 2f));
            var selected = new List<int> { 1 };
            var curve = CurveKeys.Move(source, selected, 3f, 0f);
            CollectionAssert.AreEqual(new[] { 0f, 1f }, Times(curve));
            CollectionAssert.AreEqual(new[] { 1 }, selected);
            Assert.AreEqual(1f, curve[1].value, 1e-4f);

            selected = new List<int> { 0, 1 };
            curve = CurveKeys.Move(source, selected, -0.4f, 0f);
            CollectionAssert.AreEqual(new[] { 0f, 0.5f, 1f }, Times(curve), "a group moves together, so its first key holds it back");
        }

        [Test]
        public void AutomaticTangents_FollowTheirNeighbours()
        {
            var curve = Curve((0f, 0f), (0.5f, 0.5f), (1f, 1f));
            Assert.AreEqual(1f, curve[1].inTangent, 1e-3f);
            curve = CurveKeys.Move(curve, new List<int> { 2 }, 0f, -1f); // the middle key is the peak now
            Assert.AreEqual(0f, curve[1].inTangent, 1e-3f);
            Assert.IsFalse(AnimationUtility.GetKeyBroken(curve, 1), "an edit elsewhere doesn't break a key's tangents apart");
        }

        [Test]
        public void SetSlope_TurnsBothSides_UnlessTheKeyIsBroken()
        {
            var curve = Curve((0f, 0f), (0.5f, 1f), (1f, 0f));
            CurveKeys.SetSlope(curve, 1, left: true, 3f);
            Assert.AreEqual(3f, curve[1].inTangent, 1e-3f);
            Assert.AreEqual(3f, curve[1].outTangent, 1e-3f);

            CurveKeys.SetTangents(curve, new[] { 1 }, KeyTangents.Broken);
            CurveKeys.SetSlope(curve, 1, left: false, -2f);
            Assert.AreEqual(3f, curve[1].inTangent, 1e-3f);
            Assert.AreEqual(-2f, curve[1].outTangent, 1e-3f);

            CurveKeys.SetTangents(curve, new[] { 1 }, KeyTangents.Flat);
            Assert.AreEqual(0f, curve[1].inTangent);
            Assert.AreEqual(0f, curve[1].outTangent);
        }

        [Test]
        public void WrapperCurves_ListsEveryCurveOnce_ByAReadableName_ModulesIncluded()
        {
            var wrapper = ScriptableObject.CreateInstance<AnimationWrapper>();
            try
            {
                wrapper.Modules.Add(new CurveAnimationModule());
                using var serialized = new SerializedObject(wrapper);
                var parts = serialized.FindProperty("<Modules>k__BackingField.Array.data[0]._curveSequences");
                parts.arraySize = 1;
                parts.GetArrayElementAtIndex(0).FindPropertyRelative("_target").intValue = (int)AnimationTarget.Camera;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var entries = new List<WrapperCurves.Entry>();
                WrapperCurves.Collect(serialized, entries);
                var names = entries.Select(entry => entry.Name).ToList();
                CollectionAssert.AllItemsAreUnique(names);
                CollectionAssert.IsSubsetOf(new[] { "Blend", "IK/Left Hand Weight", "Curve Animation/Camera/Rotation/Y" }, names);

                // A part added in the inspector starts zeroed: off until switched on.
                string path = entries.First(entry => entry.Name == "Curve Animation/Camera/Rotation/Y").Path;
                serialized.FindProperty(path.Substring(0, path.LastIndexOf('.')) + "._curveMultiplier").floatValue = 0f;
                Assert.IsTrue(WrapperCurves.IsOff(serialized, path));
                WrapperCurves.TurnOn(serialized, path);
                Assert.IsFalse(WrapperCurves.IsOff(serialized, path));
                Assert.IsTrue(WrapperCurves.IsOff(serialized, entries.First(entry => entry.Name == "IK/Left Hand Weight").Path), "its group is disabled");
            }
            finally
            {
                Object.DestroyImmediate(wrapper);
            }
        }

        [Test]
        public void ModuleRanges_AreCollected_AndModulesNumberedOnlyWhenTheyShareAName()
        {
            var wrapper = ScriptableObject.CreateInstance<AnimationWrapper>();
            try
            {
                wrapper.Modules.Add(new HitWindowsModule());
                wrapper.Modules.Add(new CurveAnimationModule());
                wrapper.Modules.Add(new BlendOutModule());
                wrapper.Modules.Add(new CurveAnimationModule());
                using var serialized = new SerializedObject(wrapper);

                var ranges = new List<WrapperCurves.Range>();
                WrapperCurves.CollectRanges(serialized, ranges);
                CollectionAssert.AreEqual(new[] { ("Hit Windows", 0.2f, 0.5f), ("Blend Out", 0.6f, 1f) },
                    ranges.Select(range => (range.Name, range.Min, range.Max)));

                var modules = serialized.FindProperty("<Modules>k__BackingField");
                Assert.AreEqual("Curve Animation 2", WrapperCurves.ElementName(modules.GetArrayElementAtIndex(3)));
                Assert.IsFalse(WrapperCurves.HoldsCurves(modules.GetArrayElementAtIndex(0)));
                Assert.IsTrue(WrapperCurves.HoldsCurves(serialized.FindProperty("<IKCurves>k__BackingField")));
            }
            finally
            {
                Object.DestroyImmediate(wrapper);
            }
        }

        [Test]
        public void Trigger_KnowsItsWrappersProgress_OnlyWhileItRuns()
        {
            var wrapper = ScriptableObject.CreateInstance<AnimationWrapper>(); // no clip: runs for its Length
            try
            {
                using (var serialized = new SerializedObject(wrapper)) // made in code: gets its Settings on being serialized
                {
                    serialized.FindProperty("<Length>k__BackingField").floatValue = 1.5f;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                float length = wrapper.Duration;
                Assert.Greater(length, 0f);
                var trigger = new AnimationPreviewTrigger { Time = 2f, Wrapper = wrapper, Speed = 2f };
                Assert.IsNull(trigger.ProgressAt(1.9f));
                Assert.AreEqual(0f, trigger.ProgressAt(2f));
                Assert.AreEqual(0.5f, trigger.ProgressAt(2f + length * 0.25f).Value, 1e-3f, "twice as fast");
                Assert.AreEqual(1f, trigger.ProgressAt(trigger.End).Value, 1e-3f);
                Assert.IsNull(trigger.ProgressAt(trigger.End + 0.01f));
            }
            finally
            {
                Object.DestroyImmediate(wrapper);
            }
        }

        [Test]
        public void CurveTimeMap_CutsASpanWhereACycleStarts()
        {
            var spans = new List<(float, float)>();
            CurveTimeMap.Identity.ToCurve(0.2f, 0.5f, spans);
            CollectionAssert.AreEqual(new[] { (0.2f, 0.5f) }, spans);

            new CurveTimeMap(2f, 0f, loops: true).ToCurve(0.375f, 0.625f, spans);
            CollectionAssert.AreEqual(new[] { (0.75f, 1f), (0f, 0.25f) }, spans);

            new CurveTimeMap(4f, 0f, loops: true).ToCurve(0.25f, 0.75f, spans);
            CollectionAssert.AreEqual(new[] { (0f, 1f) }, spans, "more than a whole cycle");
        }

        [Test]
        public void CurveTimeMap_MirrorsTheCyclesAndPhase_BothWays()
        {
            var map = new CurveTimeMap(2f, 0.25f, loops: true);
            Assert.AreEqual(0.25f, map.ToCurve(0f), 1e-4f);
            Assert.AreEqual(0.45f, map.ToCurve(0.6f), 1e-4f);
            Assert.AreEqual(0.6f, map.ToProgress(0.45f, 0.6f), 1e-4f);
            Assert.AreEqual(0.7f, map.ToProgress(0.65f, 0.6f), 1e-4f, "within the running cycle");

            Assert.AreEqual(1f, new CurveTimeMap(1f, 0f, loops: true).ToCurve(1f), "the end of the only cycle");
        }
    }
}
