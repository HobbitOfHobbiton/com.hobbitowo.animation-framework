using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Plants the feet on uneven ground (the grounder). Under each foot a ray finds the ground within ±<see cref="MaxStep"/> of
    /// the character's root plane; its height above that plane becomes the foot's offset (the animated lift is kept), the
    /// pelvis drops by the lowest offset so the lower foot can reach (it rises only by <see cref="PelvisLiftWeight"/>), and every
    /// foot is aligned to its ground normal within <see cref="MaxFootAngle"/>. It sets its legs' targets and solves them itself,
    /// after the pelvis — don't list the legs in a rig too. Offsets are bounded by <see cref="MaxStep"/> and smoothed; a
    /// <see cref="FootRadius"/> casts a sphere instead of a ray, so mesh facets and cracks don't jolt the feet. Set the weight
    /// to 0 while airborne.
    /// </summary>
    [AddComponentMenu("Hobbitowo/IK/Foot Placement IK")]
    public class FootPlacementIK : IKSolver
    {
        private const float RayPadding = 0.05f;
        private const int MaxHits = 8;

        [Serializable]
        public class Foot
        {
            [SerializeField] private TwoBoneIK _leg;

            [NonSerialized] public float Offset;
            [NonSerialized] public float3 Normal;
            [NonSerialized] public bool Grounded;
            [NonSerialized] internal bool HasState;

            public Foot() { }
            public Foot(TwoBoneIK leg) => _leg = leg;

            public TwoBoneIK Leg => _leg;
        }

        [SerializeField, Tooltip("The character's root: its position is the ground plane the animation stands on, its up is up.")]
        private Transform _root;
        [SerializeField, Tooltip("Lowered (or raised) by the lowest foot's offset. Optional.")]
        private Transform _pelvis;
        [SerializeField] private List<Foot> _feet = new();

        [Header("Ground")]
        [SerializeField] private LayerMask _groundLayers = Physics.DefaultRaycastLayers;
        [SerializeField, Min(0.01f), Tooltip("How far above or below the root plane ground is looked for and followed, in world units.")]
        private float _maxStep = 0.4f;
        [SerializeField, Min(0f), Tooltip("0 = one ray under each foot. Above 0 a sphere of this radius is cast instead: the foot rests on the ground around it, so small bumps and mesh facets don't jolt it.")]
        private float _footRadius;

        [Header("Feet")]
        [SerializeField, Range(0f, 1f)] private float _footRotationWeight = 1f;
        [SerializeField, Range(0f, 60f)] private float _maxFootAngle = 30f;

        [Header("Pelvis")]
        [SerializeField, Range(0f, 1f), Tooltip("How far the pelvis follows the lowest foot down.")]
        private float _pelvisWeight = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("How far it may rise when every foot is above the root plane. 0 = it only lowers (the character's root already stands on the ground).")]
        private float _pelvisLiftWeight;

        [Header("Smoothing")]
        [SerializeField, Min(0f), Tooltip("Seconds for the pelvis to cover ~63 % of a change. 0 = none.")]
        private float _pelvisSmoothTime = 0.1f;
        [SerializeField, Min(0f), Tooltip("The same for each foot's ground height and normal.")]
        private float _footSmoothTime = 0.05f;

        private readonly RaycastHit[] _hits = new RaycastHit[MaxHits];
        private Vector3[] _tips = Array.Empty<Vector3>();
        private Quaternion[] _tipRotations = Array.Empty<Quaternion>();
        private float _pelvisOffset;
        private bool _hasPelvis;

        public List<Foot> Feet => _feet;

        public Transform Root
        {
            get => _root;
            set => _root = value;
        }

        public Transform Pelvis
        {
            get => _pelvis;
            set => _pelvis = value;
        }

        public LayerMask GroundLayers
        {
            get => _groundLayers;
            set => _groundLayers = value;
        }

        public float MaxStep
        {
            get => _maxStep;
            set => _maxStep = Mathf.Max(0.01f, value);
        }

        public float FootRadius
        {
            get => _footRadius;
            set => _footRadius = Mathf.Max(0f, value);
        }

        public float FootRotationWeight
        {
            get => _footRotationWeight;
            set => _footRotationWeight = Mathf.Clamp01(value);
        }

        public float MaxFootAngle
        {
            get => _maxFootAngle;
            set => _maxFootAngle = Mathf.Clamp(value, 0f, 90f);
        }

        public float PelvisWeight
        {
            get => _pelvisWeight;
            set => _pelvisWeight = Mathf.Clamp01(value);
        }

        public float PelvisLiftWeight
        {
            get => _pelvisLiftWeight;
            set => _pelvisLiftWeight = Mathf.Clamp01(value);
        }

        public void SetSmoothing(float pelvis, float feet)
        {
            _pelvisSmoothTime = Mathf.Max(0f, pelvis);
            _footSmoothTime = Mathf.Max(0f, feet);
        }

        /// <summary>The pelvis offset of the last solve along the root's up (before the weight).</summary>
        public float PelvisOffset => _pelvisOffset;

        public override bool IsValid => _root && _feet.Count > 0;

        /// <summary>Drops the smoothing state: the next solve snaps to the ground (teleports, respawns, landing).</summary>
        public void ResetSmoothing()
        {
            _hasPelvis = false;
            foreach (Foot foot in _feet)
                if (foot != null) foot.HasState = false;
        }

        protected override void OnSolve(float weight)
        {
            float dt = DeltaTime;
            Vector3 up = _root.up;
            Vector3 rootPosition = _root.position;

            if (_tips.Length < _feet.Count)
            {
                _tips = new Vector3[_feet.Count];
                _tipRotations = new Quaternion[_feet.Count];
            }

            float lowest = float.MaxValue;
            for (int i = 0; i < _feet.Count; i++)
            {
                Foot foot = _feet[i];
                if (!IsUsable(foot)) continue;

                foot.Leg.Tip.GetPositionAndRotation(out _tips[i], out _tipRotations[i]);
                Vector3 onPlane = _tips[i] - up * Vector3.Dot(_tips[i] - rootPosition, up);
                foot.Grounded = CastGround(onPlane + up * (_maxStep + RayPadding), -up, 2f * _maxStep + RayPadding, out float height, out Vector3 hitNormal);

                float offset = foot.Grounded ? Mathf.Clamp(height - Vector3.Dot(rootPosition, up), -_maxStep, _maxStep) : 0f;
                float3 normal = foot.Grounded ? (float3)hitNormal : (float3)up;
                if (foot.HasState)
                {
                    foot.Offset = IKMath.Damp(foot.Offset, offset, _footSmoothTime, dt);
                    foot.Normal = math.normalizesafe(IKMath.Damp(foot.Normal, normal, _footSmoothTime, dt), normal);
                }
                else
                {
                    foot.Offset = offset;
                    foot.Normal = normal;
                    foot.HasState = true;
                }

                lowest = Mathf.Min(lowest, foot.Offset);
            }

            if (lowest == float.MaxValue) return;

            float pelvisTarget = lowest * (lowest > 0f ? _pelvisLiftWeight : _pelvisWeight);
            _pelvisOffset = _hasPelvis ? IKMath.Damp(_pelvisOffset, pelvisTarget, _pelvisSmoothTime, dt) : pelvisTarget;
            _hasPelvis = true;
            if (_pelvis) _pelvis.position += up * (_pelvisOffset * weight);

            float maxFootAngle = math.radians(_maxFootAngle);
            for (int i = 0; i < _feet.Count; i++)
            {
                Foot foot = _feet[i];
                if (!IsUsable(foot)) continue;

                quaternion align = IKMath.ClampRotation(IKMath.FromTo(up, foot.Normal), maxFootAngle);
                align = math.slerp(quaternion.identity, align, _footRotationWeight * weight);

                foot.Leg.Target.Set(_tips[i] + up * (foot.Offset * weight), math.mul(align, _tipRotations[i]));
                foot.Leg.Solve(1f, dt);
            }
        }

        public override void GetOwnedSolvers(List<IKSolver> owned)
        {
            foreach (Foot foot in _feet)
                if (foot != null && foot.Leg) owned.Add(foot.Leg);
        }

        private static bool IsUsable(Foot foot) => foot != null && foot.Leg && foot.Leg.IsValid;

        // The nearest hit on the ground layers that isn't part of this character (and isn't a trigger): its height along
        // -direction (a sphere's: the bottom of the sphere where it stopped) and normal.
        private bool CastGround(Vector3 origin, Vector3 direction, float distance, out float height, out Vector3 normal)
        {
            bool sphere = _footRadius > 0f;
            int count = sphere
                ? Physics.SphereCastNonAlloc(origin, _footRadius, direction, _hits, distance, _groundLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(origin, direction, _hits, distance, _groundLayers, QueryTriggerInteraction.Ignore);

            height = 0f;
            normal = -direction;
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                // A sphere that starts inside something reports distance 0 and no point: not ground under the foot.
                if (hit.distance >= nearest || (sphere && hit.distance <= 0f) || hit.transform.IsChildOf(_root)) continue;
                nearest = hit.distance;
                normal = hit.normal;
            }

            if (nearest == float.MaxValue) return false;
            height = -Vector3.Dot(origin + direction * nearest, direction) - _footRadius;
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsValid) return;

            Vector3 up = _root.up;
            foreach (Foot foot in _feet)
            {
                if (!IsUsable(foot)) continue;
                Vector3 tip = foot.Leg.Tip.position;
                Vector3 onPlane = tip - up * Vector3.Dot(tip - _root.position, up);
                Gizmos.color = foot.Grounded ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.45f, 0.2f);
                Gizmos.DrawLine(onPlane + up * _maxStep, onPlane - up * _maxStep);
                if (foot.HasState) Gizmos.DrawRay(onPlane + up * foot.Offset, (Vector3)foot.Normal * 0.15f);
            }
        }

        /// <summary>
        /// The character's root, its hips as the pelvis, and the two legs: <paramref name="leftLeg"/> and <paramref name="rightLeg"/>
        /// get their bones from the humanoid. The legs are solved by this solver only, so leave them out of the rig. False (and
        /// nothing changed) when the Animator isn't humanoid.
        /// </summary>
        public bool SetupFromHumanoid(Animator animator, TwoBoneIK leftLeg, TwoBoneIK rightLeg)
        {
            if (!animator || !animator.isHuman || !leftLeg || !rightLeg) return false;

            leftLeg.SetBones(animator, HumanLimb.LeftLeg);
            rightLeg.SetBones(animator, HumanLimb.RightLeg);
            _root = animator.transform;
            _pelvis = animator.GetBoneTransform(HumanBodyBones.Hips);
            _feet.Clear();
            _feet.Add(new Foot(leftLeg));
            _feet.Add(new Foot(rightLeg));
            return true;
        }

#if UNITY_EDITOR
        [ContextMenu("Setup From Humanoid")]
        private void SetupFromHumanoidMenu()
        {
            var animator = GetComponentInParent<Animator>(true);
            if (!animator || !animator.isHuman)
            {
                Debug.LogWarning($"{name}: no humanoid Animator above this object.", this);
                return;
            }

            UnityEditor.Undo.RecordObject(this, "Foot Placement From Humanoid");
            SetupFromHumanoid(animator, CreateLeg("Left Leg IK"), CreateLeg("Right Leg IK"));
            UnityEditor.EditorUtility.SetDirty(this);
        }

        private TwoBoneIK CreateLeg(string objectName)
        {
            var go = new GameObject(objectName);
            UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Foot Placement From Humanoid");
            go.transform.SetParent(transform, false);
            return UnityEditor.Undo.AddComponent<TwoBoneIK>(go);
        }
#endif
    }
}
