using UnityEngine;

namespace Hobbitowo.Animation.IK
{
    /// <summary>Where one hand holds an item: the hand goes to <see cref="Target"/> (and takes its rotation); the elbow bends toward <see cref="BendGoal"/> if set.</summary>
    [System.Serializable]
    public struct HandGrip
    {
        [SerializeField] private Transform target;
        [SerializeField, Tooltip("Optional: the point the elbow bends toward.")] private Transform bendGoal;

        public Transform Target => target;
        public Transform BendGoal => bendGoal;
        public bool IsSet => target;
    }

    /// <summary>A held item's grips, one per hand; a hand without a target isn't held by IK.</summary>
    [System.Serializable]
    public class HandGrips
    {
        [SerializeField] private HandGrip left;
        [SerializeField] private HandGrip right;

        public HandGrip this[HandSide side] => side == HandSide.Left ? left : right;
        public bool IsEmpty => !left.IsSet && !right.IsSet;
    }
}
