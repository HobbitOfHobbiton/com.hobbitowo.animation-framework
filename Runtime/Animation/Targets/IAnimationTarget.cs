using UnityEngine;

namespace Hobbitowo.Animation.Targets
{
    /// <summary>A pose sink CurveAnimationModule can drive. Implementations decide how the offset composes with whatever else is already moving the target.</summary>
    public interface IAnimationTarget
    {
        void ApplyOffset(Vector3 position, Quaternion rotation);
    }
}