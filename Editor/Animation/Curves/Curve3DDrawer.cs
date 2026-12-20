using Hobbitowo.Animation.Curves;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor
{
    [CustomPropertyDrawer(typeof(Curve3D))]
    public class Curve3DDrawer : PropertyDrawer
    {
        private static readonly string[] AxisFieldNames = { "_xCurve", "_yCurve", "_zCurve" };
        private static readonly string[] AxisLabels = { "X", "Y", "Z" };

        private static readonly Color[] AxisColors =
        {
            new Color(0.85f, 0.25f, 0.25f),
            new Color(0.35f, 0.75f, 0.35f),
            new Color(0.30f, 0.55f, 0.95f)
        };

        private const float PreviewHeight = 80f;
        private const float RowSpacing = 2f;
        private const float StripeWidth = 3f;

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
                DrawCombinedPreview(previewRect, property);
                y = previewRect.yMax + RowSpacing * 2f;

                for (int i = 0; i < AxisFieldNames.Length; i++)
                {
                    SerializedProperty axisProp = property.FindPropertyRelative(AxisFieldNames[i]);
                    float axisHeight = EditorGUI.GetPropertyHeight(axisProp, true);
                    Rect axisRect = new Rect(position.x, y, position.width, axisHeight);

                    EditorGUI.DrawRect(new Rect(position.x, axisRect.y, StripeWidth, EditorGUIUtility.singleLineHeight), AxisColors[i]);
                    EditorGUI.PropertyField(axisRect, axisProp, new GUIContent(AxisLabels[i]), true);

                    y = axisRect.yMax + RowSpacing;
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

            for (int i = 0; i < AxisFieldNames.Length; i++)
            {
                SerializedProperty axisProp = property.FindPropertyRelative(AxisFieldNames[i]);
                height += EditorGUI.GetPropertyHeight(axisProp, true) + RowSpacing;
            }

            return height;
        }

        // ── Combined preview ────────────────────────────────────────────────

        private static void DrawCombinedPreview(Rect rect, SerializedProperty property)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            LoopingCurvePreview.DrawBackground(rect);

            var samples = new float[AxisFieldNames.Length][];
            for (int i = 0; i < AxisFieldNames.Length; i++)
            {
                SerializedProperty axisProp = property.FindPropertyRelative(AxisFieldNames[i]);
                bool enabled = axisProp.FindPropertyRelative("_enabled").boolValue;
                AnimationCurve curve = axisProp.FindPropertyRelative("_curve").animationCurveValue;
                float phaseOffset = axisProp.FindPropertyRelative("_phaseOffset").floatValue;
                float curveMultiplier = axisProp.FindPropertyRelative("_curveMultiplier").floatValue;
                float cycleMultiplier = axisProp.FindPropertyRelative("_cycleMultiplier").floatValue;

                samples[i] = LoopingCurvePreview.Sample(curve, enabled, phaseOffset, curveMultiplier, cycleMultiplier);
            }

            LoopingCurvePreview.ComputeRange(samples, out float minY, out float maxY);
            LoopingCurvePreview.DrawZeroLine(rect, minY, maxY);

            for (int i = 0; i < samples.Length; i++)
                LoopingCurvePreview.DrawLine(rect, samples[i], minY, maxY, AxisColors[i]);
        }
    }
}
