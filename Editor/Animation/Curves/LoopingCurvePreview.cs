using Hobbitowo.Animation.Curves;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor
{
    /// <summary>Shared preview sampling/drawing for LoopingCurve(s) property drawers.</summary>
    internal static class LoopingCurvePreview
    {
        public const int Samples = 64;

        private static readonly Color BackgroundColor = new Color(0.12f, 0.12f, 0.12f, 1f);
        private static readonly Color ZeroLineColor = new Color(1f, 1f, 1f, 0.15f);

        public static float[] Sample(AnimationCurve curve, bool enabled, float phaseOffset, float curveMultiplier, float cycleMultiplier)
        {
            var samples = new float[Samples];
            for (int s = 0; s < Samples; s++)
            {
                float t = s / (float)(Samples - 1);
                samples[s] = Evaluate(curve, enabled, t, phaseOffset, curveMultiplier, cycleMultiplier);
            }
            return samples;
        }

        /// <summary>What <see cref="LoopingCurve.Evaluate"/> gives for these settings.</summary>
        public static float Evaluate(AnimationCurve curve, bool enabled, float timer, float phaseOffset, float curveMultiplier, float cycleMultiplier)
        {
            if (!enabled || curve == null || curve.length == 0)
                return 0f;

            float phase = LoopingCurve.WrapPhase(timer * cycleMultiplier + phaseOffset);
            return curve.Evaluate(phase) * curveMultiplier;
        }

        public static void ComputeRange(float[] samples, out float minY, out float maxY)
        {
            ComputeRange(new[] { samples }, out minY, out maxY);
        }

        public static void ComputeRange(float[][] samplesPerSeries, out float minY, out float maxY)
        {
            minY = -1f;
            maxY = 1f;
            bool hasSamples = false;

            foreach (var series in samplesPerSeries)
            {
                foreach (float value in series)
                {
                    if (!hasSamples)
                    {
                        minY = maxY = value;
                        hasSamples = true;
                    }
                    else
                    {
                        minY = Mathf.Min(minY, value);
                        maxY = Mathf.Max(maxY, value);
                    }
                }
            }

            if (!hasSamples)
                return;

            if (Mathf.Approximately(minY, maxY))
            {
                minY -= 1f;
                maxY += 1f;
            }

            float pad = (maxY - minY) * 0.1f;
            minY -= pad;
            maxY += pad;
        }

        public static void DrawBackground(Rect rect)
        {
            EditorGUI.DrawRect(rect, BackgroundColor);
        }

        public static void DrawZeroLine(Rect rect, float minY, float maxY)
        {
            Handles.color = ZeroLineColor;
            float zeroY = rect.y + rect.height * (1f - Mathf.InverseLerp(minY, maxY, 0f));
            Handles.DrawLine(new Vector3(rect.x, zeroY), new Vector3(rect.xMax, zeroY));
        }

        public static void DrawLine(Rect rect, float[] samples, float minY, float maxY, Color color)
        {
            var points = new Vector3[samples.Length];
            for (int s = 0; s < samples.Length; s++)
            {
                float t = s / (float)(samples.Length - 1);
                float px = rect.x + t * rect.width;
                float py = rect.y + rect.height * (1f - Mathf.InverseLerp(minY, maxY, samples[s]));
                points[s] = new Vector3(px, py);
            }

            Handles.color = color;
            Handles.DrawAAPolyLine(2f, points);
        }
    }
}