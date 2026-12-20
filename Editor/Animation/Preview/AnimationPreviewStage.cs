using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using Hobbitowo.Animation.Playables;
using Hobbitowo.Animation.Preview;
using Hobbitowo.IK;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>
    /// The isolated scene behind <see cref="AnimationPreviewWindow"/>: a character prefab (its <see cref="IAnimationPreviewRig"/>
    /// driving it), an optional held prop, a camera rendering into the window, and what plays — either one wrapper attached for
    /// sampling (any moment, exactly) or a trigger timeline (<see cref="SetSequence"/>): wrappers played through the runner's
    /// real sequencer at their times, simulated from the start at a fixed step, so crossfades and cuts are the game's. Prefabs are
    /// instantiated under an inactive parent and every behaviour but the Animator and the IK is switched off before anything
    /// activates, so no game script wakes up — the rig replays what it needs itself.
    /// </summary>
    internal sealed class AnimationPreviewStage : IDisposable
    {
        public enum ViewMode
        {
            FirstPerson,
            ThirdPerson,
        }

        private readonly PreviewRenderUtility _render = new();
        private readonly GameObject _root;
        private readonly GameObject _spawner;
        private readonly CancellationTokenSource _lifetime = new();

        private GameObject _character;
        private GameObject _prop;
        private IAnimationPreviewRig _rig;
        private PlayableRunner _runner;
        private PlayableAnimation _sampled;
        private List<AnimationPreviewTrigger> _sequence;
        private int _nextTrigger;
        private readonly List<SkinnedCopy> _skinned = new();
        private readonly AnimationPreviewFloor _floor;

        // A skinned mesh drawn from a copy baked every render: in Edit mode Unity skins meshes from its own player loop, not
        // when a preview camera renders, so the original would stay in whatever pose it was first skinned in.
        private readonly struct SkinnedCopy
        {
            public readonly SkinnedMeshRenderer Renderer;
            public readonly Mesh Mesh;

            public SkinnedCopy(SkinnedMeshRenderer renderer)
            {
                Renderer = renderer;
                Mesh = new Mesh { name = renderer.name + " (Preview)", hideFlags = HideFlags.HideAndDontSave };
                renderer.forceRenderingOff = true;
            }
        }

        public AnimationWrapper Wrapper { get; private set; }
        public List<AnimationPreviewClip> PropAnimations { get; } = new();
        /// <summary>The poses the character offers for a held prop, as popup options.</summary>
        public GUIContent[] PropPoses { get; private set; } = Array.Empty<GUIContent>();
        public string Error { get; private set; }
        public bool IsReady => _rig != null && _runner != null;
        /// <summary>The grid under the character: a fixed reference for camera motion.</summary>
        public bool ShowFloor
        {
            get => _floor.Visible;
            set => _floor.Visible = value;
        }
        /// <summary>A trigger timeline plays instead of a sampled wrapper.</summary>
        public bool IsSequence => _sequence != null;
        /// <summary>Seconds of the timeline simulated so far.</summary>
        public float SequenceTime { get; private set; }
        /// <summary>The runner's playing voices (timeline mode), oldest first.</summary>
        public IReadOnlyList<PlayableAnimation> Voices => _runner?.Voices;

        public AnimationPreviewStage()
        {
            _root = EditorUtility.CreateGameObjectWithHideFlags("Animation Preview", HideFlags.HideAndDontSave);
            _render.AddSingleGO(_root);
            _spawner = EditorUtility.CreateGameObjectWithHideFlags("Spawner", HideFlags.HideAndDontSave);
            _spawner.SetActive(false);
            _spawner.transform.SetParent(_root.transform, false);
            _floor = new AnimationPreviewFloor(_root.transform);

            Camera camera = _render.camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
            _render.lights[0].intensity = 1.1f;
            _render.lights[0].transform.rotation = Quaternion.Euler(50f, 30f, 0f);
            _render.lights[1].intensity = 0.5f;
            _render.lights[1].transform.rotation = Quaternion.Euler(-20f, 200f, 0f);
            _render.ambientColor = new Color(0.22f, 0.22f, 0.25f);
        }

        public bool LoadCharacter(GameObject prefab)
        {
            UnloadCharacter();
            Error = null;
            if (!prefab) return false;

            GameObject instance = Spawn(prefab);
            _rig = instance.GetComponentInChildren<IAnimationPreviewRig>(true);
            if (_rig == null)
            {
                Error = $"{prefab.name} has no component implementing {nameof(IAnimationPreviewRig)}.";
                Object.DestroyImmediate(instance);
                return false;
            }

            instance.transform.SetParent(_root.transform, false);
            _character = instance;
            CollectSkinned(instance);

            try
            {
                _runner = _rig.BeginPreview(_lifetime.Token);
                PropPoses = _rig.PropPoses.Select(pose => new GUIContent(pose)).ToArray();
            }
            catch (Exception exception)
            {
                Fail(exception);
                UnloadCharacter();
                return false;
            }
            return true;
        }

        /// <summary>Holds an instance of <paramref name="prefab"/> (a held item) through the rig; null = empty hands.</summary>
        public void SetProp(GameObject prefab)
        {
            PropAnimations.Clear();
            if (_rig != null) _rig.SetPreviewProp(null, PropAnimations);
            if (_prop) ReleaseSkinned(_prop);
            if (_prop) Object.DestroyImmediate(_prop);
            _prop = null;
            if (!prefab || _rig == null) return;

            _prop = Spawn(prefab);
            try
            {
                _rig.SetPreviewProp(_prop, PropAnimations);
                CollectSkinned(_prop);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Attaches <paramref name="wrapper"/> for sampling (again, if it is the current one: settings may have changed).</summary>
        public void SetWrapper(AnimationWrapper wrapper)
        {
            _sampled?.EndSampling();
            _sampled = null;
            if (_sequence != null)
            {
                _sequence = null;
                ResetPlayback();
            }
            Wrapper = wrapper;
            if (!wrapper || !wrapper.IsPlayable || _runner == null) return;

            try
            {
                _sampled = _runner.BeginSampling(wrapper);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>
        /// Plays <paramref name="triggers"/> (copied; unplayable ones skipped) instead of a sampled wrapper, from the start;
        /// <see cref="SeekSequence"/> / <see cref="StepSequence"/> move it on.
        /// </summary>
        public void SetSequence(IEnumerable<AnimationPreviewTrigger> triggers)
        {
            SetWrapper(null);
            _sequence = new List<AnimationPreviewTrigger>();
            foreach (var trigger in triggers)
            {
                if (trigger != null && trigger.IsPlayable) _sequence.Add(trigger.Clone());
            }
            _sequence.Sort((a, b) => a.Time.CompareTo(b.Time));
            ResetPlayback();
        }

        /// <summary>
        /// The timeline at <paramref name="time"/>: back to the start (voices cut, controllers restarted, everything settled),
        /// then every trigger and step replayed up to it, silently — the sequencer's state is its whole history, so a timeline
        /// can't start from a pre-roll window.
        /// </summary>
        public void SeekSequence(float time, Vector2 look, int pose)
        {
            if (!IsReady || _sequence == null) return;
            ResetPlayback();
            Rig(AnimationPreviewFrame.Settled(look, pose));

            int steps = Mathf.CeilToInt(time / SimulationStep - 0.001f);
            if (steps <= 0) return;
            float step = time / steps;
            for (int i = 0; i < steps && Error == null; i++)
            {
                var frame = AnimationPreviewFrame.Simulated(step, look, Vector2.zero, pose);
                StepSequence(step, frame, muted: true);
            }
        }

        /// <summary>
        /// One step of <paramref name="deltaTime"/> seconds (0 = the moment again, springs still running with the frame's
        /// smoothing step): triggers due by now start, then the rig frame advances the graph — and the sequencer — by it.
        /// </summary>
        public void StepSequence(float deltaTime, AnimationPreviewFrame frame, bool muted)
        {
            if (!IsReady || _sequence == null || Error != null) return;
            var context = _runner.Context;
            context.MuteEvents = muted;
            try
            {
                while (_nextTrigger < _sequence.Count && _sequence[_nextTrigger].Time <= SequenceTime + 0.0001f)
                {
                    var trigger = _sequence[_nextTrigger++];
                    _runner.PlayAnimation(trigger.Wrapper, trigger.Speed).Forget();
                }
                frame.DeltaTime = deltaTime;
                _rig.EvaluatePreview(frame);
                SequenceTime += deltaTime;
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
            finally
            {
                context.MuteEvents = false;
            }
        }

        private void ResetPlayback()
        {
            SequenceTime = 0f;
            _nextTrigger = 0;
            if (_runner == null) return;
            try
            {
                _runner.ResetPlayback();
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private void Rig(in AnimationPreviewFrame frame)
        {
            try
            {
                _rig.EvaluatePreview(frame);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Seconds of one simulation step (springs, sway, IK smoothing).</summary>
        public const float SimulationStep = 1f / 60f;

        /// <summary>
        /// The moment <paramref name="time"/> with its history: everything settled at <paramref name="preroll"/> seconds before
        /// it (or at the wrapper's start, whichever is later), then simulated in steps of about <see cref="SimulationStep"/> up to
        /// it. With the pre-roll reaching back to 0 this is what playing from the start shows; shorter windows are cheaper and
        /// nearly the same once the springs have had time to settle.
        /// </summary>
        public void Seek(float time, float preroll, bool blend, Vector2 look, int pose)
        {
            float start = Mathf.Max(0f, time - Mathf.Max(0f, preroll));
            Evaluate(start, blend, AnimationPreviewFrame.Settled(look, pose));

            int steps = Mathf.CeilToInt((time - start) / SimulationStep - 0.001f);
            if (steps <= 0) return;
            float step = (time - start) / steps;
            for (int i = 1; i <= steps && Error == null; i++)
                Evaluate(start + step * i, blend, AnimationPreviewFrame.Simulated(step, look, Vector2.zero, pose));
        }

        /// <summary>Fires the wrapper's events between two moments of playing (sounds); see <see cref="PlayableAnimation.FireEvents"/>.</summary>
        public void FireEvents(float fromTime, float toTime)
        {
            if (!IsReady || Error != null) return;
            try
            {
                _sampled?.FireEvents(fromTime, toTime);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>The wrapper at <paramref name="time"/> seconds, then one rig frame.</summary>
        public void Evaluate(float time, bool blend, in AnimationPreviewFrame frame)
        {
            if (!IsReady || Error != null) return;

            try
            {
                _sampled?.Sample(time, blend);
                _rig.EvaluatePreview(frame);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        public Texture Render(Rect rect, ViewMode mode, Vector2 orbit, float distance)
        {
            _render.BeginPreview(rect, GUIStyle.none);
            Camera camera = _render.camera;
            Camera firstPerson = _rig?.FirstPersonCamera;

            if (mode == ViewMode.FirstPerson && firstPerson)
            {
                camera.transform.SetPositionAndRotation(firstPerson.transform.position, firstPerson.transform.rotation);
                camera.fieldOfView = firstPerson.fieldOfView;
                camera.nearClipPlane = firstPerson.nearClipPlane;
                camera.farClipPlane = Mathf.Min(firstPerson.farClipPlane, 200f);
                camera.cullingMask = firstPerson.cullingMask;
            }
            else
            {
                Vector3 pivot = _character ? _character.transform.position + Vector3.up * 1.2f : Vector3.up;
                Quaternion rotation = Quaternion.Euler(orbit.x, orbit.y, 0f);
                camera.transform.SetPositionAndRotation(pivot - rotation * Vector3.forward * distance, rotation);
                camera.fieldOfView = 30f;
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 100f;
                camera.cullingMask = ~0;
            }

            DrawSkinned();
            _render.Render(true, false);
            return _render.EndPreview();
        }

        public void Dispose()
        {
            _lifetime.Cancel();
            UnloadCharacter();
            ReleaseSkinned(null);
            _floor.Dispose();
            if (_root) Object.DestroyImmediate(_root);
            _render.Cleanup();
            _lifetime.Dispose();
        }

        private void UnloadCharacter()
        {
            SetWrapper(null);
            SetProp(null);
            if (_rig != null)
            {
                try
                {
                    _rig.EndPreview();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
            _rig = null;
            _runner = null;
            if (_character) Object.DestroyImmediate(_character);
            _character = null;
            ReleaseSkinned(null);
        }

        private void CollectSkinned(GameObject instance)
        {
            foreach (SkinnedMeshRenderer renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh) _skinned.Add(new SkinnedCopy(renderer));
            }
        }

        // Drops the copies of the renderers under `under` (a prop the item bone holds), or all of them for null.
        private void ReleaseSkinned(GameObject under)
        {
            for (int i = _skinned.Count - 1; i >= 0; i--)
            {
                SkinnedCopy copy = _skinned[i];
                if (under && copy.Renderer && !copy.Renderer.transform.IsChildOf(under.transform)) continue;
                if (copy.Renderer) copy.Renderer.forceRenderingOff = false;
                Object.DestroyImmediate(copy.Mesh);
                _skinned.RemoveAt(i);
            }
        }

        private void DrawSkinned()
        {
            foreach (SkinnedCopy copy in _skinned)
            {
                SkinnedMeshRenderer renderer = copy.Renderer;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

                renderer.BakeMesh(copy.Mesh, true);
                Transform t = renderer.transform;
                Matrix4x4 matrix = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);
                Material[] materials = renderer.sharedMaterials;
                for (int sub = 0; sub < copy.Mesh.subMeshCount && materials.Length > 0; sub++)
                {
                    Material material = materials[Mathf.Min(sub, materials.Length - 1)];
                    if (material) _render.DrawMesh(copy.Mesh, matrix, material, sub);
                }
            }
        }

        // Lands under the inactive spawner, so nothing in it wakes up while its behaviours are switched off.
        private GameObject Spawn(GameObject prefab)
        {
            GameObject instance = Object.Instantiate(prefab, _spawner.transform);
            instance.name = prefab.name;
            instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                child.gameObject.hideFlags = HideFlags.HideAndDontSave;

            foreach (Behaviour behaviour in instance.GetComponentsInChildren<Behaviour>(true))
            {
                if (behaviour is Animator animator)
                {
                    // Visibility culling counts the cameras Unity knows about, not reliably the preview's: a culled Animator
                    // skips writing bones, so only what scripts move (look IK, the item) would update, and IK would pile up
                    // on the stale pose. Nothing moves the character in a preview either: no root motion.
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.applyRootMotion = false;
                    continue;
                }
                if (behaviour is IKSolver or IKRig) continue;
                behaviour.enabled = false;
            }
            return instance;
        }

        private void Fail(Exception exception)
        {
            Error = exception.Message;
            Debug.LogException(exception);
        }
    }
}
