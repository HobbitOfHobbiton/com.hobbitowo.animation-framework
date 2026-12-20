using UnityEngine;

namespace Hobbitowo.Animation.Targets
{
    /// <summary>
    /// Adapts a generic (third-person) animation to the first-person camera: a rigid move of everything the hands animate
    /// — the held item and both hands' animated poses — about the camera. Third-person clips carry the item low and close to
    /// the chest, which from the eye reads as too low and too close. Applied as: <see cref="Rotation"/> about the eye in camera
    /// axes, then <see cref="Offset"/> in camera space.
    /// </summary>
    [System.Serializable]
    public struct HeldPoseCompensation
    {
        [Tooltip("Degrees (Euler) the held pose turns about the eye, in camera axes (x < 0 lifts it, y > 0 swings it right, z rolls). The distance from the eye stays.")]
        public Vector3 Rotation;
        [Tooltip("Metres in camera space (x right, y up, z forward), after the rotation.")]
        public Vector3 Offset;

        public bool IsZero => Rotation == Vector3.zero && Offset == Vector3.zero;

        /// <summary>This compensation scaled toward none by <paramref name="weight"/> (0..1).</summary>
        public HeldPoseCompensation Scaled(float weight) => new()
        {
            Rotation = Rotation * weight,
            Offset = Offset * weight,
        };

        public static HeldPoseCompensation Lerp(in HeldPoseCompensation a, in HeldPoseCompensation b, float t) => new()
        {
            Rotation = Vector3.Lerp(a.Rotation, b.Rotation, t),
            Offset = Vector3.Lerp(a.Offset, b.Offset, t),
        };
    }
}
