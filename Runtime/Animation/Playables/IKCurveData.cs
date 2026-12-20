using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    [System.Serializable]
    public class IKCurveData
    {
        [field: SerializeField] public bool Enabled { get; private set; }
        [field: SerializeField] public AnimationCurve LeftHandWeightCurve { get; private set; }
            = new(new Keyframe(0, 1), new Keyframe(0.5f, 0), new Keyframe(1, 1));
        [field: SerializeField] public AnimationCurve RightHandWeightCurve { get; private set; }
            = new(new Keyframe(0, 1), new Keyframe(0.5f, 0), new Keyframe(1, 1));
    }
}
