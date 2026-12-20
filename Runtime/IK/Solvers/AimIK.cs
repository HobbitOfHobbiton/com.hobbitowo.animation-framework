using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Turns a bone chain (spine → chest → …) so <see cref="Aim"/>'s axis points at <see cref="Target"/>: each bone takes its
    /// weighted share within its own angle limit, the last weighted bone closes the gap, and a pole keeps the pointer upright.
    /// The pointer is any transform under the last bone — a gun's muzzle, a hand, the head. See <see cref="IKMath.SolveAim"/>.
    /// </summary>
    [AddComponentMenu("Hobbitowo/IK/Aim IK")]
    public class AimIK : IKSolver
    {
        [SerializeField, Tooltip("Root first; each bone must be a descendant of the one before.")]
        private List<IKBone> _bones = new();

        [Header("Pointer")]
        [SerializeField, Tooltip("What should point at the target: the last bone or anything under it. Empty = the last bone.")]
        private Transform _aim;
        [SerializeField, Tooltip("The pointer's aim axis, in its own local space.")]
        private Vector3 _axis = Vector3.forward;

        [Header("Target")]
        [SerializeField] private IKTarget _target = new();
        [SerializeField, Range(0f, 180f), Tooltip("The weight fades out while the angle between the animated aim and the target grows from Fade Start to Fade End (degrees). 180/180 = never.")]
        private float _fadeStart = 180f;
        [SerializeField, Range(0f, 180f)] private float _fadeEnd = 180f;

        [Header("Pole")]
        [SerializeField, Tooltip("A point the pointer's Pole Axis rolls toward, about the aim (keeps it upright).")]
        private IKTarget _pole = new();
        [SerializeField, Tooltip("In the pointer's local space.")]
        private Vector3 _poleAxis = Vector3.up;
        [SerializeField, Range(0f, 1f)] private float _poleWeight = 1f;

        [Header("Solver")]
        [SerializeField, Range(1, 5), Tooltip("Passes over the chain; 2–3 converge with an offset pointer or limits.")]
        private int _iterations = 2;

        private readonly IKChainBuffer _buffer = new();

        public List<IKBone> Bones => _bones;
        public IKTarget Target => _target;
        public IKTarget Pole => _pole;

        public Transform Aim
        {
            get => _aim;
            set => _aim = value;
        }

        public Vector3 Axis
        {
            get => _axis;
            set => _axis = value;
        }

        public Vector3 PoleAxis
        {
            get => _poleAxis;
            set => _poleAxis = value;
        }

        public float PoleWeight
        {
            get => _poleWeight;
            set => _poleWeight = Mathf.Clamp01(value);
        }

        public int Iterations
        {
            get => _iterations;
            set => _iterations = Mathf.Clamp(value, 1, 10);
        }

        /// <summary>Fade angles in degrees; see <see cref="AimGoal.FadeStart"/>.</summary>
        public void SetFade(float start, float end)
        {
            _fadeStart = Mathf.Clamp(start, 0f, 180f);
            _fadeEnd = Mathf.Clamp(end, 0f, 180f);
        }

        /// <summary>The last solve's outcome.</summary>
        public AimResult Result { get; private set; }

        public override bool IsValid => IKChainBuffer.IsValid(_bones);

        private Transform Pointer => _aim ? _aim : _bones[_bones.Count - 1].Transform;

        protected override void OnSolve(float weight)
        {
            if (!_target.TryGet(out Vector3 target, out _))
            {
                Result = default;
                return;
            }

            _buffer.Read(_bones);
            Transform last = _bones[_bones.Count - 1].Transform;
            Transform pointer = Pointer;
            quaternion toLast = Quaternion.Inverse(last.rotation);

            bool hasPole = _pole.TryGet(out Vector3 pole, out _);
            var goal = new AimGoal
            {
                Target = target,
                Weight = weight,
                LocalAxis = math.rotate(toLast, pointer.rotation * _axis.normalized),
                LocalOffset = math.rotate(toLast, pointer.position - last.position),
                Pole = pole,
                PoleWeight = hasPole ? _poleWeight : 0f,
                LocalPoleAxis = math.rotate(toLast, pointer.rotation * _poleAxis.normalized),
                Iterations = _iterations,
                FadeStart = math.radians(_fadeStart),
                FadeEnd = math.radians(_fadeEnd),
            };

            Result = _buffer.Solve(goal);
            _buffer.Write(_bones);
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsValid) return;

            Gizmos.color = new Color(0.3f, 0.85f, 1f);
            for (int i = 1; i < _bones.Count; i++)
                Gizmos.DrawLine(_bones[i - 1].Transform.position, _bones[i].Transform.position);

            Transform pointer = Pointer;
            Vector3 axis = pointer.rotation * _axis.normalized;
            if (_target.TryGet(out Vector3 target, out _))
            {
                float reach = Vector3.Distance(pointer.position, target);
                Gizmos.color = new Color(1f, 0.85f, 0.2f);
                Gizmos.DrawLine(pointer.position, pointer.position + axis * reach);
                Gizmos.DrawWireSphere(target, 0.03f);
            }
            else
            {
                Gizmos.color = new Color(1f, 0.85f, 0.2f);
                Gizmos.DrawLine(pointer.position, pointer.position + axis * 0.5f);
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Bones From Humanoid/Spine")]
        private void SetupSpine()
        {
            var animator = GetComponentInParent<Animator>(true);
            if (!animator || !animator.isHuman)
            {
                Debug.LogWarning($"{name}: no humanoid Animator above this object.", this);
                return;
            }

            UnityEditor.Undo.RecordObject(this, "Aim IK Bones From Humanoid");
            _bones.Clear();
            AddBone(animator, HumanBodyBones.Spine, 0.3f, 30f);
            AddBone(animator, HumanBodyBones.Chest, 0.3f, 30f);
            AddBone(animator, HumanBodyBones.UpperChest, 0.4f, 35f);
            UnityEditor.EditorUtility.SetDirty(this);
        }

        private void AddBone(Animator animator, HumanBodyBones bone, float weight, float maxAngle)
        {
            Transform t = animator.GetBoneTransform(bone);
            if (t) _bones.Add(new IKBone(t, weight, maxAngle));
        }
#endif
    }
}
