using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor
{
    /// <summary>How a key's tangents behave, for both sides at once (Unity's curve editor menu).</summary>
    public enum KeyTangents
    {
        ClampedAuto,
        Auto,
        FreeSmooth,
        Flat,
        Broken,
        Linear,
        Constant,
    }

    /// <summary>
    /// Key edits on an <see cref="AnimationCurve"/> for <see cref="CurveView"/>: they change the curve given, keep the keys
    /// sorted and their automatic tangents up to date, and report where the edited keys ended up (selections are key indices).
    /// </summary>
    public static class CurveKeys
    {
        private const float SameTime = 1e-4f;

        /// <summary>
        /// <paramref name="source"/> with the <paramref name="selected"/> keys moved together, kept within times 0..1. An
        /// unselected key they land on is replaced. <paramref name="selected"/> becomes their new indices.
        /// </summary>
        public static AnimationCurve Move(AnimationCurve source, List<int> selected, float timeDelta, float valueDelta)
        {
            var keys = source.keys;
            float first = float.PositiveInfinity, last = float.NegativeInfinity;
            foreach (int index in selected)
            {
                first = Mathf.Min(first, keys[index].time);
                last = Mathf.Max(last, keys[index].time);
            }
            timeDelta = Mathf.Clamp(timeDelta, Mathf.Min(0f, -first), Mathf.Max(0f, 1f - last));

            var moved = new List<Keyframe>();
            foreach (int index in selected)
            {
                var key = keys[index];
                key.time += timeDelta;
                key.value += valueDelta;
                moved.Add(key);
            }

            var all = new List<(Keyframe Key, bool Moved)>();
            for (int i = 0; i < keys.Length; i++)
            {
                if (selected.Contains(i)) continue;
                float time = keys[i].time;
                if (!moved.Exists(key => Mathf.Abs(key.time - time) < SameTime)) all.Add((keys[i], false));
            }
            foreach (var key in moved) all.Add((key, true));
            all.Sort((a, b) => a.Key.time.CompareTo(b.Key.time));

            selected.Clear();
            var result = new Keyframe[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                result[i] = all[i].Key;
                if (all[i].Moved) selected.Add(i);
            }
            var curve = new AnimationCurve(result) { preWrapMode = source.preWrapMode, postWrapMode = source.postWrapMode };
            RefreshTangents(curve);
            return curve;
        }

        /// <summary>Adds a key with clamped-auto tangents (or moves the one already at that time); returns its index.</summary>
        public static int Add(AnimationCurve curve, float time, float value)
        {
            time = Mathf.Clamp01(time);
            for (int i = 0; i < curve.length; i++)
            {
                if (Mathf.Abs(curve[i].time - time) >= SameTime) continue;
                var existing = curve[i];
                existing.value = value;
                curve.MoveKey(i, existing);
                RefreshTangents(curve);
                return i;
            }

            int index = curve.AddKey(new Keyframe(time, value));
            SetTangents(curve, new[] { index }, KeyTangents.ClampedAuto);
            return index;
        }

        public static void Remove(AnimationCurve curve, IEnumerable<int> indices)
        {
            var sorted = new List<int>(indices);
            sorted.Sort();
            for (int i = sorted.Count - 1; i >= 0; i--) curve.RemoveKey(sorted[i]);
            RefreshTangents(curve);
        }

        public static void SetTangents(AnimationCurve curve, IEnumerable<int> indices, KeyTangents tangents)
        {
            foreach (int index in indices)
            {
                switch (tangents)
                {
                    case KeyTangents.ClampedAuto:
                        SetModes(AnimationUtility.TangentMode.ClampedAuto, false);
                        break;
                    case KeyTangents.Auto:
                        SetModes(AnimationUtility.TangentMode.Auto, false);
                        break;
                    case KeyTangents.Linear:
                        SetModes(AnimationUtility.TangentMode.Linear, true);
                        break;
                    case KeyTangents.Constant:
                        SetModes(AnimationUtility.TangentMode.Constant, true);
                        break;
                    case KeyTangents.Broken:
                        SetModes(AnimationUtility.TangentMode.Free, true);
                        SetSlopes(Finite(curve[index].inTangent), Finite(curve[index].outTangent));
                        break;
                    case KeyTangents.Flat:
                        SetModes(AnimationUtility.TangentMode.Free, false);
                        SetSlopes(0f, 0f);
                        break;
                    case KeyTangents.FreeSmooth:
                        SetModes(AnimationUtility.TangentMode.Free, false);
                        float slope = (Finite(curve[index].inTangent) + Finite(curve[index].outTangent)) * 0.5f;
                        SetSlopes(slope, slope);
                        break;
                }

                void SetModes(AnimationUtility.TangentMode mode, bool broken)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, index, mode);
                    AnimationUtility.SetKeyRightTangentMode(curve, index, mode);
                    AnimationUtility.SetKeyBroken(curve, index, broken); // last: setting a mode breaks the key
                }

                void SetSlopes(float left, float right)
                {
                    var key = curve[index];
                    key.inTangent = left;
                    key.outTangent = right;
                    curve.MoveKey(index, key);
                }
            }
            RefreshTangents(curve);
        }

        /// <summary>Sets one side's slope by hand: that side becomes free, and the other follows unless the key is broken.</summary>
        public static void SetSlope(AnimationCurve curve, int index, bool left, float slope)
        {
            bool broken = AnimationUtility.GetKeyBroken(curve, index);
            if (left || !broken) AnimationUtility.SetKeyLeftTangentMode(curve, index, AnimationUtility.TangentMode.Free);
            if (!left || !broken) AnimationUtility.SetKeyRightTangentMode(curve, index, AnimationUtility.TangentMode.Free);
            AnimationUtility.SetKeyBroken(curve, index, broken);

            var key = curve[index];
            if (left || !broken) key.inTangent = slope;
            if (!left || !broken) key.outTangent = slope;
            curve.MoveKey(index, key);
            RefreshTangents(curve);
        }

        // Automatic tangents depend on the neighbours, and Unity recomputes them only when a key's mode is set — which also
        // marks the key broken, so that is put back.
        private static void RefreshTangents(AnimationCurve curve)
        {
            for (int i = 0; i < curve.length; i++)
            {
                var left = AnimationUtility.GetKeyLeftTangentMode(curve, i);
                var right = AnimationUtility.GetKeyRightTangentMode(curve, i);
                bool broken = AnimationUtility.GetKeyBroken(curve, i);
                if (left != AnimationUtility.TangentMode.Free) AnimationUtility.SetKeyLeftTangentMode(curve, i, left);
                if (right != AnimationUtility.TangentMode.Free) AnimationUtility.SetKeyRightTangentMode(curve, i, right);
                AnimationUtility.SetKeyBroken(curve, i, broken);
            }
        }

        private static float Finite(float slope) => float.IsInfinity(slope) || float.IsNaN(slope) ? 0f : slope;
    }
}
