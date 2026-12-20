using System;
using Hobbitowo.Animation.RootMotion;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.Animation.Samples
{
    /// <summary>
    /// Plays root-motion clips (roll, dash, climb) that land on a chosen point, at whatever distance and direction it is:
    /// a <see cref="RootMotionWarp"/> plays the clip's own motion and steers what is missing in over the warp window. Turn
    /// Warp off to see the same clips with plain root motion: they travel their authored distance and miss. Own small graph
    /// (idle and one action, crossfaded); the motion is applied in <c>OnAnimatorMove</c>.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class RootMotionWarpSample : MonoBehaviour
    {
        /// <summary>A clip and how it warps. Plain data, as a game would keep it on its attack or traversal definitions.</summary>
        [Serializable]
        public class Move
        {
            public string label;
            public AnimationClip clip;
            [Range(0f, 1f), Tooltip("The window (normalized clip time) over which the correction is steered in.")] public float warpStart = 0.1f;
            [Range(0f, 1f)] public float warpEnd = 0.6f;
            [Min(0f), Tooltip("Lifts the body along a sine over the window, metres (over an obstacle).")] public float arc;
            [Tooltip("The clip's root motion over its whole length, in the clip's units (humanoid: normalized). Baked in the editor (OnValidate) by RootMotionClip.Displacement: the animator can't tell it in advance.")]
            public Vector3 clipMotion;

            /// <param name="humanScale">The character's <see cref="Animator.humanScale"/>: a humanoid clip's motion is normalized.</param>
            public RootMotionWarpSpan Span(float humanScale) =>
                new(clip ? clip.length : 1f, clipMotion * humanScale, warpStart, warpEnd, 1f, arc);
        }

        [SerializeField] private AnimationClip idle;
        [SerializeField] private Move roll = new() { label = "Roll" };
        [SerializeField] private Move dash = new() { label = "Dash" };
        [SerializeField] private Move climb = new() { label = "Climb" };
        [SerializeField, Tooltip("Ground targets for the roll and the dash.")] private Transform[] markers = Array.Empty<Transform>();
        [SerializeField, Tooltip("Where the climb ends, on top of the box.")] private Transform ledge;
        [SerializeField, Tooltip("Off: the same clips with plain root motion.")] private bool warp = true;
        [SerializeField, Min(0.01f)] private float crossFade = 0.15f;

        private readonly RootMotionWarp _warp = new();
        private Animator _animator;
        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private Move _current;
        private Transform _pendingTarget;
        private bool _warping;
        private float _elapsed, _actionWeight, _actionGoal;
        private Vector3 _home;
        private Quaternion _homeRotation;
        private string _status = "Ready";

        public Move Roll => roll;
        public Move Dash => dash;
        public Move Climb => climb;
        public Transform[] Markers => markers;
        public Transform Ledge => ledge;
        public bool Busy => _current != null;

        public bool Warp
        {
            get => warp;
            set => warp = value;
        }

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _animator.applyRootMotion = true; // OnAnimatorMove below applies it
            _home = transform.position;
            _homeRotation = transform.rotation;

            _graph = PlayableGraph.Create($"{name}.{nameof(RootMotionWarpSample)}");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _mixer = AnimationMixerPlayable.Create(_graph, 2);
            AnimationPlayableOutput.Create(_graph, "Animation", _animator).SetSourcePlayable(_mixer);
            if (idle) _graph.Connect(AnimationClipPlayable.Create(_graph, idle), 0, _mixer, 0);
            _mixer.SetInputWeight(0, 1f);
            _graph.Play();
        }

        private void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        /// <summary>
        /// Plays <paramref name="move"/> toward <paramref name="target"/>; false while another move runs. It starts in the next
        /// <c>Update</c>: called from a coroutine or the GUI (after this frame's Update), the clip would otherwise play its first
        /// frame at weight 0, and its motion that frame would be lost to the warp.
        /// </summary>
        public bool Play(Move move, Transform target)
        {
            if (Busy || move?.clip == null || !target) return false;
            _current = move;
            _pendingTarget = target;
            Target = target.position;
            return true;
        }

        private void Begin(Move move, Vector3 to)
        {
            Vector3 flat = Vector3.ProjectOnPlane(to - transform.position, Vector3.up);
            Quaternion facing = flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat) : transform.rotation;

            _warping = warp;
            if (_warping) _warp.Begin(transform.position, to, facing, move.Span(_animator.humanScale)); // turns to the facing before the window
            else transform.rotation = facing;

            // The action input: a fresh clip playable from its start, crossfaded in over the idle.
            if (_mixer.GetInput(1).IsValid())
            {
                Playable old = _mixer.GetInput(1);
                _graph.Disconnect(_mixer, 1);
                old.Destroy();
            }
            var action = AnimationClipPlayable.Create(_graph, move.clip);
            _graph.Connect(action, 0, _mixer, 1);
            _actionGoal = 1f;
            _elapsed = 0f;
            _status = $"{move.label}{(_warping ? " (warped)" : " (plain root motion)")}";
        }

        /// <summary>Where the last move was sent.</summary>
        public Vector3 Target { get; private set; }

        public void ResetPosition()
        {
            if (Busy) return;
            transform.SetPositionAndRotation(_home, _homeRotation);
            _status = "Ready";
        }

        private void Update()
        {
            if (_pendingTarget)
            {
                Begin(_current, Target);
                _pendingTarget = null;
            }
            _actionWeight = Mathf.MoveTowards(_actionWeight, _actionGoal, Time.deltaTime / crossFade);
            _mixer.SetInputWeight(0, 1f - _actionWeight);
            _mixer.SetInputWeight(1, _actionWeight);
        }

        private void OnAnimatorMove()
        {
            if (_current == null || _pendingTarget) return; // idle (or starting next frame): stays put

            bool finished;
            if (_warping)
            {
                finished = _warp.Step(Time.deltaTime, _animator.deltaPosition, _animator.deltaRotation, _actionWeight, transform.rotation,
                    out Vector3 position, out Quaternion rotation);
                transform.SetPositionAndRotation(position, rotation);
            }
            else
            {
                transform.SetPositionAndRotation(transform.position + _animator.deltaPosition, transform.rotation * _animator.deltaRotation);
                _elapsed += Time.deltaTime;
                finished = _elapsed >= _current.clip.length;
            }

            if (!finished) return;
            _actionGoal = 0f;
            float miss = Vector3.Distance(transform.position, Target);
            _status = $"{_current.label}: landed {miss:0.00} m from the target";
            _current = null;
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10f, 10f, 240f, Screen.height - 20f), GUI.skin.box);
            warp = GUILayout.Toggle(warp, " Warp onto the target");
            GUILayout.Space(8f);
            foreach (Transform marker in markers)
            {
                if (!marker) continue;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button($"{roll.label} to {marker.name}")) Play(roll, marker);
                if (GUILayout.Button($"{dash.label} to {marker.name}")) Play(dash, marker);
                GUILayout.EndHorizontal();
            }
            if (ledge && GUILayout.Button($"{climb.label} onto the box")) Play(climb, ledge);
            GUILayout.Space(8f);
            if (GUILayout.Button("Back to the start")) ResetPosition();
            GUILayout.Space(8f);
            GUILayout.Label(_status);
            GUILayout.EndArea();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            foreach (Move move in new[] { roll, dash, climb })
                if (move?.clip) move.clipMotion = RootMotionClip.Displacement(move.clip, 1f);
        }
#endif
    }
}
