using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.WeightedMasks.Samples
{
    /// <summary>
    /// Plays a base clip (locomotion) with an overlay clip (an upper-body action) on a humanoid through its own
    /// PlayableGraph, mixed one of four ways. The sample scene puts one character per way side by side. Edit the mask asset or
    /// <see cref="overlayWeight"/> in Play mode to see it live. Takes the Animator over while enabled.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class WeightedMaskComparison : MonoBehaviour
    {
        public enum Mode
        {
            /// <summary>The weighted mixer with <see cref="mask"/> (the Upper Body Ramp preset when none is assigned).</summary>
            Weighted,
            /// <summary>The weighted mixer with the Upper Body preset (everything above the hips at 1): matches Unity's mask.</summary>
            Binary,
            /// <summary>Unity's own AnimationLayerMixerPlayable with <see cref="unityMask"/>: the reference.</summary>
            UnityAvatarMask,
            /// <summary>The base clip alone.</summary>
            BaseOnly,
        }

        [SerializeField] private AnimationClip baseClip;
        [SerializeField] private AnimationClip overlayClip;
        [SerializeField] private Mode mode = Mode.Weighted;
        [SerializeField, Range(0, 1)] private float overlayWeight = 1f;
        [SerializeField, Tooltip("For Weighted (and as the base of Binary's copy).")] private WeightedAvatarMask mask;
        [SerializeField, Tooltip("For UnityAvatarMask: an upper-body humanoid mask.")] private AvatarMask unityMask;

        private PlayableGraph _graph;
        private HumanoidMaskMixer _mixer;
        private WeightedAvatarMask _runtimeMask;
        private AnimationLayerMixerPlayable _layerMixer;
        private Mode _builtMode;
        private WeightedAvatarMask _builtMask;

        public Mode CurrentMode => mode;

        private void OnEnable() => Build();
        private void OnDisable() => Teardown();

        private void Update()
        {
            _mixer?.SyncMask(); // picks up edits to the mask asset
            if (_mixer != null) _mixer.OverlayWeight = overlayWeight;
            else if (_layerMixer.IsValid()) _layerMixer.SetInputWeight(1, overlayWeight);
        }

        private void OnValidate()
        {
            if (!Application.isPlaying || !_graph.IsValid()) return;
            if (_builtMode == mode && _builtMask == mask) return;
            Teardown();
            Build();
        }

        private void OnGUI()
        {
            var camera = Camera.main;
            if (!camera) return;
            Vector3 screen = camera.WorldToScreenPoint(transform.position + Vector3.up * 2.05f);
            if (screen.z <= 0f) return;
            var rect = new Rect(screen.x - 80f, Screen.height - screen.y - 12f, 160f, 24f);
            GUI.Label(rect, Label(mode), new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter });
        }

        private static string Label(Mode mode) => mode switch
        {
            Mode.Weighted => "Weighted mask",
            Mode.Binary => "Weighted, upper body preset",
            Mode.UnityAvatarMask => "Unity AvatarMask",
            _ => "Base clip only",
        };

        private void Build()
        {
            if (!baseClip || !overlayClip)
            {
                Debug.LogWarning($"[{nameof(WeightedMaskComparison)}] {name}: assign both clips.", this);
                return;
            }

            var animator = GetComponent<Animator>();
            _graph = PlayableGraph.Create($"{name}.{nameof(WeightedMaskComparison)}");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(_graph, "Animation", animator);

            var basePose = AnimationClipPlayable.Create(_graph, baseClip);
            var overlay = AnimationClipPlayable.Create(_graph, overlayClip);
            _builtMode = mode;
            _builtMask = mask;

            switch (mode)
            {
                case Mode.Weighted:
                case Mode.Binary:
                    _mixer = HumanoidMaskMixer.Create(_graph, animator, MaskFor(mode));
                    _mixer.ConnectInputs(basePose, overlay, overlayWeight);
                    output.SetSourcePlayable(_mixer.Playable);
                    break;
                case Mode.UnityAvatarMask:
                    _layerMixer = AnimationLayerMixerPlayable.Create(_graph, 2);
                    _graph.Connect(basePose, 0, _layerMixer, 0);
                    _graph.Connect(overlay, 0, _layerMixer, 1);
                    _layerMixer.SetInputWeight(0, 1f);
                    _layerMixer.SetInputWeight(1, overlayWeight);
                    if (unityMask) _layerMixer.SetLayerMaskFromAvatarMask(1, unityMask);
                    else Debug.LogWarning($"[{nameof(WeightedMaskComparison)}] {name}: no Unity mask assigned, so the overlay covers the whole body.", this);
                    output.SetSourcePlayable(_layerMixer);
                    break;
                default:
                    overlay.Destroy();
                    output.SetSourcePlayable(basePose);
                    break;
            }

            _graph.Play();
        }

        // Weighted = the assigned mask; Binary = a copy of it (keeping its transforms) set to the Upper Body preset.
        private WeightedAvatarMask MaskFor(Mode forMode)
        {
            if (forMode == Mode.Weighted && mask) return mask;

            _runtimeMask = mask ? Instantiate(mask) : ScriptableObject.CreateInstance<WeightedAvatarMask>();
            _runtimeMask.hideFlags = HideFlags.DontSave;
            _runtimeMask.ApplyPreset(forMode == Mode.Binary ? WeightedAvatarMask.Preset.UpperBody : WeightedAvatarMask.Preset.UpperBodyRamp);
            return _runtimeMask;
        }

        private void Teardown()
        {
            if (_graph.IsValid()) _graph.Destroy();
            _mixer?.Dispose();
            _mixer = null;
            _layerMixer = default;
            if (_runtimeMask) Destroy(_runtimeMask);
            _runtimeMask = null;
        }
    }
}
