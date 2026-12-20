using System.Collections.Generic;
using Hobbitowo.Animation.Curves;
using Hobbitowo.Animation.Playables;
using Hobbitowo.Inspector;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>
    /// Every <see cref="AnimationCurve"/> serialized in an <see cref="AnimationWrapper"/>, embedded modules included, found by
    /// walking its properties — a new module's curves show up without any code here.
    /// </summary>
    internal static class WrapperCurves
    {
        /// <summary>One curve: where it is serialized and what it is called ("Curve Animation/Camera/Rotation/Y").</summary>
        public readonly struct Entry
        {
            public readonly string Path;
            public readonly string Name;

            public Entry(string path, string name)
            {
                Path = path;
                Name = name;
            }
        }

        /// <summary>A span of the wrapper's progress one of its modules works in (a hit window, the blend out).</summary>
        public readonly struct Range
        {
            public readonly string Name;
            public readonly float Min;
            public readonly float Max;
            public readonly Color Color;
            /// <summary>The module's index.</summary>
            public readonly int Module;

            public Range(string name, float min, float max, Color color, int module)
            {
                Name = name;
                Min = min;
                Max = max;
                Color = color;
                Module = module;
            }
        }

        /// <summary>
        /// The progress ranges of the wrapper's modules: every <see cref="MinMaxFloat"/> they serialize, which by convention is
        /// a share of the run.
        /// </summary>
        public static void CollectRanges(SerializedObject wrapper, List<Range> ranges)
        {
            ranges.Clear();
            var modules = wrapper.FindProperty("<Modules>k__BackingField");
            for (int i = 0; modules != null && i < modules.arraySize; i++)
            {
                var module = modules.GetArrayElementAtIndex(i);
                if (module.managedReferenceValue == null) continue;
                var color = module.managedReferenceValue switch
                {
                    HitWindowsModule => new Color(1f, 0.45f, 0.25f),
                    BlendOutModule => new Color(0.35f, 0.6f, 1f),
                    _ => new Color(0.75f, 0.5f, 1f),
                };

                string name = ElementName(module);
                var property = module.Copy();
                var end = module.GetEndProperty();
                while (property.Next(property.propertyType is SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference)
                       && !SerializedProperty.EqualContents(property, end))
                {
                    if (property.isArray || property.type != nameof(MinMaxFloat)) continue; // an array has its elements' type name
                    ranges.Add(new Range(name, property.FindPropertyRelative("min").floatValue, property.FindPropertyRelative("max").floatValue, color, i));
                }
            }
        }

        /// <summary>The other axes of the <see cref="Curve3D"/> the curve at <paramref name="path"/> is an axis of (none for other curves).</summary>
        public static IEnumerable<string> OtherAxes(SerializedObject wrapper, string path)
        {
            var looping = LoopingCurveOf(wrapper, path);
            string parent = looping != null ? ParentPath(looping.propertyPath) : null;
            if (Find(wrapper, parent)?.type != nameof(Curve3D)) yield break;
            foreach (string axis in new[] { "_xCurve", "_yCurve", "_zCurve" })
            {
                string other = $"{parent}.{axis}._curve";
                if (other != path) yield return other;
            }
        }

        /// <summary>What the curve's value is multiplied by when the wrapper plays.</summary>
        public static float MultiplierOf(SerializedObject wrapper, string path)
            => LoopingCurveOf(wrapper, path)?.FindPropertyRelative("_curveMultiplier").floatValue ?? 1f;

        /// <summary>The property is a curve, or nothing but curves.</summary>
        public static bool IsCurve(SerializedProperty property)
            => property.propertyType == SerializedPropertyType.AnimationCurve || property.type is nameof(LoopingCurve) or nameof(Curve3D);

        /// <summary>There is a curve somewhere under the property.</summary>
        public static bool HoldsCurves(SerializedProperty property)
        {
            if (property.propertyType is not (SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference)) return false;
            var child = property.Copy();
            var end = property.GetEndProperty();
            bool enter = true;
            while (child.Next(enter) && !SerializedProperty.EqualContents(child, end))
            {
                if (IsCurve(child)) return true;
                enter = child.propertyType is SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference;
            }
            return false;
        }

        public static void Collect(SerializedObject wrapper, List<Entry> entries)
        {
            entries.Clear();
            var property = wrapper.GetIterator();
            bool enter = true;
            while (property.Next(enter))
            {
                bool isCurve = property.propertyType == SerializedPropertyType.AnimationCurve;
                if (isCurve) entries.Add(new Entry(property.propertyPath, NameOf(wrapper, property.propertyPath)));
                enter = !isCurve && property.propertyType is SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference;
            }
        }

        /// <summary>The <see cref="LoopingCurve"/> the curve at <paramref name="path"/> belongs to; null when it stands alone.</summary>
        public static SerializedProperty LoopingCurveOf(SerializedObject wrapper, string path)
        {
            var parent = Find(wrapper, ParentPath(path));
            return parent != null && parent.type == nameof(LoopingCurve) ? parent : null;
        }

        /// <summary>The nearest on/off switch above the curve (its own axis excluded): hand IK, item space; null = always on.</summary>
        public static SerializedProperty SwitchOf(SerializedObject wrapper, string path)
        {
            var looping = LoopingCurveOf(wrapper, path);
            for (string parent = ParentPath(looping != null ? looping.propertyPath : path); parent != null; parent = ParentPath(parent))
            {
                var property = wrapper.FindProperty(parent + ".<Enabled>k__BackingField");
                if (property != null && property.propertyType == SerializedPropertyType.Boolean) return property;
            }
            return null;
        }

        /// <summary>The curve does nothing as it is set up: switched off, or multiplied away.</summary>
        public static bool IsOff(SerializedObject wrapper, string path)
        {
            var group = SwitchOf(wrapper, path);
            if (group != null && !group.boolValue) return true;
            var looping = LoopingCurveOf(wrapper, path);
            return looping != null && (!looping.FindPropertyRelative("_enabled").boolValue
                                       || looping.FindPropertyRelative("_curveMultiplier").floatValue == 0f
                                       || looping.FindPropertyRelative("_cycleMultiplier").floatValue == 0f);
        }

        /// <summary>Switches the curve on, giving multipliers left at zero (a newly added array element) their neutral 1.</summary>
        public static void TurnOn(SerializedObject wrapper, string path)
        {
            var group = SwitchOf(wrapper, path);
            if (group != null) group.boolValue = true;
            var looping = LoopingCurveOf(wrapper, path);
            if (looping == null) return;
            looping.FindPropertyRelative("_enabled").boolValue = true;
            foreach (string name in new[] { "_curveMultiplier", "_cycleMultiplier" })
            {
                var multiplier = looping.FindPropertyRelative(name);
                if (multiplier.floatValue == 0f) multiplier.floatValue = 1f;
            }
        }

        /// <summary>How the wrapper's progress runs through the curve at <paramref name="path"/>.</summary>
        public static CurveTimeMap TimeMapOf(SerializedObject wrapper, string path)
        {
            var looping = LoopingCurveOf(wrapper, path);
            if (looping == null) return CurveTimeMap.Identity;

            // LoopingCurve in a Curve3D in a sequence part, whose own phase offset comes before the cycles.
            float shift = 0f;
            var part = Find(wrapper, ParentPath(ParentPath(looping.propertyPath)));
            if (part != null && part.type == nameof(CurveSequencePart)) shift = part.FindPropertyRelative("_phaseOffset").floatValue;

            float cycles = looping.FindPropertyRelative("_cycleMultiplier").floatValue;
            return new CurveTimeMap(cycles, shift * cycles + looping.FindPropertyRelative("_phaseOffset").floatValue, loops: true);
        }

        // "Modules.Array.data[0]._curveSequences.Array.data[1]._rotationCurve._yCurve._curve" → "Curve Animation/Camera/Rotation/Y"
        private static string NameOf(SerializedObject wrapper, string path)
        {
            var names = new List<string>();
            for (string current = path; current != null; current = ParentPath(current))
            {
                if (current == path && LoopingCurveOf(wrapper, path) != null) continue; // the axis says it all
                var property = wrapper.FindProperty(current);
                if (property == null) continue;

                if (!current.EndsWith("]"))
                {
                    names.Add(Trim(property.displayName));
                    continue;
                }
                names.Add(ElementName(property));
                current = ParentPath(current); // the element says what the list is
            }
            names.Reverse();
            return string.Join("/", names);
        }

        /// <summary>What a list element is called: a module by its type, a curve part by its target; numbered when others share the name.</summary>
        public static string ElementName(SerializedProperty element)
        {
            string name = BareName(element);
            string path = element.propertyPath;
            var list = element.serializedObject.FindProperty(ParentPath(path));
            int start = path.LastIndexOf('[') + 1;
            int index = int.Parse(path.Substring(start, path.Length - start - 1));
            int same = 0, number = 0;
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                if (BareName(list.GetArrayElementAtIndex(i)) != name) continue;
                same++;
                if (i <= index) number++;
            }
            return same > 1 ? $"{name} {number}" : name;
        }

        private static string BareName(SerializedProperty element)
        {
            string name;
            if (element.propertyType == SerializedPropertyType.ManagedReference)
            {
                string type = element.managedReferenceFullTypename;
                if (string.IsNullOrEmpty(type)) return "Empty";
                type = type.Substring(type.LastIndexOfAny(new[] { '.', ' ', '/' }) + 1);
                if (type.EndsWith("Module")) type = type.Substring(0, type.Length - "Module".Length);
                name = ObjectNames.NicifyVariableName(type);
            }
            else if (element.type == nameof(CurveSequencePart))
            {
                var target = element.FindPropertyRelative("_target");
                name = (AnimationTarget)target.intValue == AnimationTarget.Bone
                    ? ObjectNames.NicifyVariableName(((HumanBodyBones)element.FindPropertyRelative("_bone").intValue).ToString())
                    : ObjectNames.NicifyVariableName(((AnimationTarget)target.intValue).ToString());
            }
            else
            {
                return element.displayName;
            }

            return name;
        }

        private static string Trim(string name)
        {
            foreach (string suffix in new[] { " Curves", " Curve" })
            {
                if (name.EndsWith(suffix)) return name.Substring(0, name.Length - suffix.Length);
            }
            return name;
        }

        private static SerializedProperty Find(SerializedObject wrapper, string path) => path == null ? null : wrapper.FindProperty(path);

        // Of an array element: the list itself.
        private static string ParentPath(string path)
        {
            if (path == null) return null;
            int dot = path.LastIndexOf('.');
            if (dot < 0) return null;
            path = path.Substring(0, dot);
            return path.EndsWith(".Array") ? path.Substring(0, path.Length - ".Array".Length) : path;
        }
    }

    /// <summary>
    /// The wrapper's progress to a curve's own time and back: the same thing for a plain curve, cycles and phase for a
    /// <see cref="LoopingCurve"/> (wraps as <see cref="LoopingCurve.WrapPhase"/>).
    /// </summary>
    internal readonly struct CurveTimeMap
    {
        public static CurveTimeMap Identity => new(1f, 0f, loops: false);

        private readonly float _cycles;
        private readonly float _offset;
        private readonly bool _loops;

        public CurveTimeMap(float cycles, float offset, bool loops)
        {
            _cycles = cycles;
            _offset = offset;
            _loops = loops;
        }

        public float ToCurve(float progress) => Split(progress, out _);

        /// <summary>The progress at <paramref name="curveTime"/> within the cycle running at <paramref name="progress"/>.</summary>
        public float ToProgress(float curveTime, float progress)
        {
            if (!_loops) return Mathf.Clamp01(curveTime);
            if (Mathf.Approximately(_cycles, 0f)) return progress;
            Split(progress, out float cycle);
            return Mathf.Clamp01((cycle + curveTime - _offset) / _cycles);
        }

        /// <summary>A span of progress in the curve's time: cut in two where a new cycle starts inside it, all of it when longer than one.</summary>
        public void ToCurve(float min, float max, List<(float Start, float End)> spans)
        {
            spans.Clear();
            if (!_loops)
            {
                spans.Add((min, max));
                return;
            }
            float start = min * _cycles + _offset, end = max * _cycles + _offset;
            if (start > end) (start, end) = (end, start);
            if (end - start >= 1f)
            {
                spans.Add((0f, 1f));
                return;
            }
            float cycle = Mathf.Floor(start);
            start -= cycle;
            end -= cycle;
            spans.Add((start, Mathf.Min(end, 1f)));
            if (end > 1f) spans.Add((0f, end - 1f));
        }

        private float Split(float progress, out float cycle)
        {
            cycle = 0f;
            if (!_loops) return progress;
            float time = progress * _cycles + _offset;
            float phase = LoopingCurve.WrapPhase(time);
            cycle = Mathf.Round(time - phase);
            return phase;
        }
    }
}
