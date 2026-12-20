using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor
{
    /// <summary>
    /// An embeddable IMGUI editor of one <see cref="AnimationCurve"/> over times 0..1, with a playhead (Unity's own curve
    /// editor is internal). Drag keys and tangent handles, box select, double-click to add a key, right-click for tangents;
    /// wheel zooms (Ctrl: time only, Shift: value only), middle or Alt drag pans, the ruler on top drags the playhead.
    /// Holds only view state (zoom, selection): the curve is given and taken back on every <see cref="Draw"/>.
    /// </summary>
    internal sealed class CurveView
    {
        private const float RulerHeight = 16f;
        private const float KeyRadius = 4f;
        private const float GrabRadius = 8f;
        private const float HandleLength = 44f;
        private const float DragThreshold = 3f;

        private static readonly Color Background = new(0.13f, 0.13f, 0.14f);
        private static readonly Color RulerColor = new(0.19f, 0.19f, 0.2f);
        private static readonly Color OutsideColor = new(0f, 0f, 0f, 0.25f);
        private static readonly Color GridColor = new(1f, 1f, 1f, 0.06f);
        private static readonly Color ZeroColor = new(1f, 1f, 1f, 0.22f);
        private static readonly Color PlayheadColor = new(1f, 0.35f, 0.3f);
        private static readonly int ControlHint = "HobbitowoCurveView".GetHashCode();

        private enum Drag
        {
            None,
            Keys,
            Tangent,
            Box,
            Pan,
            Playhead,
        }

        private readonly List<int> _selected = new();
        private Rect _view = new(-0.03f, -0.1f, 1.06f, 1.2f); // what is visible, in curve units
        private Drag _drag;
        private bool _dragMoved;
        private Vector2 _dragStart;
        private Rect _dragView;
        private AnimationCurve _dragCurve; // the curve as the drag began: every drag event edits it anew
        private readonly List<int> _dragSelection = new();
        private int _tangentKey;
        private bool _tangentLeft;
        private Func<AnimationCurve, AnimationCurve> _pending; // an edit picked from a menu, done on the next event
        private Vector3[] _points = Array.Empty<Vector3>();
        private Rect _body;

        /// <summary>A span of the curve's time shaded behind it.</summary>
        public readonly struct Band
        {
            public readonly float Start;
            public readonly float End;
            public readonly string Label;
            public readonly Color Color;
            /// <summary>The line its label is on, from the bottom (bands may overlap).</summary>
            public readonly int Row;

            public Band(float start, float end, string label, Color color, int row)
            {
                Start = start;
                End = end;
                Label = label;
                Color = color;
                Row = row;
            }
        }

        /// <summary>Another curve drawn faintly for comparison, as a function of this curve's time.</summary>
        public readonly struct Ghost
        {
            public readonly Func<float, float> Evaluate;
            public readonly Color Color;

            public Ghost(Func<float, float> evaluate, Color color)
            {
                Evaluate = evaluate;
                Color = color;
            }
        }

        /// <summary>Drawn behind the curve; filled by whoever draws the view.</summary>
        public List<Band> Bands { get; } = new();
        /// <inheritdoc cref="Bands"/>
        public List<Ghost> Ghosts { get; } = new();

        /// <summary>Selected key indices.</summary>
        public IReadOnlyList<int> Selected => _selected;
        public bool IsDragging => _drag != Drag.None;

        public void ClearSelection() => _selected.Clear();

        /// <summary>Moves the selected keys together, on the next <see cref="Draw"/>.</summary>
        public void MoveSelected(float timeDelta, float valueDelta)
            => Edit(curve => CurveKeys.Move(curve, _selected, timeDelta, valueDelta));

        // An edit from outside Draw (menus, buttons): applied on the next one.
        private void Edit(Func<AnimationCurve, AnimationCurve> edit)
        {
            _pending = edit;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        /// <summary>Fits the view to the whole curve.</summary>
        public void Frame(AnimationCurve curve)
        {
            float min = 0f, max = 0f;
            if (curve != null && curve.length > 0)
            {
                min = float.PositiveInfinity;
                max = float.NegativeInfinity;
                for (int i = 0; i <= 100; i++)
                {
                    float value = curve.Evaluate(i / 100f);
                    min = Mathf.Min(min, value);
                    max = Mathf.Max(max, value);
                }
            }
            if (max - min < 1e-3f)
            {
                float centre = (min + max) * 0.5f;
                min = centre - 1f;
                max = centre + 1f;
            }
            float margin = (max - min) * 0.12f;
            _view = Rect.MinMaxRect(-0.03f, min - margin, 1.03f, max + margin);
        }

        /// <summary>Draws and edits <paramref name="curve"/>; true when it changed.</summary>
        /// <param name="rect">Where, the ruler included.</param>
        /// <param name="curve">The curve; replaced or changed in place by an edit.</param>
        /// <param name="color">The line's colour.</param>
        /// <param name="playhead">The current moment, in the curve's time; null when it is outside the curve's run.</param>
        /// <param name="scrub">The time the playhead was dragged to; null when it wasn't.</param>
        public bool Draw(Rect rect, ref AnimationCurve curve, Color color, float? playhead, out float? scrub)
        {
            scrub = null;
            int id = GUIUtility.GetControlID(ControlHint, FocusType.Keyboard, rect);
            _body = new Rect(rect.x, rect.y + RulerHeight, rect.width, rect.height - RulerHeight);
            if (_body.width < 10f || _body.height < 10f) return false;

            // Not in the Layout pass: controls drawn from the selection must see the same one in the event that follows it.
            var e = Event.current;
            if (e.type == EventType.Layout) return false;

            bool changed = false;
            if (_pending != null)
            {
                var edit = _pending;
                _pending = null;
                curve = edit(curve);
                changed = true;
                GUI.changed = true;
            }
            int length = curve.length;
            _selected.RemoveAll(index => index >= length); // undone, or changed elsewhere

            switch (e.GetTypeForControl(id))
            {
                case EventType.Repaint:
                    Paint(rect, curve, color, playhead);
                    break;
                case EventType.MouseDown when rect.Contains(e.mousePosition):
                    changed |= OnMouseDown(id, ref curve, playhead, ref scrub);
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    changed |= OnMouseDrag(ref curve, ref scrub);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _drag = Drag.None;
                    _dragCurve = null;
                    e.Use();
                    break;
                case EventType.ScrollWheel when rect.Contains(e.mousePosition):
                    Zoom(e);
                    e.Use();
                    break;
                case EventType.KeyDown when GUIUtility.keyboardControl == id:
                    changed |= OnKey(ref curve, playhead);
                    break;
                case EventType.ValidateCommand when GUIUtility.keyboardControl == id:
                    if (e.commandName is "Delete" or "SoftDelete" or "SelectAll" or "FrameSelected") e.Use();
                    break;
                case EventType.ExecuteCommand when GUIUtility.keyboardControl == id:
                    changed |= OnCommand(e, ref curve);
                    break;
            }
            return changed;
        }

        #region Input
        private bool OnMouseDown(int id, ref AnimationCurve curve, float? playhead, ref float? scrub)
        {
            var e = Event.current;
            GUIUtility.keyboardControl = id;
            EditorGUIUtility.editingTextField = false;
            _dragStart = e.mousePosition;
            _dragView = _view;
            _dragMoved = false;
            bool changed = false;

            if (e.button == 2 || e.button == 0 && e.alt)
            {
                _drag = Drag.Pan;
            }
            else if (e.mousePosition.y < _body.y)
            {
                if (e.button != 0) return false;
                _drag = Drag.Playhead;
                scrub = Mathf.Clamp01(TimeAt(e.mousePosition.x));
            }
            else
            {
                int key = KeyAt(curve, e.mousePosition);
                if (e.button == 1)
                {
                    if (key >= 0 && !_selected.Contains(key)) Select(key);
                    ShowMenu(key, curve, e.mousePosition, playhead);
                    e.Use();
                    return false;
                }
                if (e.button != 0) return false;

                if (key < 0 && TangentAt(curve, e.mousePosition, out _tangentKey, out _tangentLeft))
                {
                    _drag = Drag.Tangent;
                }
                else if (key >= 0)
                {
                    if (e.control || e.shift)
                    {
                        if (!_selected.Remove(key)) _selected.Add(key);
                    }
                    else if (!_selected.Contains(key))
                    {
                        Select(key);
                    }
                    _drag = _selected.Count > 0 ? Drag.Keys : Drag.None;
                }
                else if (e.clickCount == 2)
                {
                    Select(CurveKeys.Add(curve, TimeAt(e.mousePosition.x), ValueAt(e.mousePosition.y)));
                    changed = true;
                    _drag = Drag.Keys;
                }
                else
                {
                    if (!e.control && !e.shift) _selected.Clear();
                    _drag = Drag.Box;
                }
                _dragCurve = Copy(curve);
            }

            _dragSelection.Clear();
            _dragSelection.AddRange(_selected);
            GUIUtility.hotControl = id;
            e.Use();
            return changed;
        }

        private bool OnMouseDrag(ref AnimationCurve curve, ref float? scrub)
        {
            var e = Event.current;
            var delta = e.mousePosition - _dragStart;
            if (!_dragMoved && delta.magnitude < DragThreshold) return false; // a click isn't a nudge
            _dragMoved = true;

            switch (_drag)
            {
                case Drag.Playhead:
                    scrub = Mathf.Clamp01(TimeAt(e.mousePosition.x));
                    return false;

                case Drag.Pan:
                    _view.x = _dragView.x - delta.x / _body.width * _view.width;
                    _view.y = _dragView.y + delta.y / _body.height * _view.height;
                    return false;

                case Drag.Box:
                    SelectBox(curve, BoxRect(e.mousePosition), e.control || e.shift);
                    return false;

                case Drag.Keys:
                {
                    if (e.shift) // along the axis dragged further
                    {
                        if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y)) delta.y = 0f;
                        else delta.x = 0f;
                    }
                    float time = delta.x / _body.width * _view.width;
                    float value = -delta.y / _body.height * _view.height;
                    if (e.control) // the first selected key onto the grid
                    {
                        var anchor = _dragCurve[_dragSelection[0]];
                        if (delta.x != 0f) time = Snap(anchor.time + time, TimeStep) - anchor.time;
                        if (delta.y != 0f) value = Snap(anchor.value + value, ValueStep) - anchor.value;
                    }
                    _selected.Clear();
                    _selected.AddRange(_dragSelection);
                    curve = CurveKeys.Move(_dragCurve, _selected, time, value);
                    return true;
                }

                case Drag.Tangent:
                {
                    var key = _dragCurve[_tangentKey];
                    float time = TimeAt(e.mousePosition.x) - key.time;
                    float nearest = _view.width / _body.width; // a pixel: the handle stays on its side
                    time = _tangentLeft ? Mathf.Min(time, -nearest) : Mathf.Max(time, nearest);
                    curve = Copy(_dragCurve);
                    CurveKeys.SetSlope(curve, _tangentKey, _tangentLeft, (ValueAt(e.mousePosition.y) - key.value) / time);
                    return true;
                }
            }
            return false;
        }

        private bool OnKey(ref AnimationCurve curve, float? playhead)
        {
            var e = Event.current;
            switch (e.keyCode)
            {
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    e.Use();
                    return RemoveSelected(curve);
                case KeyCode.F:
                    Frame(curve);
                    e.Use();
                    return false;
                case KeyCode.K:
                    e.Use();
                    if (!playhead.HasValue) return false;
                    AddOnCurve(curve, playhead.Value);
                    return true;
            }
            return false;
        }

        private bool OnCommand(Event e, ref AnimationCurve curve)
        {
            switch (e.commandName)
            {
                case "Delete":
                case "SoftDelete":
                    e.Use();
                    return RemoveSelected(curve);
                case "SelectAll":
                    _selected.Clear();
                    for (int i = 0; i < curve.length; i++) _selected.Add(i);
                    e.Use();
                    break;
                case "FrameSelected":
                    Frame(curve);
                    e.Use();
                    break;
            }
            return false;
        }

        private void Zoom(Event e)
        {
            float factor = Mathf.Clamp(1f + (e.delta.x + e.delta.y) * 0.04f, 0.5f, 2f);
            float time = TimeAt(e.mousePosition.x);
            float value = ValueAt(e.mousePosition.y);
            if (!e.shift)
            {
                float width = Mathf.Clamp(_view.width * factor, 0.01f, 4f);
                _view.x = time - (time - _view.x) * (width / _view.width);
                _view.width = width;
            }
            if (!e.control)
            {
                float height = Mathf.Clamp(_view.height * factor, 1e-4f, 1e5f);
                _view.y = value - (value - _view.y) * (height / _view.height);
                _view.height = height;
            }
            GUI.changed = true;
        }

        private void ShowMenu(int key, AnimationCurve curve, Vector2 mouse, float? playhead)
        {
            var menu = new GenericMenu();
            float time = TimeAt(mouse.x), value = ValueAt(mouse.y);
            if (key >= 0)
            {
                AddTangentItems(menu, "");
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Delete"), false, () => Edit(c =>
                {
                    RemoveSelected(c);
                    return c;
                }));
            }
            else
            {
                menu.AddItem(new GUIContent("Add Key"), false, () => Edit(c =>
                {
                    Select(CurveKeys.Add(c, time, value));
                    return c;
                }));
                if (playhead.HasValue)
                {
                    menu.AddItem(new GUIContent("Add Key At Playhead (K)"), false, () => Edit(c =>
                    {
                        AddOnCurve(c, playhead.Value);
                        return c;
                    }));
                }
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Frame (F)"), false, () => Frame(curve));
            menu.ShowAsContext();
        }

        /// <summary>Menu items that set the selected keys' tangents.</summary>
        public void AddTangentItems(GenericMenu menu, string path)
        {
            foreach (KeyTangents tangents in Enum.GetValues(typeof(KeyTangents)))
            {
                menu.AddItem(new GUIContent(path + ObjectNames.NicifyVariableName(tangents.ToString())), false, () => Edit(c =>
                {
                    CurveKeys.SetTangents(c, _selected, tangents);
                    return c;
                }));
            }
        }

        private void AddOnCurve(AnimationCurve curve, float time) => Select(CurveKeys.Add(curve, time, curve.Evaluate(time)));

        private bool RemoveSelected(AnimationCurve curve)
        {
            if (_selected.Count == 0) return false;
            CurveKeys.Remove(curve, _selected);
            _selected.Clear();
            return true;
        }

        private void Select(int key)
        {
            _selected.Clear();
            _selected.Add(key);
        }

        private void SelectBox(AnimationCurve curve, Rect box, bool add)
        {
            _selected.Clear();
            if (add) _selected.AddRange(_dragSelection);
            for (int i = 0; i < curve.length; i++)
            {
                if (box.Contains(PointAt(curve[i].time, curve[i].value)) && !_selected.Contains(i)) _selected.Add(i);
            }
        }

        private Rect BoxRect(Vector2 mouse) => Rect.MinMaxRect(
            Mathf.Min(_dragStart.x, mouse.x), Mathf.Min(_dragStart.y, mouse.y),
            Mathf.Max(_dragStart.x, mouse.x), Mathf.Max(_dragStart.y, mouse.y));

        private int KeyAt(AnimationCurve curve, Vector2 mouse)
        {
            int nearest = -1;
            float distance = GrabRadius;
            for (int i = 0; i < curve.length; i++)
            {
                float d = Vector2.Distance(PointAt(curve[i].time, curve[i].value), mouse);
                if (d > distance) continue;
                distance = d;
                nearest = i;
            }
            return nearest;
        }

        private bool TangentAt(AnimationCurve curve, Vector2 mouse, out int key, out bool left)
        {
            foreach (int index in _selected)
            {
                for (int side = 0; side < 2; side++)
                {
                    if (!TryGetHandle(curve, index, side == 0, out var handle) || Vector2.Distance(handle, mouse) > GrabRadius) continue;
                    key = index;
                    left = side == 0;
                    return true;
                }
            }
            key = -1;
            left = false;
            return false;
        }

        // The end of a key's tangent handle on one side; none past the first or last key, nor for constant (stepped) tangents.
        private bool TryGetHandle(AnimationCurve curve, int index, bool left, out Vector2 position)
        {
            position = default;
            if (left ? index == 0 : index == curve.length - 1) return false;
            var key = curve[index];
            float slope = left ? key.inTangent : key.outTangent;
            if (float.IsInfinity(slope) || float.IsNaN(slope)) return false;

            var direction = new Vector2(_body.width / _view.width, -slope * _body.height / _view.height).normalized;
            position = PointAt(key.time, key.value) + (left ? -direction : direction) * HandleLength;
            return true;
        }
        #endregion

        #region Drawing
        private void Paint(Rect rect, AnimationCurve curve, Color color, float? playhead)
        {
            EditorGUI.DrawRect(rect, Background);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, RulerHeight), RulerColor);

            GUI.BeginClip(rect);
            var body = _body;
            _body = new Rect(0f, RulerHeight, body.width, body.height); // clip space while painting
            var dragStart = _dragStart;
            _dragStart -= rect.position;

            PaintGrid();
            foreach (var band in Bands) PaintBand(band);
            foreach (var ghost in Ghosts) PaintLine(ghost.Evaluate, new Color(ghost.Color.r, ghost.Color.g, ghost.Color.b, 0.35f), 1.5f);
            if (curve.length > 0) PaintLine(curve.Evaluate, color, 2.5f);
            PaintKeys(curve, color);

            if (playhead.HasValue)
            {
                float x = PointAt(playhead.Value, 0f).x;
                EditorGUI.DrawRect(new Rect(x - 0.5f, 0f, 1f, rect.height), PlayheadColor);
                EditorGUI.DrawRect(new Rect(x - 4f, 0f, 9f, 5f), PlayheadColor);
            }

            if (_drag == Drag.Box && _dragMoved)
            {
                var box = BoxRect(Event.current.mousePosition);
                EditorGUI.DrawRect(box, new Color(0.4f, 0.6f, 1f, 0.15f));
            }
            if (curve.length == 0)
                GUI.Label(new Rect(8f, RulerHeight + 4f, _body.width, 18f), "Empty: double-click to add a key, K adds one at the playhead.", EditorStyles.whiteMiniLabel);

            _dragStart = dragStart;
            _body = body;
            GUI.EndClip();
        }

        private void PaintGrid()
        {
            // Outside 0..1 nothing is ever evaluated.
            float start = Mathf.Max(0f, PointAt(0f, 0f).x), end = Mathf.Min(_body.width, PointAt(1f, 0f).x);
            if (start > 0f) EditorGUI.DrawRect(new Rect(0f, _body.y, start, _body.height), OutsideColor);
            if (end < _body.width) EditorGUI.DrawRect(new Rect(end, _body.y, _body.width - end, _body.height), OutsideColor);

            float step = TimeStep;
            float first = Mathf.Ceil(_view.xMin / step) * step;
            int lines = Mathf.Min(200, Mathf.FloorToInt((_view.xMax - first) / step) + 1);
            for (int i = 0; i < lines; i++)
            {
                float time = first + i * step;
                float x = PointAt(time, 0f).x;
                EditorGUI.DrawRect(new Rect(x, _body.y, 1f, _body.height), GridColor);
                GUI.Label(new Rect(x + 2f, 0f, 50f, RulerHeight), Number(time, step), EditorStyles.whiteMiniLabel);
            }

            step = ValueStep;
            first = Mathf.Ceil(_view.yMin / step) * step;
            lines = Mathf.Min(200, Mathf.FloorToInt((_view.yMax - first) / step) + 1);
            for (int i = 0; i < lines; i++)
            {
                float value = first + i * step;
                bool zero = Mathf.Abs(value) < step * 0.01f;
                float y = PointAt(0f, value).y;
                EditorGUI.DrawRect(new Rect(0f, y, _body.width, 1f), zero ? ZeroColor : GridColor);
                GUI.Label(new Rect(2f, y - 14f, 60f, 14f), Number(zero ? 0f : value, step), EditorStyles.whiteMiniLabel);
            }
        }

        private void PaintBand(in Band band)
        {
            float start = PointAt(band.Start, 0f).x, end = PointAt(band.End, 0f).x;
            var color = band.Color;
            EditorGUI.DrawRect(new Rect(start, _body.y, end - start, _body.height), new Color(color.r, color.g, color.b, 0.1f));
            var edge = new Color(color.r, color.g, color.b, 0.45f);
            EditorGUI.DrawRect(new Rect(start, _body.y, 1f, _body.height), edge);
            EditorGUI.DrawRect(new Rect(end - 1f, _body.y, 1f, _body.height), edge);

            var previous = GUI.contentColor;
            GUI.contentColor = Color.Lerp(color, Color.white, 0.35f);
            GUI.Label(new Rect(start + 2f, _body.yMax - 15f - band.Row * 12f, Mathf.Max(0f, end - start - 2f), 14f), band.Label, EditorStyles.whiteMiniLabel);
            GUI.contentColor = previous;
        }

        private void PaintLine(Func<float, float> evaluate, Color color, float width)
        {
            int count = Mathf.Max(2, Mathf.CeilToInt(_body.width * 0.5f) + 1);
            if (_points.Length != count) _points = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float time = _view.x + _view.width * i / (count - 1);
                _points[i] = PointAt(time, evaluate(Mathf.Clamp01(time)));
            }
            Handles.color = color;
            Handles.DrawAAPolyLine(width, _points);
        }

        private void PaintKeys(AnimationCurve curve, Color color)
        {
            foreach (int index in _selected)
            {
                var key = PointAt(curve[index].time, curve[index].value);
                for (int side = 0; side < 2; side++)
                {
                    if (!TryGetHandle(curve, index, side == 0, out var handle)) continue;
                    Handles.color = new Color(1f, 1f, 1f, 0.45f);
                    Handles.DrawAAPolyLine(1.5f, key, handle);
                    Handles.color = new Color(0.85f, 0.85f, 0.85f);
                    Handles.DrawSolidDisc(handle, Vector3.forward, 3f);
                }
            }

            for (int i = 0; i < curve.length; i++)
            {
                var position = PointAt(curve[i].time, curve[i].value);
                bool selected = _selected.Contains(i);
                Handles.color = Background;
                Handles.DrawSolidDisc(position, Vector3.forward, KeyRadius + 1.5f);
                Handles.color = selected ? Color.white : color;
                Handles.DrawSolidDisc(position, Vector3.forward, KeyRadius);
                if (selected && _drag == Drag.Keys && _dragMoved && _selected.Count == 1)
                    GUI.Label(new Rect(position.x + 8f, position.y - 18f, 120f, 16f), $"{curve[i].time:0.000}, {curve[i].value:0.###}", EditorStyles.whiteMiniLabel);
            }
        }
        #endregion

        #region Coordinates
        private Vector2 PointAt(float time, float value) => new(
            _body.x + (time - _view.x) / _view.width * _body.width,
            _body.yMax - (value - _view.y) / _view.height * _body.height);

        private float TimeAt(float x) => _view.x + (x - _body.x) / _body.width * _view.width;
        private float ValueAt(float y) => _view.y + (_body.yMax - y) / _body.height * _view.height;

        private float TimeStep => NiceStep(_view.width, _body.width, 60f);
        private float ValueStep => NiceStep(_view.height, _body.height, 28f);

        // The smallest 1/2/5 × 10^n step whose lines are at least `spacing` pixels apart.
        private static float NiceStep(float range, float pixels, float spacing)
        {
            float raw = range * spacing / pixels;
            float power = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));
            float scaled = raw / power;
            return (scaled <= 1f ? 1f : scaled <= 2f ? 2f : scaled <= 5f ? 5f : 10f) * power;
        }

        private static float Snap(float value, float step) => Mathf.Round(value / step) * step;

        private static string Number(float value, float step)
        {
            int decimals = Mathf.Clamp(-Mathf.FloorToInt(Mathf.Log10(step) + 1e-3f), 0, 5);
            return value.ToString("F" + decimals);
        }

        private static AnimationCurve Copy(AnimationCurve curve) => new(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
        #endregion
    }
}
