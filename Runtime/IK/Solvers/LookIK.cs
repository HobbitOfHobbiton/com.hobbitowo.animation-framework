using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Looks at <see cref="Target"/>: the spine → neck → head chain turns the head's look axis onto it (each bone its weighted share
    /// within its limit, from between the eyes when there are eyes), the eyes then turn on their own within theirs. The weight
    /// fades out as the target goes round behind (<see cref="SetFade"/>) so the head never wrenches round or flips sides, and
    /// <see cref="UprightWeight"/> can roll the head level. Same solve as <see cref="AimIK"/>, with the head as the pointer.
    /// </summary>
    [AddComponentMenu("Hobbitowo/IK/Look IK")]
    public class LookIK : IKSolver
    {
        [SerializeField, Tooltip("Root first, the head last; each bone must be a descendant of the one before.")]
        private List<IKBone> _bones = new();
        [SerializeField, Tooltip("The head's look axis in its local space.")]
        private Vector3 _headForward = Vector3.forward;
        [SerializeField, Tooltip("The head's up axis in its local space (for Upright Weight).")]
        private Vector3 _headUp = Vector3.up;

        [Header("Target")]
        [SerializeField] private IKTarget _target = new();
        [SerializeField, Range(0f, 180f), Tooltip("Degrees between the animated look and the target where the weight starts fading…")]
        private float _fadeStart = 90f;
        [SerializeField, Range(0f, 180f), Tooltip("…and where it is gone.")]
        private float _fadeEnd = 150f;
        [SerializeField, Range(0f, 1f), Tooltip("Rolls the head about the look axis so its up faces the world's up.")]
        private float _uprightWeight;

        [Header("Eyes")]
        [SerializeField] private List<IKEye> _eyes = new();

        [Header("Solver")]
        [SerializeField, Range(1, 5)] private int _iterations = 2;

        private readonly IKChainBuffer _buffer = new();

        public List<IKBone> Bones => _bones;
        public List<IKEye> Eyes => _eyes;
        public IKTarget Target => _target;

        public Vector3 HeadForward
        {
            get => _headForward;
            set => _headForward = value;
        }

        public Vector3 HeadUp
        {
            get => _headUp;
            set => _headUp = value;
        }

        public float UprightWeight
        {
            get => _uprightWeight;
            set => _uprightWeight = Mathf.Clamp01(value);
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

        /// <summary>The last solve's head outcome (the weight includes the fade).</summary>
        public AimResult Result { get; private set; }

        public override bool IsValid => IKChainBuffer.IsValid(_bones);

        private Transform Head => _bones[_bones.Count - 1].Transform;

        protected override void OnSolve(float weight)
        {
            if (!_target.TryGet(out Vector3 target, out _))
            {
                Result = default;
                return;
            }

            Transform head = Head;
            _buffer.Read(_bones);
            var goal = new AimGoal
            {
                Target = target,
                Weight = weight,
                LocalAxis = math.normalizesafe((float3)_headForward, new float3(0f, 0f, 1f)),
                LocalOffset = math.rotate(math.inverse(head.rotation), EyeCentre(head) - head.position),
                Pole = (float3)head.position + new float3(0f, 1000f, 0f), // far above: its direction is world up
                PoleWeight = _uprightWeight,
                LocalPoleAxis = math.normalizesafe((float3)_headUp, new float3(0f, 1f, 0f)),
                Iterations = _iterations,
                FadeStart = math.radians(_fadeStart),
                FadeEnd = math.radians(_fadeEnd),
            };

            Result = _buffer.Solve(goal);
            _buffer.Write(_bones);

            if (Result.Weight > 0f) SolveEyes(target, Result.Weight);
        }

        // Between the eyes, else the head itself: where the look ray starts.
        private Vector3 EyeCentre(Transform head)
        {
            int count = 0;
            Vector3 sum = Vector3.zero;
            foreach (IKEye eye in _eyes)
            {
                if (eye == null || !eye.Transform) continue;
                sum += eye.Transform.position;
                count++;
            }
            return count > 0 ? sum / count : head.position;
        }

        private void SolveEyes(Vector3 target, float weight)
        {
            foreach (IKEye eye in _eyes)
            {
                if (eye == null || !eye.Transform || eye.Weight <= 0f) continue;

                Transform t = eye.Transform;
                Vector3 axis = t.rotation * eye.Axis.normalized;
                quaternion turn = IKMath.FromTo(axis, target - t.position);
                turn = math.slerp(quaternion.identity, turn, eye.Weight * weight);
                turn = IKMath.ClampRotation(turn, math.radians(eye.MaxAngle));
                t.rotation = math.mul(turn, t.rotation);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsValid) return;

            Transform head = Head;
            Vector3 origin = EyeCentre(head);
            Vector3 forward = head.rotation * _headForward.normalized;
            Gizmos.color = new Color(0.3f, 0.85f, 1f);
            for (int i = 1; i < _bones.Count; i++)
                Gizmos.DrawLine(_bones[i - 1].Transform.position, _bones[i].Transform.position);

            Gizmos.color = new Color(1f, 0.85f, 0.2f);
            Gizmos.DrawLine(origin, origin + forward * 0.5f);
            if (_target.TryGet(out Vector3 target, out _))
            {
                Gizmos.color = Result.Weight < 1f ? new Color(1f, 0.45f, 0.2f) : new Color(1f, 0.85f, 0.2f);
                Gizmos.DrawLine(origin, target);
                Gizmos.DrawWireSphere(target, 0.03f);
            }
        }

        /// <summary>
        /// Spine to head of a humanoid, the head's axes and the eyes, taken from the character's current pose: call it while the
        /// character stands in its bind pose (in the editor, or in Awake before animation has run). False (and nothing changed)
        /// when the Animator isn't humanoid.
        /// </summary>
        public bool SetupFromHumanoid(Animator animator)
        {
            if (!animator || !animator.isHuman) return false;

            _bones.Clear();
            AddBone(animator, HumanBodyBones.Spine, 0.1f, 10f);
            AddBone(animator, HumanBodyBones.Chest, 0.1f, 10f);
            AddBone(animator, HumanBodyBones.UpperChest, 0.15f, 15f);
            AddBone(animator, HumanBodyBones.Neck, 0.25f, 30f);
            AddBone(animator, HumanBodyBones.Head, 0.4f, 40f);

            // Axes from the character's own forward/up in the current (bind) pose.
            Transform root = animator.transform;
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head)
            {
                _headForward = Quaternion.Inverse(head.rotation) * root.forward;
                _headUp = Quaternion.Inverse(head.rotation) * root.up;
            }

            _eyes.Clear();
            foreach (HumanBodyBones bone in new[] { HumanBodyBones.LeftEye, HumanBodyBones.RightEye })
            {
                Transform eye = animator.GetBoneTransform(bone);
                if (eye) _eyes.Add(new IKEye(eye, Quaternion.Inverse(eye.rotation) * root.forward));
            }
            return true;
        }

        private void AddBone(Animator animator, HumanBodyBones bone, float weight, float maxAngle)
        {
            Transform t = animator.GetBoneTransform(bone);
            if (t) _bones.Add(new IKBone(t, weight, maxAngle));
        }

#if UNITY_EDITOR
        [ContextMenu("Setup From Humanoid")]
        private void SetupFromHumanoidMenu()
        {
            var animator = GetComponentInParent<Animator>(true);
            UnityEditor.Undo.RecordObject(this, "Look IK From Humanoid");
            if (!SetupFromHumanoid(animator))
            {
                Debug.LogWarning($"{name}: no humanoid Animator above this object.", this);
                return;
            }
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif
    }
}
