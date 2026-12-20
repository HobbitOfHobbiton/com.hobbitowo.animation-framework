using Hobbitowo.Animation.Curves;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor
{
    [CustomPropertyDrawer(typeof(LoopingCurve))]
    public class LoopingCurveDrawer : PropertyDrawer
    {
        private static readonly Color PreviewColor = new Color(0.95f, 0.65f, 0.15f);

        private static readonly string[] FieldNames =
        {
            "_enabled", "_curve", "_phaseOffset", "_curveMultiplier", "_cycleMultiplier"
        };

        private const float PreviewHeight = 50f;
        private const float RowSpacing = 2f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            Rect foldoutRect = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            property.isExpanded = EditorGUI.Foldout(foldoutRect, property.isExpanded, label, true);

            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;
                float y = foldoutRect.yMax + RowSpacing;

                Rect previewRect = new Rect(position.x, y, position.width, PreviewHeight);
                DrawPreview(previewRect, property);
                y = previewRect.yMax + RowSpacing * 2f;

                foreach (string fieldName in FieldNames)
                {
                    SerializedProperty fieldProp = property.FindPropertyRelative(fieldName);
                    float fieldHeight = EditorGUI.GetPropertyHeight(fieldProp, true);
                    Rect fieldRect = new Rect(position.x, y, position.width, fieldHeight);
                    EditorGUI.PropertyField(fieldRect, fieldProp, true);
                    y = fieldRect.yMax + RowSpacing;
                }

                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded)
                return height;

            height += RowSpacing + PreviewHeight + RowSpacing * 2f;

            foreach (string fieldName in FieldNames)
            {
                SerializedProperty fieldProp = property.FindPropertyRelative(fieldName);
                height += EditorGUI.GetPropertyHeight(fieldProp, true) + RowSpacing;
            }

            return height;
        }

        // ── Preview ──────────────────────────────────────────────────────────

        private static void DrawPreview(Rect rect, SerializedProperty property)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            LoopingCurvePreview.DrawBackground(rect);

            bool enabled = property.FindPropertyRelative("_enabled").boolValue;
            AnimationCurve curve = property.FindPropertyRelative("_curve").animationCurveValue;
            float phaseOffset = property.FindPropertyRelative("_phaseOffset").floatValue;
            float curveMultiplier = property.FindPropertyRelative("_curveMultiplier").floatValue;
            float cycleMultiplier = property.FindPropertyRelative("_cycleMultiplier").floatValue;

            float[] samples = LoopingCurvePreview.Sample(curve, enabled, phaseOffset, curveMultiplier, cycleMultiplier);
            LoopingCurvePreview.ComputeRange(samples, out float minY, out float maxY);

            LoopingCurvePreview.DrawZeroLine(rect, minY, maxY);
            LoopingCurvePreview.DrawLine(rect, samples, minY, maxY, PreviewColor);
        }
    }
}