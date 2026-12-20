using UnityEngine;

namespace Hobbitowo.Animation.Targets
{
    /// <summary>Adapts a plain Transform into an IAnimationTarget by offsetting from the local pose it had when resolved. Only safe for transforms nothing else rewrites later in the frame - a rig bone driven solely by the Animator/PlayableGraph evaluation. Targets owned by another component that recomputes its own pose (camera, held item) must feed that component's dynamic-offset slot instead - see CameraOffsetTarget / InteractiveItemOffsetTarget.</summary>
    public class TransformOffsetTarget : IAnimationTarget
    {
        private readonly Transform _transform;
        private readonly Vector3 _basePosition;
        private readonly Quaternion _baseRotation;

        public TransformOffsetTarget(Transform transform)
        {
            _transform = transform;
            _basePosition = transform.localPosition;
            _baseRotation = transform.localRotation;
        }

        public void ApplyOffset(Vector3 position, Quaternion rotation)
        {
            _transform.localPosition = _basePosition + position;
            _transform.localRotation = _baseRotation * rotation;
        }
    }
}
