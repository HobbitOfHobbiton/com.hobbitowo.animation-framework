using System.Collections.Generic;
using Hobbitowo.Animation.Playables;
using Hobbitowo.Animation.Preview;
using UnityEditor;
using UnityEngine;

namespace Hobbitowo.Animation.Editor.Preview
{
    /// <summary>
    /// Plays and scrubs an <see cref="AnimationWrapper"/> in Edit mode on a character prefab (one with an
    /// <see cref="IAnimationPreviewRig"/>, e.g. the Player) holding an optional item, with the character's own IK, in first or
    /// third person. Wrappers are sampled (any moment, exactly); springs, sway and IK smoothing are simulated at a fixed step:
    /// playing keeps their history, a jump (scrub, frame step, edit) re-simulates the pre-roll window before the moment, and
    /// Live keeps them running while paused (drag the look: the item sways; change the pose: it springs over).
    /// Sequence mode plays a trigger timeline instead — wrappers started at their times through the runner's real sequencer
    /// (crossfades, cuts, holds as in game), replayed from the start on every jump.
    /// A curve panel at the bottom edits any curve of the wrapper (in Sequence mode: of the selected trigger's) along the
    /// playhead; the inspector on the right has the rest of the wrapper.
    /// </summary>
    public class AnimationPreviewWindow : EditorWindow
    {
        private const string RigPrefKey = "Hobbitowo.AnimationPreview.Rig";
        private const string PropPrefKey = "Hobbitowo.AnimationPreview.Prop";

        [SerializeField] private GameObject _rigPrefab;
        [SerializeField] private GameObject _propPrefab;
        [SerializeField] private AnimationWrapper _wrapper;
        [SerializeField] private float _time;
        [SerializeField] private float _playbackSpeed = 1f;
        [SerializeField] private bool _loop = true;
        [SerializeField] private bool _blend = true;
        [SerializeField] private bool _followSelection = true;
        [SerializeField] private AnimationPreviewStage.ViewMode _view = AnimationPreviewStage.ViewMode.FirstPerson;
        [SerializeField] private int _propPose;
        [SerializeField] private Vector2 _look;
        [SerializeField] private Vector2 _orbit = new(10f, 160f);
        [SerializeField] private float _distance = 3f;
        [SerializeField] private float _preroll = 1f;
        [SerializeField] private bool _live;
        [SerializeField] private bool _sounds = true;
        [SerializeField] private bool _floor = true;
        [SerializeField] private AnimationPreviewCurves _curves = new();
        [SerializeField] private AnimationPreviewInspector _inspector = new();
        [SerializeField] private PreviewMode _mode;
        [SerializeField] private List<AnimationPreviewTrigger> _triggers = new();
        [SerializeField] private int _selectedTrigger = -1;
        [SerializeField] private Vector2 _lanesScroll;

        private enum PreviewMode
        {
            Wrapper,
            Sequence,
        }

        private const float LaneHeight = 18f;
        private const int MaxVisibleLanes = 6;
        private const float SequenceTail = 0.25f;
        private const float SequenceFrame = 1f / 30f;

        private AnimationPreviewStage _stage;
        private bool _playing;
        private double _lastTick;
        private double _accumulator;
        private bool _seek = true;
        private Vector2 _stepLook;
        private float _eventsFrom = -1f; // playback's last moment: events after it fire as playing passes them
        private int _wrapperDirtyCount = -1;
        private bool _sequenceDirty = true;
        private int _draggedTrigger = -1;
        private float _dragStartTime;
        private float _dragStartMouse;

        private bool Running => _playing || _live;

        [MenuItem("Window/Hobbitowo/Animation/Animation Preview")]
        public static void Open() => GetWindow<AnimationPreviewWindow>("Animation Preview");

        private bool IsSequence => _mode == PreviewMode.Sequence;
        private float Duration => IsSequence ? SequenceDuration : _wrapper && _wrapper.IsPlayable ? _wrapper.Duration : 0f;

        // The last trigger's end plus a moment to see what it lands in.
        private float SequenceDuration
        {
            get
            {
                float end = 0f;
                foreach (var trigger in _triggers)
                {
                    if (trigger != null && trigger.IsPlayable) end = Mathf.Max(end, trigger.End);
                }
                return end > 0f ? end + SequenceTail : 0f;
            }
        }

        private void OnEnable()
        {
            if (!_rigPrefab) _rigPrefab = LoadPref(RigPrefKey);
            if (!_propPrefab) _propPrefab = LoadPref(PropPrefKey);

            EditorApplication.update += Tick;
            Undo.undoRedoPerformed += OnUndoRedo;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            AssemblyReloadEvents.beforeAssemblyReload += DisposeStage;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Undo.undoRedoPerformed -= OnUndoRedo;
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
            AssemblyReloadEvents.beforeAssemblyReload -= DisposeStage;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            DisposeStage();
            _curves.Dispose();
            _inspector.Dispose();
        }

        private void OnSelectionChange()
        {
            if (!_followSelection || Selection.activeObject is not AnimationWrapper wrapper || wrapper == _wrapper) return;
            SetWrapper(wrapper);
            Repaint();
        }

        private void OnUndoRedo()
        {
            ReattachIfEdited(force: true);
            _curves.Invalidate();
            _sequenceDirty = true;
            _seek = true;
            Repaint();
        }

        private void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            ReattachIfEdited(force: false);
            if (!Running) _seek = true;
            Repaint();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            DisposeStage();
            Repaint();
        }

        // Play and Live: fixed simulation steps in real time. Playing moves the wrapper by each step × speed and simulates the
        // same span (slow motion slows the springs too); Live holds the moment and keeps the springs running.
        private void Tick()
        {
            ReattachIfEdited(force: false);
            if (!Running || _stage == null || !_stage.IsReady || EditorApplication.isPlayingOrWillChangePlaymode) return;

            double now = EditorApplication.timeSinceStartup;
            _accumulator += System.Math.Min(now - _lastTick, 0.1);
            _lastTick = now;

            const float step = AnimationPreviewStage.SimulationStep;
            int steps = (int)(_accumulator / step);
            if (steps == 0) return;
            _accumulator -= steps * step;

            if (_playing && Duration <= 0f) _playing = false;
            if (_seek) Seek();
            if (IsSequence)
            {
                TickSequence(steps, step);
                return;
            }

            Vector2 fromLook = _stepLook;
            Vector2 lookVelocity = (_look - fromLook) / (steps * step);
            for (int i = 1; i <= steps; i++)
            {
                float dt = step;
                bool playing = _playing;
                if (playing)
                {
                    float duration = Duration;
                    dt = step * _playbackSpeed;
                    _time += dt;
                    if (_time >= duration)
                    {
                        if (_loop)
                        {
                            FireEvents(duration);
                            _time %= duration;
                            Seek(); // a new run starts from rest
                            _eventsFrom = -1f;
                            FireEvents(_time);
                            continue;
                        }
                        _time = duration;
                        _playing = false;
                    }
                }

                Vector2 look = Vector2.Lerp(fromLook, _look, i / (float)steps);
                _stage.Evaluate(_time, _blend, AnimationPreviewFrame.Simulated(dt, look, lookVelocity, _propPose));
                if (playing) FireEvents(_time);
            }
            _stepLook = _look;
            Repaint();
        }

        // The timeline's steps: playing moves it on by step × speed (triggers start, the sequencer and springs run, sounds
        // play unless muted); Live steps it by 0 — the moment held, springs running. Looping restarts it from the beginning.
        private void TickSequence(int steps, float step)
        {
            Vector2 fromLook = _stepLook;
            Vector2 lookVelocity = (_look - fromLook) / (steps * step);
            for (int i = 1; i <= steps; i++)
            {
                float dt = 0f;
                bool advancing = _playing;
                if (advancing)
                {
                    dt = step * _playbackSpeed;
                    float duration = Duration;
                    if (_time + dt > duration)
                    {
                        if (!_loop)
                        {
                            dt = Mathf.Max(0f, duration - _time);
                            _playing = false;
                        }
                        else
                        {
                            _time = 0f;
                            Seek();
                            continue;
                        }
                    }
                    _time += dt;
                }

                Vector2 look = Vector2.Lerp(fromLook, _look, i / (float)steps);
                // Springs run over the same span as the timeline while playing (slow motion slows them), in real time while Live.
                float smoothing = advancing ? dt : step;
                _stage.StepSequence(dt, AnimationPreviewFrame.Simulated(smoothing, look, lookVelocity, _propPose), muted: !_sounds);
            }
            _stepLook = _look;
            Repaint();
        }

        private void Seek()
        {
            if (IsSequence)
            {
                if (_sequenceDirty || !_stage.IsSequence)
                {
                    _stage.SetSequence(_triggers);
                    _sequenceDirty = false;
                }
                _stage.SeekSequence(_time, _look, _propPose);
            }
            else
            {
                if (_stage.IsSequence) _stage.SetWrapper(_wrapper);
                _stage.Seek(_time, _preroll, _blend, _look, _propPose);
            }
            _stepLook = _look;
            _eventsFrom = _time > 0f ? _time : -1f;
            _seek = false;
        }

        // Events between the last played moment and `to` (sounds), only while playing and not muted.
        private void FireEvents(float to)
        {
            if (_sounds) _stage.FireEvents(_eventsFrom, to);
            _eventsFrom = to;
        }

        // Settings that shape the layer (clip, mask, additive, modules) are read when a wrapper is attached: attach it again on edits.
        private void ReattachIfEdited(bool force)
        {
            if (_stage == null || !_wrapper || IsSequence) return;
            int dirty = EditorUtility.GetDirtyCount(_wrapper);
            if (!force && dirty == _wrapperDirtyCount) return;
            _wrapperDirtyCount = dirty;
            _stage.SetWrapper(_wrapper);
            _seek = true;
        }

        private void OnGUI()
        {
            DrawToolbar();
            DrawWrapperBar();

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("The preview is off in Play mode.", MessageType.Info);
                return;
            }

            if (!_rigPrefab)
            {
                EditorGUILayout.HelpBox($"Pick a character prefab with a component implementing {nameof(IAnimationPreviewRig)} (the Player prefab).", MessageType.Info);
                return;
            }

            EnsureStage();
            if (_stage.Error != null)
                EditorGUILayout.HelpBox(_stage.Error, MessageType.Error);

            Rect previewRect = GUILayoutUtility.GetRect(10f, 10f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (_inspector.Visible) DrawInspector(ref previewRect);
            HandleViewInput(previewRect);
            if (Event.current.type == EventType.Repaint && _stage.IsReady)
            {
                if (_seek) Seek();
                _stage.ShowFloor = _floor;
                Texture texture = _stage.Render(previewRect, _view, _orbit, _distance);
                GUI.DrawTexture(previewRect, texture, ScaleMode.StretchToFill, false);
                DrawOverlay(previewRect);
            }

            if (IsSequence) DrawTimeline();
            DrawTransport();
            if (_curves.Visible) DrawCurves();
        }

        // The timeline's selected trigger; null in Wrapper mode, with nothing selected or without a wrapper in it.
        private AnimationPreviewTrigger FocusedTrigger
            => IsSequence && _selectedTrigger >= 0 && _selectedTrigger < _triggers.Count && _triggers[_selectedTrigger]?.Wrapper
                ? _triggers[_selectedTrigger]
                : null;

        private void DrawInspector(ref Rect rect)
        {
            // The timeline's selected trigger has its wrapper inspected, else the one picked above.
            var trigger = FocusedTrigger;
            var wrapper = trigger != null ? trigger.Wrapper : _wrapper;
            if (_inspector.OnGUI(ref rect, wrapper, offersCurves: !IsSequence || trigger != null, out string requestedCurves)) OnWrapperEdited();
            if (requestedCurves != null) _curves.Open(wrapper, requestedCurves);
            if (Event.current.type == EventType.Used) Repaint();
        }

        private void OnWrapperEdited()
        {
            ReattachIfEdited(force: false);
            _time = Mathf.Min(_time, Duration); // its speed or length may have changed
            if (IsSequence) SequenceChanged();
            else if (!Running) _seek = true;
            Repaint();
        }

        private void DrawCurves()
        {
            // In Sequence mode the selected trigger's wrapper, along its own run on the timeline.
            var trigger = FocusedTrigger;
            var wrapper = IsSequence ? trigger?.Wrapper : _wrapper;
            float start = trigger?.Time ?? 0f;
            float duration = trigger?.Duration ?? Duration;
            float? progress = trigger != null ? trigger.ProgressAt(_time) : duration > 0f ? Mathf.Clamp01(_time / duration) : 0f;

            float maxHeight = position.height - 220f;
            if (IsSequence) maxHeight -= Mathf.Clamp(_triggers.Count, 1, MaxVisibleLanes) * LaneHeight + 24f;
            string empty = IsSequence ? "Click a bar on the timeline to edit its curves." : "No wrapper to edit.";
            if (_curves.OnGUI(wrapper, progress, empty, maxHeight, out float? scrub)) OnWrapperEdited();
            if (scrub.HasValue)
            {
                _playing = false;
                SetTime(start + scrub.Value * duration);
            }
            if (Event.current.type == EventType.Used) Repaint();
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                EditorGUI.BeginChangeCheck();
                EditorGUIUtility.labelWidth = 60f;
                var rig = (GameObject)EditorGUILayout.ObjectField("Character", _rigPrefab, typeof(GameObject), false, GUILayout.MinWidth(180f));
                var prop = (GameObject)EditorGUILayout.ObjectField("Item", _propPrefab, typeof(GameObject), false, GUILayout.MinWidth(180f));
                EditorGUIUtility.labelWidth = 0f;
                if (EditorGUI.EndChangeCheck())
                {
                    bool rigChanged = rig != _rigPrefab;
                    _rigPrefab = rig;
                    _propPrefab = prop;
                    SavePref(RigPrefKey, _rigPrefab);
                    SavePref(PropPrefKey, _propPrefab);
                    if (rigChanged) DisposeStage();
                    else if (_stage != null) ReloadProp();
                }

                GUILayout.FlexibleSpace();
                _floor = GUILayout.Toggle(_floor, new GUIContent("Floor", "A grid floor (1 m squares, bolder every 4 m): something still to judge camera motion against."), EditorStyles.toolbarButton);
                _inspector.Visible = GUILayout.Toggle(_inspector.Visible, new GUIContent("Inspector", "The wrapper's settings and modules, without its curves (those are in the curve panel)."), EditorStyles.toolbarButton);
                _view = (AnimationPreviewStage.ViewMode)GUILayout.Toolbar((int)_view, new[] { "FPP", "TPP" }, EditorStyles.toolbarButton, GUILayout.Width(90f));
                if (GUILayout.Button(new GUIContent("Reload", "Instantiate the character and item again (after editing their prefabs)."), EditorStyles.toolbarButton))
                    DisposeStage();
            }
        }

        private void DrawWrapperBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var mode = (PreviewMode)GUILayout.Toolbar((int)_mode, new[]
                {
                    new GUIContent("Wrapper", "Sample one wrapper: scrub any moment exactly."),
                    new GUIContent("Sequence", "A trigger timeline: wrappers started at their times through the real sequencer (crossfades, cuts, holds)."),
                }, EditorStyles.toolbarButton, GUILayout.Width(140f));
                if (mode != _mode) SetMode(mode);

                EditorGUIUtility.labelWidth = 60f;
                var wrapper = (AnimationWrapper)EditorGUILayout.ObjectField(new GUIContent("Wrapper", IsSequence ? "What + Add puts on the timeline." : "The wrapper previewed."), _wrapper, typeof(AnimationWrapper), false, GUILayout.MinWidth(220f));
                EditorGUIUtility.labelWidth = 0f;
                if (wrapper != _wrapper) SetWrapper(wrapper);

                bool hasItemAnimations = _stage != null && _stage.PropAnimations.Count > 0;
                using (new EditorGUI.DisabledScope(!hasItemAnimations))
                {
                    if (EditorGUILayout.DropdownButton(new GUIContent("Item Animations"), FocusType.Passive, EditorStyles.toolbarDropDown, GUILayout.Width(110f)))
                        ShowItemAnimationsMenu();
                }

                _followSelection = GUILayout.Toggle(_followSelection, new GUIContent("Follow Selection", "Preview the wrapper selected in the Project window."), EditorStyles.toolbarButton);
                EditorGUI.BeginChangeCheck();
                if (IsSequence)
                {
                    if (GUILayout.Button(new GUIContent("+ Add", "Put the wrapper on the timeline at the playhead."), EditorStyles.toolbarButton))
                        AddTrigger(_wrapper, _time);
                }
                else
                {
                    _blend = GUILayout.Toggle(_blend, new GUIContent("Blend", "Apply the wrapper's blend curve to its layer weight. Off = full weight: the clip itself, also around the blend's ends."), EditorStyles.toolbarButton);
                }

                GUILayout.FlexibleSpace();
                EditorGUIUtility.labelWidth = 34f;
                var poses = _stage?.PropPoses ?? System.Array.Empty<GUIContent>();
                using (new EditorGUI.DisabledScope(poses.Length == 0))
                    _propPose = EditorGUILayout.Popup(new GUIContent("Pose", "The held item's pose. While playing or Live the item springs over to it."), _propPose, poses, EditorStyles.toolbarPopup, GUILayout.Width(140f));
                EditorGUIUtility.labelWidth = 0f;
                if (EditorGUI.EndChangeCheck() && !Running) _seek = true;
            }
        }

        private void ShowItemAnimationsMenu()
        {
            var menu = new GenericMenu();
            foreach (AnimationPreviewClip clip in _stage.PropAnimations)
            {
                AnimationWrapper wrapper = clip.Wrapper;
                menu.AddItem(new GUIContent($"{clip.Name} ({wrapper.name})"), wrapper == _wrapper, () =>
                {
                    SetWrapper(wrapper);
                    if (IsSequence) AddTrigger(wrapper, _time);
                });
            }
            menu.ShowAsContext();
        }

        private void DrawTransport()
        {
            float duration = Duration;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(duration <= 0f))
                {
                    if (GUILayout.Button(EditorGUIUtility.IconContent("Animation.FirstKey"), EditorStyles.toolbarButton, GUILayout.Width(28f)))
                        SetTime(0f);
                    if (GUILayout.Button(EditorGUIUtility.IconContent("Animation.PrevKey"), EditorStyles.toolbarButton, GUILayout.Width(28f)))
                        StepFrames(-1);

                    bool playing = GUILayout.Toggle(_playing, EditorGUIUtility.IconContent(_playing ? "PauseButton" : "PlayButton"), EditorStyles.toolbarButton, GUILayout.Width(28f));
                    if (playing != _playing)
                    {
                        _playing = playing;
                        RestartClock();
                        if (_playing && _time >= duration) _time = 0f;
                        if (_playing) _seek = true; // from rest at the moment (pre-roll); events after it, at 0 included
                    }

                    if (GUILayout.Button(EditorGUIUtility.IconContent("Animation.NextKey"), EditorStyles.toolbarButton, GUILayout.Width(28f)))
                        StepFrames(1);
                    if (GUILayout.Button(EditorGUIUtility.IconContent("Animation.LastKey"), EditorStyles.toolbarButton, GUILayout.Width(28f)))
                        SetTime(duration);

                    _loop = GUILayout.Toggle(_loop, "Loop", EditorStyles.toolbarButton, GUILayout.Width(40f));

                    // Scrubbed normalized; the seconds next to it are the same moment, editable too.
                    float span = Mathf.Max(duration, 0.0001f);
                    EditorGUI.BeginChangeCheck();
                    float progress = EditorGUILayout.Slider(_time / span, 0f, 1f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        _playing = false;
                        SetTime(progress * span);
                    }

                    EditorGUI.BeginChangeCheck();
                    float seconds = EditorGUILayout.FloatField(_time, GUILayout.Width(52f));
                    GUILayout.Label("s", GUILayout.Width(12f));
                    if (EditorGUI.EndChangeCheck())
                    {
                        _playing = false;
                        SetTime(Mathf.Clamp(seconds, 0f, span));
                    }
                }

                EditorGUIUtility.labelWidth = 40f;
                _playbackSpeed = EditorGUILayout.Slider("Speed", _playbackSpeed, 0.05f, 2f, GUILayout.Width(170f));
                EditorGUIUtility.labelWidth = 52f;
                EditorGUI.BeginChangeCheck();
                using (new EditorGUI.DisabledScope(IsSequence))
                    _preroll = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Pre-roll", "Seconds simulated before a moment you jump to (scrub, frame step, edits), from rest. Reaching back to the wrapper's start = exactly what playing shows; 0 = everything settled. A timeline always replays from its start."), _preroll, GUILayout.Width(95f)));
                if (EditorGUI.EndChangeCheck()) _seek = true;
                EditorGUIUtility.labelWidth = 0f;

                _curves.Visible = GUILayout.Toggle(_curves.Visible, new GUIContent("Curves", "Edit the wrapper's curves along the playhead; on a timeline, the selected trigger's."), EditorStyles.toolbarButton, GUILayout.Width(50f));
                _sounds = GUILayout.Toggle(_sounds, new GUIContent("Sounds", "Play the wrapper's sounds while playing (never while scrubbing). In Edit mode FMOD events are auditioned, not spatialized."), EditorStyles.toolbarButton, GUILayout.Width(52f));
                bool live = GUILayout.Toggle(_live, new GUIContent("Live", "Keep simulating while paused: drag the look and the item sways, change the pose and it springs over."), EditorStyles.toolbarButton, GUILayout.Width(36f));
                if (live != _live)
                {
                    _live = live;
                    RestartClock();
                }
            }
        }

        private void DrawOverlay(Rect rect)
        {
            string text;
            if (IsSequence) text = SequenceOverlay();
            else if (!_wrapper) text = "No wrapper: the character's idle";
            else if (!_wrapper.IsPlayable) text = $"{_wrapper.name}: no clip and no length";
            else
            {
                float duration = Duration;
                float progress = duration > 0f ? Mathf.Clamp01(_time / duration) : 0f;
                float frameRate = _wrapper.FrameRate;
                text = $"{_wrapper.name}   {_time:0.000} / {duration:0.000} s   frame {Mathf.RoundToInt(_time * frameRate)} / {Mathf.RoundToInt(duration * frameRate)}   " +
                       $"weight {(_blend ? _wrapper.EvaluateWeight(progress) : 1f):0.00}";
            }

            string hint = _view == AnimationPreviewStage.ViewMode.FirstPerson
                ? $"drag: look ({_look.x:0}°, {_look.y:0}°)   double-click: reset"
                : "drag: orbit   wheel: zoom   double-click: reset";
            var area = new Rect(rect.x + 6f, rect.y + 4f, rect.width - 12f, 36f);
            GUI.Label(area, text + "\n" + hint, EditorStyles.whiteMiniLabel);
        }

        private void HandleViewInput(Rect rect)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when rect.Contains(e.mousePosition):
                    if (e.clickCount == 2)
                    {
                        if (_view == AnimationPreviewStage.ViewMode.FirstPerson)
                        {
                            _look = Vector2.zero;
                            if (!Running) _seek = true;
                        }
                        else
                        {
                            _orbit = new Vector2(10f, 160f);
                            _distance = 3f;
                        }
                        Repaint();
                    }
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (_view == AnimationPreviewStage.ViewMode.FirstPerson)
                    {
                        _look.x = Mathf.Clamp(_look.x + e.delta.y * 0.2f, -80f, 80f);
                        _look.y = Mathf.Clamp(_look.y + e.delta.x * 0.2f, -90f, 90f);
                        if (!Running) _seek = true;
                    }
                    else
                    {
                        _orbit.x = Mathf.Clamp(_orbit.x + e.delta.y * 0.3f, -80f, 80f);
                        _orbit.y += e.delta.x * 0.3f;
                    }
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
                case EventType.ScrollWheel when rect.Contains(e.mousePosition) && _view == AnimationPreviewStage.ViewMode.ThirdPerson:
                    _distance = Mathf.Clamp(_distance * (1f + e.delta.y * 0.03f), 0.5f, 15f);
                    e.Use();
                    Repaint();
                    break;
            }
        }

        private string SequenceOverlay()
        {
            string text = $"Sequence   {_time:0.000} / {Duration:0.000} s";
            var voices = _stage?.Voices;
            if (voices == null || voices.Count == 0) return text + "   no voice: the character's idle";
            foreach (var voice in voices)
            {
                string state = voice.IsFadingOut ? " fading" : voice.IsReleased ? " blending out" : voice.IsCompleted ? " held" : "";
                text += $"   {voice.AnimWrapper.name} {voice.Time:0.00}/{voice.Duration:0.00}s w{voice.Weight:0.00}{state}";
            }
            return text;
        }

        private void SetWrapper(AnimationWrapper wrapper)
        {
            _wrapper = wrapper;
            _wrapperDirtyCount = wrapper ? EditorUtility.GetDirtyCount(wrapper) : -1;
            if (!IsSequence)
            {
                _time = Mathf.Clamp(_time, 0f, Duration);
                _stage?.SetWrapper(wrapper);
                _seek = true;
            }
            Repaint();
        }

        private void SetMode(PreviewMode mode)
        {
            _mode = mode;
            _playing = false;
            _sequenceDirty = true;
            _time = Mathf.Clamp(_time, 0f, Duration);
            _seek = true;
            Repaint();
        }

        #region Timeline
        private void AddTrigger(AnimationWrapper wrapper, float time)
        {
            if (!wrapper) return;
            Undo.RecordObject(this, "Add Preview Trigger");
            _triggers.Add(new AnimationPreviewTrigger { Time = Mathf.Max(0f, time), Wrapper = wrapper });
            _selectedTrigger = _triggers.Count - 1;
            SequenceChanged();
        }

        private void SequenceChanged()
        {
            _sequenceDirty = true;
            _seek = true;
            Repaint();
        }

        // One lane per trigger: a bar from its time over its run (drag it to move the trigger, Shift snaps to 1/30 s, right-click
        // for more), a click elsewhere moves the playhead; under the lanes the selected trigger's fields.
        private void DrawTimeline()
        {
            float duration = Mathf.Max(Duration, 1f);
            int lanes = Mathf.Max(_triggers.Count, 1);
            float height = Mathf.Min(lanes, MaxVisibleLanes) * LaneHeight + 4f;

            using (var scroll = new EditorGUILayout.ScrollViewScope(_lanesScroll, GUILayout.Height(height)))
            {
                _lanesScroll = scroll.scrollPosition;
                Rect area = GUILayoutUtility.GetRect(10f, lanes * LaneHeight, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(area, new Color(0.13f, 0.13f, 0.14f));

                for (int i = 0; i < _triggers.Count; i++)
                    DrawLane(new Rect(area.x, area.y + i * LaneHeight, area.width, LaneHeight), i, duration);
                if (_triggers.Count == 0)
                    GUI.Label(area, "  Empty: pick a wrapper and press + Add (or use Item Animations) to start it at the playhead.", EditorStyles.miniLabel);

                if (Event.current.type == EventType.Repaint)
                {
                    float x = area.x + _time / duration * area.width;
                    EditorGUI.DrawRect(new Rect(x - 0.5f, area.y, 1f, area.height), new Color(1f, 0.35f, 0.3f));
                }
                HandleLanesBackground(area, duration);
            }

            DrawSelectedTrigger();
        }

        private void DrawLane(Rect lane, int index, float duration)
        {
            var trigger = _triggers[index];
            if (trigger == null) return;
            float x = lane.x + trigger.Time / duration * lane.width;
            float width = Mathf.Max(6f, (trigger.IsPlayable ? trigger.Duration : 0.1f) / duration * lane.width);
            var bar = new Rect(x, lane.y + 2f, width, lane.height - 4f);

            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.Repaint:
                    bool selected = index == _selectedTrigger;
                    Color colour = !trigger.IsPlayable ? new Color(0.5f, 0.2f, 0.2f)
                        : trigger.Wrapper.Settings.IsOneShot ? new Color(0.25f, 0.45f, 0.7f) : new Color(0.55f, 0.4f, 0.2f);
                    if (selected) colour = Color.Lerp(colour, Color.white, 0.25f);
                    EditorGUI.DrawRect(bar, colour);
                    EditorGUI.DrawRect(new Rect(bar.x, bar.y, 2f, bar.height), Color.white);
                    string label = trigger.Wrapper ? trigger.Wrapper.name : "(no wrapper)";
                    if (!Mathf.Approximately(trigger.Speed, 1f)) label += $" ×{trigger.Speed:0.##}";
                    GUI.Label(new Rect(bar.x + 4f, bar.y - 1f, Mathf.Max(bar.width, 200f), bar.height + 2f), label, EditorStyles.whiteMiniLabel);
                    break;
                case EventType.MouseDown when bar.Contains(e.mousePosition):
                    _selectedTrigger = index;
                    if (e.button == 1)
                    {
                        ShowTriggerMenu(index);
                    }
                    else
                    {
                        Undo.RecordObject(this, "Move Preview Trigger");
                        _draggedTrigger = index;
                        _dragStartTime = trigger.Time;
                        _dragStartMouse = e.mousePosition.x;
                        GUIUtility.hotControl = id;
                    }
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id && _draggedTrigger == index:
                    float time = Mathf.Max(0f, _dragStartTime + (e.mousePosition.x - _dragStartMouse) / lane.width * duration);
                    if (e.shift) time = Mathf.Round(time / SequenceFrame) * SequenceFrame;
                    trigger.Time = time;
                    SequenceChanged();
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _draggedTrigger = -1;
                    e.Use();
                    break;
            }
        }

        private void HandleLanesBackground(Rect area, float duration)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && area.Contains(e.mousePosition):
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (e.type == EventType.MouseDown) GUIUtility.hotControl = id;
                    _playing = false;
                    SetTime((e.mousePosition.x - area.x) / area.width * duration);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }

        private void ShowTriggerMenu(int index)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Move To Playhead"), false, () =>
            {
                Undo.RecordObject(this, "Move Preview Trigger");
                _triggers[index].Time = _time;
                SequenceChanged();
            });
            menu.AddItem(new GUIContent("Duplicate At Playhead"), false, () =>
            {
                Undo.RecordObject(this, "Duplicate Preview Trigger");
                var copy = _triggers[index].Clone();
                copy.Time = _time;
                _triggers.Add(copy);
                _selectedTrigger = _triggers.Count - 1;
                SequenceChanged();
            });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Remove"), false, () => RemoveTrigger(index));
            menu.ShowAsContext();
        }

        private void RemoveTrigger(int index)
        {
            if (index < 0 || index >= _triggers.Count) return;
            Undo.RecordObject(this, "Remove Preview Trigger");
            _triggers.RemoveAt(index);
            _selectedTrigger = Mathf.Min(_selectedTrigger, _triggers.Count - 1);
            SequenceChanged();
        }

        private void DrawSelectedTrigger()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                bool valid = _selectedTrigger >= 0 && _selectedTrigger < _triggers.Count && _triggers[_selectedTrigger] != null;
                if (valid)
                {
                    var trigger = _triggers[_selectedTrigger];
                    EditorGUI.BeginChangeCheck();
                    EditorGUIUtility.labelWidth = 34f;
                    float time = EditorGUILayout.FloatField("Time", trigger.Time, GUILayout.Width(100f));
                    EditorGUIUtility.labelWidth = 56f;
                    var wrapper = (AnimationWrapper)EditorGUILayout.ObjectField("Trigger", trigger.Wrapper, typeof(AnimationWrapper), false, GUILayout.MinWidth(200f));
                    EditorGUIUtility.labelWidth = 40f;
                    float speed = EditorGUILayout.FloatField("Speed", trigger.Speed, GUILayout.Width(90f));
                    EditorGUIUtility.labelWidth = 0f;
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(this, "Edit Preview Trigger");
                        trigger.Time = Mathf.Max(0f, time);
                        trigger.Wrapper = wrapper;
                        trigger.Speed = Mathf.Max(0.05f, speed);
                        SequenceChanged();
                    }
                    if (GUILayout.Button(new GUIContent("To Playhead", "Move the trigger to the playhead."), EditorStyles.toolbarButton))
                    {
                        Undo.RecordObject(this, "Move Preview Trigger");
                        trigger.Time = _time;
                        SequenceChanged();
                    }
                    if (GUILayout.Button(new GUIContent("Remove"), EditorStyles.toolbarButton))
                        RemoveTrigger(_selectedTrigger);
                }
                else
                {
                    GUILayout.Label("Click a bar to select its trigger.", EditorStyles.miniLabel);
                }

                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(_triggers.Count == 0))
                {
                    if (GUILayout.Button("Clear", EditorStyles.toolbarButton))
                    {
                        Undo.RecordObject(this, "Clear Preview Triggers");
                        _triggers.Clear();
                        _selectedTrigger = -1;
                        _time = 0f;
                        SequenceChanged();
                    }
                }
            }
        }
        #endregion

        private void SetTime(float time)
        {
            _time = Mathf.Clamp(time, 0f, Duration);
            _seek = true;
            Repaint();
        }

        private void RestartClock()
        {
            _lastTick = EditorApplication.timeSinceStartup;
            _accumulator = 0d;
        }

        private void StepFrames(int frames)
        {
            _playing = false;
            if (IsSequence)
            {
                SetTime((Mathf.Round(_time / SequenceFrame) + frames) * SequenceFrame);
                return;
            }
            if (!_wrapper || !_wrapper.IsPlayable) return;
            float frame = 1f / Mathf.Max(1f, _wrapper.FrameRate);
            SetTime((Mathf.Round(_time / frame) + frames) * frame);
        }

        private void EnsureStage()
        {
            if (_stage != null) return;
            _stage = new AnimationPreviewStage();
            if (!_stage.LoadCharacter(_rigPrefab)) return;
            _stage.SetProp(_propPrefab);
            _stage.SetWrapper(IsSequence ? null : _wrapper);
            _wrapperDirtyCount = _wrapper ? EditorUtility.GetDirtyCount(_wrapper) : -1;
            _sequenceDirty = true;
            _seek = true;
        }

        private void ReloadProp()
        {
            _stage.SetWrapper(null);
            _stage.SetProp(_propPrefab);
            _stage.SetWrapper(IsSequence ? null : _wrapper);
            _sequenceDirty = true;
            _seek = true;
            Repaint();
        }

        private void DisposeStage()
        {
            _playing = false;
            _stage?.Dispose();
            _stage = null;
        }

        private static GameObject LoadPref(string key)
        {
            string guid = EditorPrefs.GetString(key, null);
            return string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
        }

        private static void SavePref(string key, GameObject prefab)
        {
            if (prefab && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(prefab, out string guid, out long _))
                EditorPrefs.SetString(key, guid);
            else
                EditorPrefs.DeleteKey(key);
        }
    }
}
