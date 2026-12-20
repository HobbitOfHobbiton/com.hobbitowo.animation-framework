using System.Runtime.CompilerServices;
using Hobbitowo.Animation.Curves;
using Hobbitowo.Animation.Targets;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>Procedural position/rotation offsets on targets (bones, camera, prop, hand IK) from curves over the wrapper's progress.</summary>
    [System.Serializable]
    public class CurveAnimationModule : AnimationWrapperModule
    {
        [SerializeField] private CurveSequencePart[] _curveSequences;

        // Resolved targets per character: the module is shared by everyone playing its wrapper.
        private readonly ConditionalWeakTable<PlayableRunnerContext, IAnimationTarget[]> _targets = new();

        public override void Begin(PlayableRunnerContext context) => _targets.AddOrUpdate(context, Resolve(context));

        public override void Sample(PlayableRunnerContext context, float progress)
        {
            if (_curveSequences == null) return;

            if (!_targets.TryGetValue(context, out var targets) || targets.Length != _curveSequences.Length)
            {
                targets = Resolve(context);
                _targets.AddOrUpdate(context, targets);
            }

            for (int i = 0; i < _curveSequences.Length; i++)
                _curveSequences[i]?.Evaluate(targets[i], progress);
        }

        /// <summary>Takes the offsets back: a wrapper ending early would leave its last ones on the camera or the item.</summary>
        public override void End(PlayableRunnerContext context)
        {
            if (!_targets.TryGetValue(context, out var targets)) return;
            foreach (var target in targets) target?.ApplyOffset(Vector3.zero, Quaternion.identity);
            _targets.Remove(context);
        }

        private IAnimationTarget[] Resolve(PlayableRunnerContext context)
        {
            var targets = new IAnimationTarget[_curveSequences?.Length ?? 0];
            for (int i = 0; i < targets.Length; i++)
                targets[i] = _curveSequences[i]?.ResolveTarget(context);
            return targets;
        }
    }

    [System.Serializable]
    public class CurveSequencePart
    {
        [SerializeField] private AnimationTarget _target;
        [SerializeField] private HumanBodyBones _bone = HumanBodyBones.Head;
        [SerializeField] private Curve3D _positionCurve;
        [SerializeField] private Curve3D _rotationCurve;
        [SerializeField, Range(-1.0f, 1.0f)] private float _phaseOffset;

        public void Evaluate(IAnimationTarget target, float timer)
        {
            if (target == null) return;

            float time = timer + _phaseOffset;
            target.ApplyOffset(_positionCurve.Evaluate(time), Quaternion.Euler(_rotationCurve.Evaluate(time)));
        }

        public IAnimationTarget ResolveTarget(PlayableRunnerContext context)
        {
            if (_target == AnimationTarget.Bone)
            {
                var boneTransform = context.Animator ? context.Animator.GetBoneTransform(_bone) : null;
                return boneTransform ? new TransformOffsetTarget(boneTransform) : null;
            }

            return context.TryGetTarget(_target, out var target) ? target : null;
        }
    }
}
