using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Moves the body toward goals its limbs can't comfortably reach — predictably: no iterations, no springs fighting a solver.
    /// Put it before the limbs (<see cref="TwoBoneIK"/>) in the rig. Each limb whose goal lies beyond
    /// <see cref="ComfortReach"/> × its length asks for the excess along its own direction, × its pull; the requests add up (so
    /// opposite pulls cancel), are scaled per axis in <see cref="Space"/>, smoothed, then spent: first a capped
    /// <see cref="Lean"/> rotation that carries the limbs' roots that way, then a capped <see cref="Translate"/> move for the
    /// rest. Whatever is left the limbs absorb (soft reach). Works from the animated pose every frame: the bones it moves must be
    /// animated, or the offsets pile up.
    /// </summary>
    [AddComponentMenu("Hobbitowo/IK/Body Pull IK")]
    public class BodyPullIK : IKSolver
    {
        [Serializable]
        public class Limb
        {
            [SerializeField] private TwoBoneIK _solver;
            [SerializeField, Range(0f, 1f)] private float _pull = 1f;

            public Limb() { }

            public Limb(TwoBoneIK solver, float pull = 1f)
            {
                _solver = solver;
                _pull = pull;
            }

            public TwoBoneIK Solver => _solver;

            public float Pull
            {
                get => _pull;
                set => _pull = Mathf.Clamp01(value);
            }
        }

        [SerializeField, Tooltip("Limbs whose goals pull the body; their solvers come after this one.")]
        private List<Limb> _limbs = new();
        [SerializeField, Range(0.5f, 1f), Tooltip("Share of a limb's length it may use before it starts pulling.")]
        private float _comfortReach = 0.9f;
        [SerializeField, Tooltip("Frame for Axis Scale (the character's root). Empty = world.")]
        private Transform _space;
        [SerializeField, Tooltip("How much of the pull is allowed along each axis of Space (e.g. y 0.3 = hardly up or down).")]
        private Vector3 _axisScale = Vector3.one;

        [Header("Lean")]
        [SerializeField, Tooltip("Turned about itself to carry the limbs' roots toward the pull (spine / chest). Optional.")]
        private Transform _lean;
        [SerializeField, Range(0f, 1f), Tooltip("Share of the pull the lean tries to take.")]
        private float _leanShare = 0.5f;
        [SerializeField, Range(0f, 45f)] private float _maxLeanAngle = 12f;

        [Header("Translate")]
        [SerializeField, Tooltip("Moved by what the lean left (hips). Optional.")]
        private Transform _translate;
        [SerializeField, Range(0f, 1f)] private float _translateShare = 1f;
        [SerializeField, Min(0f), Tooltip("World units; approached softly, never passed.")]
        private float _maxTranslation = 0.1f;

        [Header("Smoothing")]
        [SerializeField, Min(0f), Tooltip("Seconds to cover ~63 % of a change in the pull. 0 = none.")]
        private float _smoothTime = 0.1f;

        private float3 _pull;
        private bool _hasPull;

        public List<Limb> Limbs => _limbs;

        public float ComfortReach
        {
            get => _comfortReach;
            set => _comfortReach = Mathf.Clamp(value, 0.5f, 1f);
        }

        public Transform Space
        {
            get => _space;
            set => _space = value;
        }

        public Vector3 AxisScale
        {
            get => _axisScale;
            set => _axisScale = value;
        }

        public Transform Lean
        {
            get => _lean;
            set => _lean = value;
        }

        public float LeanShare
        {
            get => _leanShare;
            set => _leanShare = Mathf.Clamp01(value);
        }

        public float MaxLeanAngle
        {
            get => _maxLeanAngle;
            set => _maxLeanAngle = Mathf.Clamp(value, 0f, 90f);
        }

        public Transform Translate
        {
            get => _translate;
            set => _translate = value;
        }

        public float TranslateShare
        {
            get => _translateShare;
            set => _translateShare = Mathf.Clamp01(value);
        }

        public float MaxTranslation
        {
            get => _maxTranslation;
            set => _maxTranslation = Mathf.Max(0f, value);
        }

        public float SmoothTime
        {
            get => _smoothTime;
            set => _smoothTime = Mathf.Max(0f, value);
        }

        /// <summary>The (smoothed, weighted) pull of the last solve.</summary>
        public Vector3 Pull => _pull;
        /// <summary>How far <see cref="Translate"/> was moved in the last solve.</summary>
        public Vector3 Translation { get; private set; }
        /// <summary>How far <see cref="Lean"/> was turned in the last solve, in degrees.</summary>
        public float LeanAngle { get; private set; }

        public override bool IsValid => _lean || _translate;

        /// <summary>Drops the smoothing state: the next solve applies its pull at once (teleports, respawns).</summary>
        public void ResetSmoothing() => _hasPull = false;

        protected override void OnSolve(float weight)
        {
            float3 pull = MeasurePull(out float3 rootCentre, out int roots) * weight;
            _pull = _hasPull ? IKMath.Damp(_pull, pull, _smoothTime, DeltaTime) : pull;
            _hasPull = true;

            float3 remaining = _pull;
            LeanAngle = 0f;
            Translation = Vector3.zero;

            if (_lean && _leanShare > 0f && roots > 0)
            {
                float3 pivot = _lean.position;
                float3 arm = rootCentre - pivot;
                if (math.lengthsq(arm) > IKMath.Epsilon)
                {
                    quaternion turn = IKMath.FromTo(arm, arm + remaining * _leanShare);
                    turn = IKMath.ClampRotation(turn, math.radians(_maxLeanAngle));
                    _lean.rotation = math.mul(turn, _lean.rotation);
                    remaining -= math.rotate(turn, arm) - arm;
                    LeanAngle = math.degrees(IKMath.RotationAngle(turn));
                }
            }

            if (_translate && _translateShare > 0f)
            {
                float3 move = remaining * _translateShare;
                float length = math.length(move);
                if (length > IKMath.Epsilon)
                {
                    float capped = IKMath.SoftReach(length, _maxTranslation, 0.5f * _maxTranslation);
                    move *= capped / length;
                    _translate.position += (Vector3)move;
                    Translation = move;
                }
            }
        }

        // Σ over limbs of (excess past comfortable reach) along the limb's direction × its pull, then scaled per axis.
        private float3 MeasurePull(out float3 rootCentre, out int roots)
        {
            float3 pull = float3.zero;
            rootCentre = float3.zero;
            roots = 0;

            foreach (Limb limb in _limbs)
            {
                TwoBoneIK solver = limb?.Solver;
                if (!solver || !solver.IsActive || !solver.IsValid || limb.Pull <= 0f) continue;
                if (!solver.Target.TryGet(out Vector3 goal, out _)) continue;

                solver.RestoreStretch(); // measure the limb's own length, not last frame's stretch
                float3 root = solver.Root.position;
                float3 mid = solver.Mid.position;
                float3 tip = solver.Tip.position;
                float3 weightedGoal = math.lerp(tip, goal, solver.PositionWeight * solver.Weight);
                float maxReach = math.distance(root, mid) + math.distance(mid, tip);

                rootCentre += root;
                roots++;

                float3 toGoal = weightedGoal - root;
                float distance = math.length(toGoal);
                float excess = distance - _comfortReach * maxReach;
                if (excess > 0f && distance > IKMath.Epsilon) pull += toGoal / distance * excess * limb.Pull;
            }

            if (roots > 0) rootCentre /= roots;

            if (_space)
            {
                quaternion rotation = _space.rotation;
                float3 local = math.rotate(math.inverse(rotation), pull) * (float3)_axisScale;
                return math.rotate(rotation, local);
            }
            return pull * (float3)_axisScale;
        }

        private void OnDrawGizmosSelected()
        {
            Transform body = _translate ? _translate : _lean;
            if (!body) return;

            Gizmos.color = new Color(1f, 0.45f, 0.2f);
            Gizmos.DrawLine(body.position, body.position + Pull);
            if (_translate && _maxTranslation > 0f)
            {
                Gizmos.color = new Color(1f, 0.45f, 0.2f, 0.35f);
                Gizmos.DrawWireSphere(_translate.position - Translation, _maxTranslation);
            }
        }
    }
}
