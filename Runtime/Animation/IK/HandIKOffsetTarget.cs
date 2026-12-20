using Hobbitowo.Animation.Targets;
using UnityEngine;

namespace Hobbitowo.Animation.IK
{
    /// <summary>Lets <c>CurveAnimationModule</c> drive one hand's offset from its grip (the LeftHandIK / RightHandIK animation targets).</summary>
    public class HandIKOffsetTarget : IAnimationTarget
    {
        private readonly IHandsIK _ik;
        private readonly HandSide _side;

        public HandIKOffsetTarget(IHandsIK ik, HandSide side)
        {
            _ik = ik;
            _side = side;
        }

        public void ApplyOffset(Vector3 position, Quaternion rotation) => _ik.SetHandOffset(_side, position, rotation);
    }
}
