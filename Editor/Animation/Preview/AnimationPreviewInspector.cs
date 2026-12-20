using System;
using Hobbitowo.Animation.Playables;
using Hobbitowo.Inspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>
    /// The wrapper inspector on the right of the <see cref="AnimationPreviewWindow"/>: everything the wrapper serializes but its
    /// curves, which the curve panel edits — a group that has some offers a button leading there. Walks the serialized
    /// properties, so it needs nothing from the wrapper or its modules and new fields simply show up; only lists holding
    /// curves or modules are drawn by hand (Unity's would bring the curves back).
    /// </summary>
    [Serializable]
    internal sealed class AnimationPreviewInspector
    {
        private const float MinWidth = 260f;
        private const float MinPreviewWidth = 200f;
        private const float SplitterWidth = 5f;
        private const float CurvesButtonWidth = 52f;
        private const float MenuButtonWidth = 20f;

        [SerializeField] private bool _visible = true;
        [SerializeField] private float _width = 340f;
        [SerializeField] private Vector2 _scroll;

        private SerializedObject _serialized;
        private Rect _area;
        private float _dragOffset;
        private string _requestedCurves;
        private bool _offersCurves;
        private bool _changedByMenu;
        private static GUIStyle _foldout;

        public bool Visible
        {
            get => _visible;
            set => _visible = value;
        }

        private static GUIStyle Foldout => _foldout ??= new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };

        /// <summary>Cuts the inspector's part off <paramref name="rect"/>'s right side, draws it there and leaves the rest.</summary>
        /// <param name="rect">The space shared with the preview; becomes the preview's.</param>
        /// <param name="wrapper">The wrapper shown.</param>
        /// <param name="offersCurves">The curve panel is there to lead to.</param>
        /// <param name="requestedCurves">The property path of the group whose curves were asked for; null when none was.</param>
        /// <returns>True when the wrapper was edited.</returns>
        public bool OnGUI(ref Rect rect, AnimationWrapper wrapper, bool offersCurves, out string requestedCurves)
        {
            float width = Mathf.Clamp(_width, MinWidth, Mathf.Max(MinWidth, rect.width - MinPreviewWidth));
            var area = new Rect(rect.xMax - width, rect.y, width, rect.height);
            var splitter = new Rect(area.x - SplitterWidth, rect.y, SplitterWidth, rect.height);
            rect.xMax = splitter.x;

            if (Event.current.type is not (EventType.Layout or EventType.Used)) // those only have a dummy rect
            {
                if (area != _area) HandleUtility.Repaint(); // laid out for the old size
                _area = area;
            }
            DrawSplitter(splitter);
            EditorGUI.DrawRect(_area, EditorGUIUtility.isProSkin ? new Color(0.22f, 0.22f, 0.22f) : new Color(0.78f, 0.78f, 0.78f));

            requestedCurves = null;
            if (!wrapper)
            {
                GUI.Label(_area, "No wrapper.", EditorStyles.centeredGreyMiniLabel);
                return false;
            }
            if (_serialized == null || _serialized.targetObject != wrapper)
            {
                _serialized?.Dispose();
                _serialized = new SerializedObject(wrapper);
            }
            _serialized.Update();

            _requestedCurves = null;
            _offersCurves = offersCurves;
            float labelWidth = EditorGUIUtility.labelWidth;
            bool wideMode = EditorGUIUtility.wideMode;
            EditorGUIUtility.labelWidth = _area.width * 0.4f;
            EditorGUIUtility.wideMode = true;
            using (new GUILayout.AreaScope(new Rect(_area.x + 4f, _area.y + 4f, _area.width - 8f, _area.height - 8f)))
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = scroll.scrollPosition;
                EditorGUILayout.LabelField(wrapper.name, EditorStyles.largeLabel);
                DrawChildren(_serialized.GetIterator(), null);
            }
            EditorGUIUtility.labelWidth = labelWidth;
            EditorGUIUtility.wideMode = wideMode;

            requestedCurves = _requestedCurves;
            bool changed = _serialized.ApplyModifiedProperties() || _changedByMenu;
            _changedByMenu = false;
            return changed;
        }

        public void Dispose()
        {
            _serialized?.Dispose();
            _serialized = null;
        }

        // `end` = where the parent's children stop; null for the whole object.
        private void DrawChildren(SerializedProperty parent, SerializedProperty end)
        {
            var child = parent.Copy();
            bool enter = true;
            while (child.NextVisible(enter) && (end == null || !SerializedProperty.EqualContents(child, end)))
            {
                enter = false;
                if (child.propertyPath != "m_Script") Draw(child.Copy());
            }
        }

        private void Draw(SerializedProperty property)
        {
            if (WrapperCurves.IsCurve(property)) return;

            bool isList = property.isArray && property.propertyType == SerializedPropertyType.Generic;
            if (isList && (property.arrayElementType.StartsWith("managedReference") || property.arrayElementType == nameof(CurveSequencePart)))
                DrawList(property);
            else if (!isList && WrapperCurves.HoldsCurves(property))
                DrawGroup(property);
            else
                EditorGUILayout.PropertyField(property, true);
        }

        private void DrawGroup(SerializedProperty group)
        {
            Rect line = EditorGUILayout.GetControlRect();
            DrawCurvesButton(ref line, group);
            group.isExpanded = EditorGUI.Foldout(line, group.isExpanded, new GUIContent(group.displayName, group.tooltip), true);
            if (!group.isExpanded) return;
            using (new EditorGUI.IndentLevelScope()) DrawChildren(group, group.GetEndProperty());
        }

        private void DrawList(SerializedProperty list)
        {
            Rect header = EditorGUILayout.GetControlRect();
            var add = new Rect(header.xMax - MenuButtonWidth, header.y, MenuButtonWidth, header.height);
            header.xMax = add.x;
            EditorGUI.LabelField(header, list.displayName, EditorStyles.boldLabel);
            bool addClicked = GUI.Button(add, EditorGUIUtility.IconContent("Toolbar Plus"), EditorStyles.iconButton);

            for (int i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    Rect line = EditorGUILayout.GetControlRect();
                    var menu = new Rect(line.xMax - MenuButtonWidth, line.y, MenuButtonWidth, line.height);
                    line.xMax = menu.x;
                    if (GUI.Button(menu, EditorGUIUtility.IconContent("_Menu"), EditorStyles.iconButton)) ShowElementMenu(list, i);
                    DrawCurvesButton(ref line, element);

                    line.xMin += 12f; // the arrow stays inside the box
                    element.isExpanded = EditorGUI.Foldout(line, element.isExpanded, WrapperCurves.ElementName(element), true, Foldout);
                    if (element.isExpanded)
                    {
                        using (new EditorGUI.IndentLevelScope()) DrawChildren(element, element.GetEndProperty());
                    }
                }
            }

            if (addClicked) Add(list); // last: the elements above were laid out without it
        }

        private void DrawCurvesButton(ref Rect line, SerializedProperty group)
        {
            if (!_offersCurves || !WrapperCurves.HoldsCurves(group)) return;
            var button = new Rect(line.xMax - CurvesButtonWidth, line.y, CurvesButtonWidth - 2f, line.height);
            line.xMax = button.x;
            if (GUI.Button(button, new GUIContent("Curves", "Edit its curves in the panel below."), EditorStyles.miniButton))
                _requestedCurves = group.propertyPath;
        }

        private void Add(SerializedProperty list)
        {
            if (!list.arrayElementType.StartsWith("managedReference"))
            {
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).isExpanded = true;
                return;
            }

            var serialized = list.serializedObject;
            string path = list.propertyPath;
            ReferencePickerMenu.Show(typeof(AnimationWrapperModule), null, module => Change(serialized, path, changed =>
            {
                changed.arraySize++; // repeats the last element's reference until it gets its own
                var element = changed.GetArrayElementAtIndex(changed.arraySize - 1);
                element.managedReferenceValue = module;
                element.isExpanded = true;
            }));
        }

        private void ShowElementMenu(SerializedProperty list, int index)
        {
            var serialized = list.serializedObject;
            string path = list.propertyPath;
            var menu = new GenericMenu();
            AddItem("Move Up", index > 0, changed => changed.MoveArrayElement(index, index - 1));
            AddItem("Move Down", index < list.arraySize - 1, changed => changed.MoveArrayElement(index, index + 1));
            menu.AddSeparator("");
            AddItem("Remove", true, changed => changed.DeleteArrayElementAtIndex(index));
            menu.ShowAsContext();

            void AddItem(string label, bool enabled, Action<SerializedProperty> change)
            {
                if (enabled) menu.AddItem(new GUIContent(label), false, () => Change(serialized, path, change));
                else menu.AddDisabledItem(new GUIContent(label));
            }
        }

        // From a menu: outside OnGUI (which reports it next time), and the window may have moved on to another wrapper since.
        private void Change(SerializedObject serialized, string path, Action<SerializedProperty> change)
        {
            if (serialized == null || !serialized.targetObject) return;
            serialized.Update();
            change(serialized.FindProperty(path));
            serialized.ApplyModifiedProperties();
            _changedByMenu = true;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        private void DrawSplitter(Rect bar)
        {
            EditorGUI.DrawRect(bar, new Color(0.1f, 0.1f, 0.1f));
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.ResizeHorizontal);

            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && bar.Contains(e.mousePosition):
                    GUIUtility.hotControl = id;
                    _dragOffset = _area.width + e.mousePosition.x;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    _width = Mathf.Max(MinWidth, _dragOffset - e.mousePosition.x);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }
    }
}
