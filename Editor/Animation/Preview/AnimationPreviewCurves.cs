using System;
using System.Collections.Generic;
using Hobbitowo.Animation.Playables;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>
    /// The curve panel at the bottom of the <see cref="AnimationPreviewWindow"/>: on the left a menu of every curve in the
    /// wrapper and the selected one's settings, on the right the curve itself (<see cref="CurveView"/>), its playhead tied to
    /// the preview's. Edits go through the wrapper's SerializedObject (undo, live in the preview).
    /// </summary>
    [Serializable]
    internal sealed class AnimationPreviewCurves
    {
        private const float MinHeight = 170f;
        private const float SideWidth = 230f;
        private const float SplitterHeight = 5f;

        [SerializeField] private bool _visible = true;
        [SerializeField] private float _height = 230f;
        [SerializeField] private string _path;

        private readonly List<WrapperCurves.Entry> _entries = new();
        private readonly List<WrapperCurves.Range> _ranges = new();
        private readonly List<(float Start, float End)> _spans = new();
        private readonly CurveView _view = new();
        private SerializedObject _serialized;
        private string _framedPath;
        private int _dirtyCount = -1;
        private float _dragOffset;
        private Rect _area;

        public bool Visible
        {
            get => _visible;
            set => _visible = value;
        }

        /// <summary>Takes the panel's space at the bottom of the window and runs it.</summary>
        /// <param name="wrapper">The wrapper whose curves are edited.</param>
        /// <param name="moment">The wrapper's progress at the preview's moment, 0..1; null when it isn't running then.</param>
        /// <param name="empty">Shown when there is no wrapper.</param>
        /// <param name="maxHeight">What the window can spare.</param>
        /// <param name="scrub">The progress the playhead was dragged to; null when it wasn't.</param>
        /// <returns>True when the wrapper was edited.</returns>
        public bool OnGUI(AnimationWrapper wrapper, float? moment, string empty, float maxHeight, out float? scrub)
        {
            scrub = null;
            DrawSplitter(maxHeight);
            Rect reserved = GUILayoutUtility.GetRect(10f, Mathf.Clamp(_height, MinHeight, Mathf.Max(MinHeight, maxHeight)), GUILayout.ExpandWidth(true));
            if (Event.current.type is not (EventType.Layout or EventType.Used)) // those only have a dummy rect
            {
                if (_area != reserved) HandleUtility.Repaint(); // laid out for the old size
                _area = reserved;
            }
            Rect area = _area;
            EditorGUI.DrawRect(area, new Color(0.2f, 0.2f, 0.21f));

            if (!wrapper)
            {
                GUI.Label(area, empty, EditorStyles.centeredGreyMiniLabel);
                return false;
            }
            Bind(wrapper);
            if (_entries.Count == 0) return false;

            var curve = _serialized.FindProperty(_path);
            var side = new Rect(area.x + 6f, area.y + 6f, SideWidth - 12f, area.height - 12f);
            using (new GUILayout.AreaScope(side)) DrawSide(curve);

            var map = WrapperCurves.TimeMapOf(_serialized, _path);
            var value = curve.animationCurveValue;
            if (_framedPath != _path)
            {
                _framedPath = _path;
                _view.ClearSelection();
                _view.Frame(value);
            }

            float progress = moment ?? 0f;
            if (Event.current.type == EventType.Repaint) PrepareBackdrop(map, progress);
            var viewRect = new Rect(area.x + SideWidth, area.y, area.width - SideWidth, area.height);
            if (_view.Draw(viewRect, ref value, ColorOf(_path), moment.HasValue ? map.ToCurve(progress) : null, out float? time))
                curve.animationCurveValue = value;
            if (time.HasValue) scrub = map.ToProgress(time.Value, progress);

            return _serialized.ApplyModifiedProperties();
        }

        /// <summary>Selects the first curve under the property at <paramref name="path"/>, one that does something if there is any, and shows the panel.</summary>
        public void Open(AnimationWrapper wrapper, string path)
        {
            _visible = true;
            Bind(wrapper);
            var curves = _entries.FindAll(entry => entry.Path.StartsWith(path + "."));
            if (curves.Count == 0) return;
            int active = curves.FindIndex(entry => !WrapperCurves.IsOff(_serialized, entry.Path));
            _path = curves[Mathf.Max(active, 0)].Path;
        }

        // Behind the curve: the modules' ranges, and the other axes as they play next to this one (on its value scale).
        private void PrepareBackdrop(CurveTimeMap map, float progress)
        {
            _view.Bands.Clear();
            foreach (var range in _ranges)
            {
                map.ToCurve(range.Min, range.Max, _spans);
                foreach (var (start, end) in _spans)
                    _view.Bands.Add(new CurveView.Band(start, end, range.Name, range.Color, range.Module % 4));
            }

            _view.Ghosts.Clear();
            float scale = WrapperCurves.MultiplierOf(_serialized, _path);
            foreach (string path in WrapperCurves.OtherAxes(_serialized, _path))
            {
                if (WrapperCurves.IsOff(_serialized, path)) continue;
                var curve = _serialized.FindProperty(path).animationCurveValue;
                if (curve.length == 0) continue;
                var other = WrapperCurves.TimeMapOf(_serialized, path);
                float multiplier = WrapperCurves.MultiplierOf(_serialized, path) / (scale == 0f ? 1f : scale);
                _view.Ghosts.Add(new CurveView.Ghost(time => curve.Evaluate(other.ToCurve(map.ToProgress(time, progress))) * multiplier, ColorOf(path)));
            }
        }

        /// <summary>The wrapper changed from outside (undo): look its curves up again.</summary>
        public void Invalidate() => _dirtyCount = -1;

        public void Dispose()
        {
            _serialized?.Dispose();
            _serialized = null;
        }

        private void Bind(AnimationWrapper wrapper)
        {
            if (_serialized == null || _serialized.targetObject != wrapper)
            {
                _serialized?.Dispose();
                _serialized = new SerializedObject(wrapper);
                _dirtyCount = -1;
                _framedPath = null;
            }
            _serialized.Update();

            int dirty = EditorUtility.GetDirtyCount(wrapper);
            if (dirty != _dirtyCount)
            {
                _dirtyCount = dirty;
                WrapperCurves.Collect(_serialized, _entries);
                WrapperCurves.CollectRanges(_serialized, _ranges);
            }
            // The same curve in the next wrapper when it has one (an attack and its mirror are built alike).
            if (_entries.Count > 0 && !_entries.Exists(entry => entry.Path == _path)) _path = _entries[0].Path;
        }

        private void DrawSide(SerializedProperty curve)
        {
            string name = _entries.Find(entry => entry.Path == _path).Name;
            bool off = WrapperCurves.IsOff(_serialized, _path);
            if (EditorGUILayout.DropdownButton(new GUIContent(name.Replace("/", " › "), "The curve being edited: " + name), FocusType.Passive))
                ShowCurveMenu();

            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 70f;

            // Unity's field: its own editor window, presets, copy and paste (right-click).
            EditorGUILayout.PropertyField(curve, new GUIContent("Curve", "Right-click: copy / paste. Click: Unity's curve window (presets)."));

            var group = WrapperCurves.SwitchOf(_serialized, _path);
            if (group != null) EditorGUILayout.PropertyField(group, new GUIContent("Group On", "Whether the wrapper uses this group of curves at all."));
            var looping = WrapperCurves.LoopingCurveOf(_serialized, _path);
            if (looping != null)
            {
                EditorGUILayout.PropertyField(looping.FindPropertyRelative("_enabled"), new GUIContent("Enabled"));
                EditorGUILayout.PropertyField(looping.FindPropertyRelative("_curveMultiplier"), new GUIContent("Multiplier", "The curve's value is multiplied by this."));
                EditorGUILayout.PropertyField(looping.FindPropertyRelative("_cycleMultiplier"), new GUIContent("Cycles", "Passes through the curve over the wrapper's run."));
                EditorGUILayout.PropertyField(looping.FindPropertyRelative("_phaseOffset"), new GUIContent("Phase"));
            }
            if (off && GUILayout.Button(new GUIContent("Off: Turn On", "The curve has no effect now: it (or its group) is disabled, or a multiplier is zero.")))
                WrapperCurves.TurnOn(_serialized, _path);

            DrawSelectedKeys(curve.animationCurveValue);
            EditorGUIUtility.labelWidth = labelWidth;
        }

        private void DrawSelectedKeys(AnimationCurve curve)
        {
            int count = 0;
            foreach (int index in _view.Selected)
            {
                if (index < curve.length) count++;
            }
            if (count == 0 || count < _view.Selected.Count)
            {
                GUILayout.Label("Double-click: add key   K: at playhead\nF: frame   Del: delete   Right-click: tangents\nDrag + Ctrl: snap   + Shift: one axis", EditorStyles.miniLabel);
                return;
            }

            if (count == 1)
            {
                int index = _view.Selected[0];
                var key = curve[index];
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    EditorGUIUtility.labelWidth = 32f;
                    float time = EditorGUILayout.DelayedFloatField("Time", key.time);
                    float value = EditorGUILayout.DelayedFloatField("Value", key.value);
                    EditorGUIUtility.labelWidth = 70f;
                    if (EditorGUI.EndChangeCheck())
                        _view.MoveSelected(time - key.time, value - key.value);
                }
            }

            if (EditorGUILayout.DropdownButton(new GUIContent(count == 1 ? "Tangents" : $"Tangents of {count} keys"), FocusType.Passive))
            {
                var menu = new GenericMenu();
                _view.AddTangentItems(menu, "");
                menu.ShowAsContext();
            }
        }

        private void ShowCurveMenu()
        {
            var menu = new GenericMenu();
            foreach (var entry in _entries)
            {
                string path = entry.Path;
                string label = WrapperCurves.IsOff(_serialized, path) ? entry.Name + "  (off)" : entry.Name;
                menu.AddItem(new GUIContent(label), path == _path, () => _path = path);
            }
            menu.ShowAsContext();
        }

        private void DrawSplitter(float maxHeight)
        {
            Rect bar = GUILayoutUtility.GetRect(10f, SplitterHeight, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(bar, new Color(0.1f, 0.1f, 0.1f));
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.ResizeVertical);

            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && bar.Contains(e.mousePosition):
                    GUIUtility.hotControl = id;
                    _dragOffset = _height + e.mousePosition.y;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    _height = Mathf.Clamp(_dragOffset - e.mousePosition.y, MinHeight, Mathf.Max(MinHeight, maxHeight));
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }

        // Axes in their usual colours.
        private static Color ColorOf(string path)
        {
            if (path.EndsWith("._xCurve._curve")) return new Color(0.95f, 0.4f, 0.35f);
            if (path.EndsWith("._yCurve._curve")) return new Color(0.5f, 0.85f, 0.35f);
            if (path.EndsWith("._zCurve._curve")) return new Color(0.4f, 0.6f, 1f);
            return new Color(0.95f, 0.65f, 0.15f);
        }
    }
}
