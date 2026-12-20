using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Hobbitowo.Animation.Playables;
using Hobbitowo.Animation.Preview;
using UnityEngine;

namespace Hobbitowo.Animation.Samples
{
    /// <summary>
    /// A character on a <see cref="PlayableRunner"/>: a locomotion controller underneath, one-shots played and awaited over
    /// it, a pose held on the pose layer and a second controller faded in as an override. Drive it from the buttons in Play
    /// mode, or open its prefab in <b>Window &gt; Hobbitowo &gt; Animation &gt; Animation Preview</b> to scrub any wrapper.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class PlayableRunnerSample : MonoBehaviour, IAnimationPreviewRig
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed");

        [Header("Runner")]
        [SerializeField] private PlayableSequencerSettings sequencerSettings;
        [SerializeField, Tooltip("Plays underneath everything: idle, walk, jog and sprint blended by the Speed parameter.")]
        private RuntimeAnimatorController locomotion;
        [SerializeField, Tooltip("Faded in over the locomotion as a controller override. It reads the same Speed parameter, which the runner sets on both.")]
        private RuntimeAnimatorController crouch;
        [SerializeField, Min(0f)] private float crouchBlend = 0.3f;

        [Header("One-shots")]
        [SerializeField] private AnimationWrapper interact;
        [SerializeField] private AnimationWrapper pickUp;
        [SerializeField, Tooltip("Upper body only (its wrapper's mask), so it plays over walking.")] private AnimationWrapper jab;
        [SerializeField, Tooltip("Upper body only (its wrapper's mask), so it plays over walking.")] private AnimationWrapper cross;
        [SerializeField] private AnimationWrapper hit;
        [SerializeField, Tooltip("Ends on Hold: it keeps its last moment until stopped.")] private AnimationWrapper death;

        [Header("Pose layer")]
        [SerializeField, Tooltip("Held under the one-shots, upper body only (its wrapper's mask).")] private AnimationWrapper swordPose;

        [Header("Input")]
        [SerializeField, Range(0f, 6f), Tooltip("Metres per second the locomotion blends to (in place).")] private float speed;

        private Animator _animator;
        private PlayableRunner _runner;
        private bool _crouching;
        private bool _holdingSword;
        private string _status = "Ready";

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _runner = new PlayableRunner(CreateContext(destroyCancellationToken));
        }

        private void Update()
        {
            _runner.SetFloat(SpeedId, speed);
            _runner.UpdateGraph(Time.deltaTime);
        }

        private void OnDestroy() => _runner?.Destroy();

        private PlayableRunnerContext CreateContext(CancellationToken ownerToken) => new()
        {
            Name = name,
            Animator = _animator,
            DefaultController = locomotion,
            SequencerSettings = sequencerSettings,
            OwnerToken = ownerToken,
        };

        #region Actions
        /// <summary>Plays <paramref name="wrapper"/> and reports when its run ends: awaiting a one-shot is the point of the runner.</summary>
        public async UniTask Play(AnimationWrapper wrapper)
        {
            _status = $"Playing {wrapper.name}";
            await _runner.PlayAnimation(wrapper);
            // The await also ends when the character is destroyed (the owner token): check before touching it.
            if (this) _status = $"{wrapper.name} ended";
        }

        /// <summary>Two one-shots in a row: the second starts when the first's run ends, crossfading out of it.</summary>
        public async UniTask Combo()
        {
            await Play(jab);
            if (this) await Play(cross);
        }

        public void ToggleCrouch()
        {
            _crouching = !_crouching;
            if (_crouching) _runner.PlayBottomOverride(crouch, crouchBlend).Forget();
            else _runner.StopBottomOverride(crouchBlend).Forget();
        }

        public void ToggleSword()
        {
            _holdingSword = !_holdingSword;
            if (_holdingSword) _runner.PlayPoseLayer(swordPose);
            else _runner.StopPoseLayer();
        }

        /// <summary>Blends out whatever one-shot plays or holds (getting up after <see cref="death"/>).</summary>
        public void StopOneShots()
        {
            _runner.StopQueuedAnimations().Forget();
            _status = "Stopped";
        }

        public float Speed
        {
            get => speed;
            set => speed = Mathf.Clamp(value, 0f, 6f);
        }
        #endregion

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10f, 10f, 240f, Screen.height - 20f), GUI.skin.box);
            GUILayout.Label($"Speed {speed:0.0} m/s");
            Speed = GUILayout.HorizontalSlider(speed, 0f, 6f);
            GUILayout.Space(8f);
            if (GUILayout.Button(_crouching ? "Stand up (override out)" : "Crouch (override in)")) ToggleCrouch();
            if (GUILayout.Button(_holdingSword ? "Lower sword (pose layer off)" : "Hold sword (pose layer)")) ToggleSword();
            GUILayout.Space(8f);
            if (GUILayout.Button("Interact")) Play(interact).Forget();
            if (GUILayout.Button("Pick up")) Play(pickUp).Forget();
            if (GUILayout.Button("Jab")) Play(jab).Forget();
            if (GUILayout.Button("Jab, then cross (awaited)")) Combo().Forget();
            if (GUILayout.Button("Hit")) Play(hit).Forget();
            if (GUILayout.Button("Die (holds)")) Play(death).Forget();
            if (GUILayout.Button("Stop one-shots")) StopOneShots();
            GUILayout.Space(8f);
            GUILayout.Label(_status);
            GUILayout.EndArea();
        }

        #region Animation Preview
        PlayableRunner IAnimationPreviewRig.BeginPreview(CancellationToken token)
        {
            _animator = GetComponent<Animator>();
            _runner = new PlayableRunner(CreateContext(token));
            return _runner;
        }

        void IAnimationPreviewRig.EndPreview()
        {
            _runner?.Destroy();
            _runner = null;
        }

        void IAnimationPreviewRig.SetPreviewProp(GameObject prop, List<AnimationPreviewClip> animations) { }

        IReadOnlyList<string> IAnimationPreviewRig.PropPoses => Array.Empty<string>();

        void IAnimationPreviewRig.EvaluatePreview(in AnimationPreviewFrame frame) => _runner?.UpdateGraph(frame.DeltaTime);

        Camera IAnimationPreviewRig.FirstPersonCamera => null;
        #endregion
    }
}
