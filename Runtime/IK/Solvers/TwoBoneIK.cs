using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Analytic two-bone IK (arm, leg): the tip goes to <see cref="Target"/>, the middle joint bends toward <see cref="Hint"/> or
    /// keeps its animated bend plane — or, in <see cref="TwoBoneBendMode.Natural"/>, toward a direction computed from the body,
    /// the animation and the tip's goal rotation (<see cref="IKMath.TryNaturalHint"/>), the hint then only a reference. Soft
    /// reach eases the chain into full extension, and <see cref="Reach"/> reports how far the goal was missed. Bones in between (twist bones) ride along. Never moves the root, so nothing above the chain is touched.
    /// </summary>
    [AddComponentMenu("Hobbitowo/IK/Two Bone IK")]
    public class TwoBoneIK : IKSolver
    {
        [Header("Bones")]
        [SerializeField] private Transform _root;
        [SerializeField] private Transform _mid;
        [SerializeField] private Transform _tip;

        [Header("Target")]
        [SerializeField] private IKTarget _target = new();
        [SerializeField, Range(0f, 1f)] private float _positionWeight = 1f;
        [SerializeField, Range(0f, 1f)] private float _rotationWeight = 1f;

        [Header("Bend")]
        [SerializeField, Tooltip("Hint: bend toward the hint, or keep the animated bend plane without one. Natural: bend toward a direction computed every solve; the hint only pulls it by Reference Weight.")]
        private TwoBoneBendMode _bendMode = TwoBoneBendMode.Hint;
        [SerializeField, Tooltip("A point the middle joint bends toward (elbow / knee pole). None = keep the animated bend plane. In Natural mode: an authored reference.")]
        private IKTarget _hint = new();
        [SerializeField, Range(0f, 1f), Tooltip("How firmly the bend plane is turned toward the hint (or the computed one).")]
        private float _hintWeight = 1f;

        [Header("Natural Bend")]
        [SerializeField, Tooltip("The body the limb hangs off (chest for arms, pelvis for legs). Natural mode does nothing without it.")]
        private Transform _body;
        [SerializeField, HideInInspector, Tooltip("The body's frame (x right, y up, z forward) in the body bone's local space.")]
        private Quaternion _bodyFrame = Quaternion.identity;
        [SerializeField, Tooltip("Bend direction with nothing else to go by, in the body's frame: x away from its centre line (mirrored per side), y up, z forward. Arms: down and out.")]
        private Vector3 _naturalDirection = new(0.5f, -1f, -0.2f);
        [SerializeField, Range(0f, 1f), Tooltip("How far the animated bend pulls it.")]
        private float _animationBendWeight = 0.25f;
        [SerializeField, Range(0f, 1f), Tooltip("How far it follows the tip's goal rotation: a twisted wrist swings the elbow round, as the animation relates them.")]
        private float _tipFollow = 0.5f;
        [SerializeField, Range(0f, 1f), Tooltip("How far a set hint pulls the computed bend toward itself (an authored bend goal kept as a reference). 0 = ignored.")]
        private float _referenceWeight;

        [Header("Reach")]
        [SerializeField, Range(0f, 0.25f), Tooltip("Share of the chain's length over which the tip eases into full extension instead of snapping straight. 0 = exact (may pop at full extension).")]
        private float _softness = 0.05f;

        [Header("Stretch")]
        [SerializeField, Range(1f, 1.5f), Tooltip("Most the bones may lengthen (× their length, both by the same factor) so the tip lands on a goal beyond the limb — a first-person cheat for poses no real arm reaches (reloads, low carries). Past it soft reach eases the rest. 1 = never.")]
        private float _maxStretch = 1f;

        private Vector3 _midOriginal, _tipOriginal, _midWritten, _tipWritten;
        private bool _stretched;

        public Transform Root => _root;
        public Transform Mid => _mid;
        public Transform Tip => _tip;
        public IKTarget Target => _target;
        public IKTarget Hint => _hint;

        public float PositionWeight
        {
            get => _positionWeight;
            set => _positionWeight = Mathf.Clamp01(value);
        }

        public float RotationWeight
        {
            get => _rotationWeight;
            set => _rotationWeight = Mathf.Clamp01(value);
        }

        public TwoBoneBendMode BendMode
        {
            get => _bendMode;
            set => _bendMode = value;
        }

        public Transform Body => _body;

        /// <summary>The body for Natural mode, with its frame (x right, y up, z forward) given in world space as it is now.</summary>
        public void SetBody(Transform body, Quaternion worldFrame)
        {
            _body = body;
            _bodyFrame = body ? Quaternion.Inverse(body.rotation) * worldFrame : Quaternion.identity;
        }

        public Vector3 NaturalDirection
        {
            get => _naturalDirection;
            set => _naturalDirection = value;
        }

        public float AnimationBendWeight
        {
            get => _animationBendWeight;
            set => _animationBendWeight = Mathf.Clamp01(value);
        }

        public float TipFollow
        {
            get => _tipFollow;
            set => _tipFollow = Mathf.Clamp01(value);
        }

        public float ReferenceWeight
        {
            get => _referenceWeight;
            set => _referenceWeight = Mathf.Clamp01(value);
        }

        /// <summary>The hint point of the last solve, computed or given; null without one.</summary>
        public Vector3? LastHint { get; private set; }

        public float HintWeight
        {
            get => _hintWeight;
            set => _hintWeight = Mathf.Clamp01(value);
        }

        public float MaxStretch
        {
            get => _maxStretch;
            set => _maxStretch = Mathf.Max(1f, value);
        }

        /// <summary>The last solve's stretch factor (1 = the bones' own lengths).</summary>
        public float Stretch { get; private set; } = 1f;

        public float Softness
        {
            get => _softness;
            set => _softness = Mathf.Clamp01(value);
        }

        /// <summary>The last solve's reach (zero until solved with a target).</summary>
        public IKReach Reach { get; private set; }

        public override bool IsValid => _root && _mid && _tip;

        public void SetBones(Transform root, Transform mid, Transform tip)
        {
            _root = root;
            _mid = mid;
            _tip = tip;
        }

        /// <summary>Takes the limb's bones from a humanoid Animator; false (and nothing changed) when it has none.</summary>
        public bool SetBones(Animator animator, HumanLimb limb)
        {
            if (!IKHumanoid.TryGetLimb(animator, limb, out Transform root, out Transform mid, out Transform tip)) return false;
            SetBones(root, mid, tip);
            return true;
        }

        protected override void OnSolve(float weight)
        {
            RestoreStretch();
            if (!_target.TryGet(out Vector3 targetPosition, out Quaternion targetRotation))
            {
                Reach = default;
                return;
            }

            if (_maxStretch > 1f) ApplyStretch(targetPosition, _positionWeight * weight);

            var chain = new TwoBoneChain
            {
                RootPosition = _root.position,
                MidPosition = _mid.position,
                TipPosition = _tip.position,
                RootRotation = _root.rotation,
                MidRotation = _mid.rotation,
                TipRotation = _tip.rotation,
            };

            bool hasHint = _hint.TryGet(out Vector3 hintPosition, out _);
            if (_bendMode == TwoBoneBendMode.Natural && _body)
            {
                var bend = new NaturalBend
                {
                    BodyPosition = _body.position,
                    BodyRotation = _body.rotation * _bodyFrame,
                    Direction = _naturalDirection,
                    AnimationWeight = _animationBendWeight,
                    TipFollow = _tipFollow,
                    Reference = hintPosition,
                    ReferenceWeight = hasHint ? _referenceWeight : 0f,
                };
                quaternion tipRotation = math.slerp(chain.TipRotation, targetRotation, _rotationWeight * weight);
                hasHint = IKMath.TryNaturalHint(chain, targetPosition, tipRotation, bend, out float3 natural);
                hintPosition = natural;
            }
            LastHint = hasHint ? hintPosition : null;

            var goal = new TwoBoneGoal
            {
                Position = targetPosition,
                Rotation = targetRotation,
                PositionWeight = _positionWeight * weight,
                RotationWeight = _rotationWeight * weight,
                Hint = hintPosition,
                HintWeight = hasHint ? _hintWeight * weight : 0f,
                Softness = _softness,
            };

            Reach = IKMath.SolveTwoBone(ref chain, goal);

            _root.rotation = chain.RootRotation;
            _mid.rotation = chain.MidRotation;
            _tip.rotation = chain.TipRotation;
        }

        protected override void OnSkipped() => RestoreStretch();

        private void OnDisable() => RestoreStretch();

        /// <summary>
        /// Puts back the bone lengths the last solve stretched — unless animation has written those bones since (a humanoid
        /// Animator does every frame), in which case they are already right. Safe to call any number of times; solvers that
        /// measure this limb before it solves (body pull) call it first.
        /// </summary>
        public void RestoreStretch()
        {
            if (!_stretched) return;
            _stretched = false;
            Stretch = 1f;
            if (_mid && _mid.localPosition == _midWritten) _mid.localPosition = _midOriginal;
            if (_tip && _tip.localPosition == _tipWritten) _tip.localPosition = _tipOriginal;
        }

        // Lengthens both bones by the factor that puts the weighted goal at the start of soft reach (capped), so the tip
        // lands on it. Positions are set in world space, so bones in between (twist bones) don't matter.
        private void ApplyStretch(Vector3 targetPosition, float positionWeight)
        {
            Vector3 root = _root.position, mid = _mid.position, tip = _tip.position;
            float length = Vector3.Distance(root, mid) + Vector3.Distance(mid, tip);
            Vector3 goal = Vector3.Lerp(tip, targetPosition, Mathf.Clamp01(positionWeight));
            float factor = IKMath.StretchFactor(Vector3.Distance(root, goal), length, _softness, _maxStretch);
            Stretch = factor;
            if (factor <= 1f + 1e-5f) return;

            _midOriginal = _mid.localPosition;
            _tipOriginal = _tip.localPosition;
            Vector3 stretchedMid = root + (mid - root) * factor;
            _mid.position = stretchedMid;
            _tip.position = stretchedMid + (tip - mid) * factor;
            _midWritten = _mid.localPosition;
            _tipWritten = _tip.localPosition;
            _stretched = true;
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsValid) return;

            Gizmos.color = new Color(0.3f, 0.85f, 1f);
            Gizmos.DrawLine(_root.position, _mid.position);
            Gizmos.DrawLine(_mid.position, _tip.position);

            if (_target.TryGet(out Vector3 target, out _))
            {
                Gizmos.color = Reach.Shortfall > 0.001f ? new Color(1f, 0.45f, 0.2f) : new Color(1f, 0.85f, 0.2f);
                Gizmos.DrawWireSphere(target, 0.025f);
                Gizmos.DrawLine(_tip.position, target);
            }

            if (_bendMode == TwoBoneBendMode.Natural && _hint.TryGet(out Vector3 reference, out _))
            {
                Gizmos.color = new Color(0.6f, 0.35f, 0.6f);
                Gizmos.DrawWireSphere(reference, 0.015f); // the authored reference
            }

            Vector3? hint = Application.isPlaying ? LastHint : _bendMode == TwoBoneBendMode.Hint && _hint.TryGet(out Vector3 h, out _) ? h : null;
            if (hint.HasValue)
            {
                Gizmos.color = new Color(1f, 0.35f, 0.9f);
                Gizmos.DrawWireSphere(hint.Value, 0.02f);
                Gizmos.DrawLine(_mid.position, hint.Value);
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Bones From Humanoid/Left Arm")] private void SetupLeftArm() => SetupFromHumanoid(HumanLimb.LeftArm);
        [ContextMenu("Bones From Humanoid/Right Arm")] private void SetupRightArm() => SetupFromHumanoid(HumanLimb.RightArm);
        [ContextMenu("Bones From Humanoid/Left Leg")] private void SetupLeftLeg() => SetupFromHumanoid(HumanLimb.LeftLeg);
        [ContextMenu("Bones From Humanoid/Right Leg")] private void SetupRightLeg() => SetupFromHumanoid(HumanLimb.RightLeg);

        private void SetupFromHumanoid(HumanLimb limb)
        {
            var animator = GetComponentInParent<Animator>(true);
            UnityEditor.Undo.RecordObject(this, "Two Bone IK Bones From Humanoid");
            if (!SetBones(animator, limb))
            {
                Debug.LogWarning($"{name}: no humanoid Animator above this object with a {limb}.", this);
                return;
            }
            SetupNaturalBody(animator, limb);
            UnityEditor.EditorUtility.SetDirty(this);
        }

        [ContextMenu("Natural Bend/Body From Humanoid")]
        private void SetupNaturalBodyFromHumanoid()
        {
            var animator = GetComponentInParent<Animator>(true);
            if (!animator || !animator.isHuman)
            {
                Debug.LogWarning($"{name}: no humanoid Animator above this object.", this);
                return;
            }
            UnityEditor.Undo.RecordObject(this, "Two Bone IK Natural Body");
            bool leg = _root == animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg) || _root == animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            SetupNaturalBody(animator, leg ? HumanLimb.LeftLeg : HumanLimb.LeftArm);
            UnityEditor.EditorUtility.SetDirty(this);
        }

        // Arms hang off the upper chest (else chest), legs off the hips; the frame is the character's, taken from the pose now.
        private void SetupNaturalBody(Animator animator, HumanLimb limb)
        {
            bool leg = limb is HumanLimb.LeftLeg or HumanLimb.RightLeg;
            Transform body = leg
                ? animator.GetBoneTransform(HumanBodyBones.Hips)
                : animator.GetBoneTransform(HumanBodyBones.UpperChest) ? animator.GetBoneTransform(HumanBodyBones.UpperChest) : animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!body) return;
            SetBody(body, animator.transform.rotation);
            _naturalDirection = leg ? new Vector3(0.15f, 0f, 1f) : new Vector3(0.5f, -1f, -0.2f);
        }
#endif
    }
}
