using Hobbitowo.Animation.Curves;
using Hobbitowo.Animation.Targets;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    [System.Serializable]
    public class ItemSpaceCurveData
    {
        [field: SerializeField] public bool Enabled { get; private set; }
        [field: SerializeField, Tooltip("Hand lead over the run: 0 = the item in camera space, 1 = in the animated holding hand.")]
        public AnimationCurve MainToOverrideSpaceCurve { get; private set; }
            = new(new Keyframe(0, 0), new Keyframe(0.5f, 1), new Keyframe(1, 0));
        [field: SerializeField, Tooltip("First-person fit of this clip, base layer: turns the held item and the animated hands about the eye and offsets them in camera space (third-person clips carry the item too low and too close). The whole compensation is weighted by the space curve.")]
        public HeldPoseCompensation Compensation { get; private set; }
        [field: SerializeField, Tooltip("First-person fit, second layer: a camera-space offset (metres; x right, y up, z forward) over the run's progress (0..1 = one cycle), added to the base offset.")]
        public Curve3D CompensationOffsetCurves { get; private set; }
        [field: SerializeField, Tooltip("First-person fit, second layer: degrees (Euler, camera axes, about the eye) over the run's progress (0..1 = one cycle), added to the base rotation.")]
        public Curve3D CompensationRotationCurves { get; private set; }

        /// <summary>The compensation at <paramref name="progress"/>: the base layer plus the curves' offset and rotation (unweighted).</summary>
        public HeldPoseCompensation EvaluateCompensation(float progress)
        {
            var compensation = Compensation;
            if (CompensationOffsetCurves != null) compensation.Offset += CompensationOffsetCurves.Evaluate(progress);
            if (CompensationRotationCurves != null) compensation.Rotation += CompensationRotationCurves.Evaluate(progress);
            return compensation;
        }

        [field: SerializeField] public HeldPoseAsset OverrideTransformPose { get; private set; }
        [field: SerializeField] public AnimationCurve DefaultToOverrideProfileCurve { get; private set; }
            = new(new Keyframe(0, 0), new Keyframe(0.1f, 1.0f), new Keyframe(0.9f, 1.0f), new Keyframe(1, 0));
    }
}
