using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using Hobbitowo.Animation.Curves;
using Hobbitowo.Animation.Targets;
using Hobbitowo.Animation.IK;
using Hobbitowo.Animation.Playables;
using Hobbitowo.Inspector;
using NUnit.Framework;
using UnityEngine;

namespace Hobbitowo.Animation.Tests
{
    /// <summary>
    /// The sequencer's voices, stepped by hand through <see cref="PlayableRunner.UpdateGraph(float)"/> (deterministic: no
    /// timers), curves-only wrappers, and wrapper events (<see cref="AnimationWrapperModule.Cross"/>) — once as playback passes them, never on a jump.
    /// </summary>
    public class PlayableSequencerTests
    {
        private const string ControllerPath = "Assets/__PlayableSequencerTest.controller";
        private const float Step = 1f / 60f;

        private class RecordingModule : AnimationWrapperModule
        {
            public float[] Events = { 0f, 0.25f, 1f };
            public readonly List<float> Fired = new();
            public float LastSample = -1f;
            public int Began, Ended;

            public override void Begin(PlayableRunnerContext context) => Began++;
            public override void End(PlayableRunnerContext context) => Ended++;
            public override void Sample(PlayableRunnerContext context, float progress) => LastSample = progress;

            public override void Cross(PlayableRunnerContext context, float fromProgress, float toProgress)
            {
                foreach (var e in Events)
                {
                    if (e > fromProgress && e <= toProgress) Fired.Add(e);
                }
            }
        }

        private GameObject _character;
        private PlayableRunner _runner;
        private PlayableRunnerContext _context;
        private RecordingModule _module;
        private PlayableSequencerSettings _settings;
        private readonly List<Object> _created = new();

        [SetUp]
        public void SetUp()
        {
            _character = new GameObject("Character", typeof(Animator));
            var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var animator = _character.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;

            _settings = Track(ScriptableObject.CreateInstance<PlayableSequencerSettings>());
            Set(_settings, "crossfadeCurve", AnimationCurve.Linear(0f, 0f, 1f, 1f));
            Set(_settings, "holdCrossfade", new MinMaxFloat(0.1f, 0.5f));
            Set(_settings, "crossfadeRatio", 0.1f); // 2 s wrapper = 0.2 s crossfade
            _module = new RecordingModule();

            _context = new PlayableRunnerContext
            {
                Animator = animator,
                DefaultController = controller,
                DefaultMask = new AvatarMask(),
                Name = "PlayableSequencerTest",
                SequencerSettings = _settings,
            };
            _runner = new PlayableRunner(_context);
        }

        [TearDown]
        public void TearDown()
        {
            _runner?.Destroy();
            Object.DestroyImmediate(_character);
            foreach (var created in _created) Object.DestroyImmediate(created);
            _created.Clear();
            UnityEditor.AssetDatabase.DeleteAsset(ControllerPath);
        }

        private T Track<T>(T created) where T : Object
        {
            _created.Add(created);
            return created;
        }

        private AnimationWrapper Wrapper(string name, bool oneShot = true, float seconds = 2f, bool withEvents = false)
        {
            var clip = Track(new AnimationClip { name = name });
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, seconds, 1f));
            var settings = new AnimationSettings();
            Set(settings, "end", oneShot ? AnimationEnd.BlendOut : AnimationEnd.Hold);
            var wrapper = Track(ScriptableObject.CreateInstance<AnimationWrapper>());
            wrapper.name = name;
            Set(wrapper, "<Clip>k__BackingField", clip);
            Set(wrapper, "<Settings>k__BackingField", settings);
            Set(wrapper, "<BlendCurve>k__BackingField", new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.1f, 1f), new Keyframe(0.9f, 1f), new Keyframe(1f, 0f)));
            if (withEvents) wrapper.Modules.Add(_module);
            return wrapper;
        }

        private AnimationWrapper CurvesOnly(string name, float length, float speed = 1f)
        {
            var settings = new AnimationSettings();
            Set(settings, "speed", speed);
            var wrapper = Track(ScriptableObject.CreateInstance<AnimationWrapper>());
            wrapper.name = name;
            Set(wrapper, "<Length>k__BackingField", length);
            Set(wrapper, "<Settings>k__BackingField", settings);
            wrapper.Modules.Add(_module);
            return wrapper;
        }

        private void Run(float seconds)
        {
            int steps = Mathf.RoundToInt(seconds / Step);
            for (int i = 0; i < steps; i++) _runner.UpdateGraph(Step);
        }

        private List<string> VoiceNames()
        {
            var names = new List<string>();
            foreach (var voice in _runner.Voices) names.Add(voice.AnimWrapper.name);
            return names;
        }

        [Test]
        public void OneShot_PlaysItsDuration_ThenGoes_AndCompletes()
        {
            var task = _runner.PlayAnimation(Wrapper("A"));
            Assert.AreEqual(1, _runner.Voices.Count);
            Run(1.9f);
            Assert.AreEqual(UniTaskStatus.Pending, task.Status);
            Assert.AreEqual(1, _runner.Voices.Count);
            Run(0.2f);
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status);
            Assert.AreEqual(0, _runner.Voices.Count);
        }

        [Test]
        public void OneShotOverOneShot_TheOldFadesOutOverItsCrossfade_TheNewEndsOnTheFirstLayer()
        {
            var first = _runner.PlayAnimation(Wrapper("A"));
            Run(0.5f);
            _runner.PlayAnimation(Wrapper("B")).Forget();
            CollectionAssert.AreEqual(new[] { "A", "B" }, VoiceNames());
            Assert.IsTrue(_runner.Voices[0].IsFadingOut);

            Run(0.25f); // A's crossfade = 0.2 s
            CollectionAssert.AreEqual(new[] { "B" }, VoiceNames());
            Assert.AreEqual(UniTaskStatus.Succeeded, first.Status, "a replaced run ends");
        }

        [Test]
        public void Hold_KeepsItsLastMoment_ThenANewHoldCrossfadesInAndTheOldGoes()
        {
            var death = _runner.PlayAnimation(Wrapper("Death", oneShot: false));
            Run(3f);
            Assert.AreEqual(UniTaskStatus.Succeeded, death.Status);
            CollectionAssert.AreEqual(new[] { "Death" }, VoiceNames(), "a hold stays after its run");

            _runner.PlayAnimation(Wrapper("Getup", oneShot: false)).Forget();
            Run(0.1f); // crossfade = average 0.2 s
            CollectionAssert.AreEqual(new[] { "Death", "Getup" }, VoiceNames(), "the hold below stays while the new one fades in");
            Assert.IsFalse(_runner.Voices[0].IsFadingOut);
            Run(0.15f);
            CollectionAssert.AreEqual(new[] { "Getup" }, VoiceNames());
        }

        [Test]
        public void FullLayers_CutTheOldestAtOnce()
        {
            var first = _runner.PlayAnimation(Wrapper("A"));
            _runner.PlayAnimation(Wrapper("B")).Forget();
            _runner.PlayAnimation(Wrapper("C")).Forget(); // capacity 2
            CollectionAssert.AreEqual(new[] { "B", "C" }, VoiceNames());
            Assert.AreEqual(UniTaskStatus.Succeeded, first.Status);
        }

        [Test]
        public void StopAll_CompletesOnceTheFadesEnd_ForceStopAll_AtOnce()
        {
            _runner.PlayAnimation(Wrapper("A", oneShot: false)).Forget();
            Run(0.5f);
            var stopping = _runner.StopQueuedAnimations();
            Assert.AreEqual(UniTaskStatus.Pending, stopping.Status);
            Run(0.25f);
            Assert.AreEqual(UniTaskStatus.Succeeded, stopping.Status);
            Assert.AreEqual(0, _runner.Voices.Count);

            var run = _runner.PlayAnimation(Wrapper("B"));
            _runner.ForceStopQueuedAnimations();
            Assert.AreEqual(0, _runner.Voices.Count);
            Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
        }

        [Test]
        public void Playback_FiresEachEventOnce_AtZeroOnStart_AndNotWhenMuted()
        {
            _runner.PlayAnimation(Wrapper("A", withEvents: true)).Forget();
            CollectionAssert.AreEqual(new[] { 0f }, _module.Fired, "events at 0 fire as it starts");
            Run(2.1f);
            CollectionAssert.AreEqual(new[] { 0f, 0.25f, 1f }, _module.Fired);

            _module.Fired.Clear();
            _context.MuteEvents = true;
            _runner.PlayAnimation(Wrapper("B", withEvents: true)).Forget();
            Run(2.1f);
            Assert.IsEmpty(_module.Fired);
        }

        [Test]
        public void FireEvents_FromTheStart_IncludesEventsAtZero_EachOnce()
        {
            var sampled = _runner.BeginSampling(Wrapper("A", withEvents: true));
            float duration = sampled.Duration;

            sampled.FireEvents(-1f, 0.1f * duration);
            CollectionAssert.AreEqual(new[] { 0f }, _module.Fired);

            sampled.FireEvents(0.1f * duration, 0.5f * duration);
            sampled.FireEvents(0.5f * duration, duration);
            CollectionAssert.AreEqual(new[] { 0f, 0.25f, 1f }, _module.Fired);
            sampled.EndSampling();
        }

        [Test]
        public void FireEvents_FromAMoment_SkipsWhatLiesBeforeIt_AndSamplingFiresNothing()
        {
            var sampled = _runner.BeginSampling(Wrapper("A", withEvents: true));
            float duration = sampled.Duration;

            sampled.Sample(0.5f * duration);
            sampled.Sample(0.1f * duration);
            Assert.IsEmpty(_module.Fired, "jumping to moments fires nothing");

            sampled.FireEvents(0.25f * duration, duration);
            CollectionAssert.AreEqual(new[] { 1f }, _module.Fired, "an event exactly at the start moment already played");
            sampled.EndSampling();
        }

        [Test]
        public void CurvesOnly_RunsItsLengthAtItsSpeed_SamplingItsModules_ThenCompletes()
        {
            var wrapper = CurvesOnly("Swing", length: 1f, speed: 2f);
            Assert.IsFalse(wrapper.HasClip);
            Assert.AreEqual(0.5f, wrapper.Duration, 1e-5f);

            var task = _runner.PlayAnimation(wrapper);
            Assert.AreEqual(1, _runner.Voices.Count, "a curves-only wrapper owns a voice like any other");
            Run(0.25f);
            Assert.AreEqual(0.5f, _module.LastSample, 0.05f);
            CollectionAssert.AreEqual(new[] { 0f, 0.25f }, _module.Fired);

            Run(0.3f);
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status);
            Assert.AreEqual(0, _runner.Voices.Count);
            CollectionAssert.AreEqual(new[] { 0f, 0.25f, 1f }, _module.Fired);
        }

        [Test]
        public void Modules_EndOncePerRun_WhenFinished_CutOff_Stopped_OrSamplingEnds()
        {
            _runner.PlayAnimation(Wrapper("A", withEvents: true)).Forget();
            Assert.AreEqual((1, 0), (_module.Began, _module.Ended));
            Run(2.1f);
            Assert.AreEqual((1, 1), (_module.Began, _module.Ended), "finished");

            _runner.PlayAnimation(Wrapper("B", withEvents: true)).Forget();
            _runner.PlayAnimation(Wrapper("C")).Forget();
            _runner.PlayAnimation(Wrapper("D")).Forget(); // capacity 2: B is cut at once
            Assert.AreEqual((2, 2), (_module.Began, _module.Ended), "cut off");

            _runner.PlayAnimation(Wrapper("E", withEvents: true)).Forget();
            _runner.ForceStopQueuedAnimations();
            Assert.AreEqual((3, 3), (_module.Began, _module.Ended), "stopped");

            _runner.PlayAnimation(Wrapper("Hold", oneShot: false, withEvents: true)).Forget();
            Run(2.1f);
            Assert.AreEqual((4, 3), (_module.Began, _module.Ended), "a finished hold still applies its last state");
            _runner.PlayAnimation(Wrapper("Next", oneShot: false)).Forget();
            Run(0.5f);
            Assert.AreEqual((4, 4), (_module.Began, _module.Ended), "replaced");
            _runner.ForceStopQueuedAnimations();

            var sampled = _runner.BeginSampling(Wrapper("F", withEvents: true));
            sampled.Sample(0.5f * sampled.Duration);
            Assert.AreEqual((5, 4), (_module.Began, _module.Ended));
            sampled.EndSampling();
            Assert.AreEqual((5, 5), (_module.Began, _module.Ended), "sampling ended");
        }

        private class FakeProp : IAnimationTarget, IPropVisibility
        {
            public bool Visible = true;
            public void ApplyOffset(Vector3 position, Quaternion rotation) { }
            public void SetVisible(bool visible) => Visible = visible;
        }

        private class FakeHeldItem : IHeldItemRig
        {
            public float Space, Override;
            public HeldPoseAsset Pose;
            public HeldPoseCompensation Compensation;
            public void UpdateSpaceWeight(float weight) => Space = weight;
            public void SetOverridePose(HeldPoseAsset pose) => Pose = pose;
            public void UpdateOverrideWeight(float weight) => Override = weight;
            public void SetCompensation(HeldPoseCompensation compensation, float weight) => Compensation = compensation;
        }

        private class FakePose : HeldPoseAsset { }

        [Test]
        public void ItemSpaceCurves_DriveTheHeldItem_AndLetGoWhenTheWrapperEnds()
        {
            var item = new FakeHeldItem();
            _context.HeldItem = item;
            var pose = Track(ScriptableObject.CreateInstance<FakePose>());
            var wrapper = CurvesOnly("Reload", length: 1f);
            var curves = wrapper.ItemSpaceCurves;
            Set(curves, "<Enabled>k__BackingField", true);
            Set(curves, "<MainToOverrideSpaceCurve>k__BackingField", AnimationCurve.Constant(0f, 1f, 1f));
            Set(curves, "<DefaultToOverrideProfileCurve>k__BackingField", AnimationCurve.Constant(0f, 1f, 0.5f));
            Set(curves, "<OverrideTransformPose>k__BackingField", pose);
            Set(curves, "<Compensation>k__BackingField", new HeldPoseCompensation { Offset = Vector3.up });

            _runner.PlayAnimation(wrapper).Forget();
            Run(0.5f);
            Assert.AreSame(pose, item.Pose);
            Assert.AreEqual(1f, item.Space, 1e-3f);
            Assert.AreEqual(0.5f, item.Override, 1e-3f);
            Assert.AreEqual(1f, item.Compensation.Offset.y, 1e-3f);

            Run(1f);
            Assert.IsNull(item.Pose);
            Assert.AreEqual(0f, item.Space);
            Assert.AreEqual(0f, item.Override);
            Assert.IsTrue(item.Compensation.IsZero);
        }

        [Test]
        public void TogglePropModule_HidesThePropInItsSpan_ScrubbedOrPlayed_AndShowsItWhenTheWrapperEnds()
        {
            var prop = new FakeProp();
            _context.RegisterTarget(AnimationTarget.Prop, prop);
            var toggle = new TogglePropModule();
            Set(toggle, "<Hidden>k__BackingField", new MinMaxFloat(0.25f, 0.5f));
            var wrapper = CurvesOnly("Draw", length: 1f);
            wrapper.Modules.Add(toggle);

            var sampled = _runner.BeginSampling(wrapper);
            sampled.Sample(0.4f);
            Assert.IsFalse(prop.Visible, "inside the span");
            sampled.Sample(0.8f);
            Assert.IsTrue(prop.Visible, "after it");
            sampled.Sample(0.3f);
            Assert.IsFalse(prop.Visible, "scrubbing back");
            sampled.EndSampling();
            Assert.IsTrue(prop.Visible, "shown again when sampling ends");

            _runner.PlayAnimation(wrapper).Forget();
            Run(0.35f);
            Assert.IsFalse(prop.Visible);
            _runner.ForceStopQueuedAnimations();
            Assert.IsTrue(prop.Visible, "a run stopped inside the span leaves the prop shown");
        }

        private static BlendOutModule BlendOut(float from, float to)
        {
            var module = new BlendOutModule();
            Set(module, "<Range>k__BackingField", new MinMaxFloat(from, to));
            return module;
        }

        [Test]
        public void BlendOutModule_CompletesTheRunAtItsStart_FadesOverItsRange_ThenGoes()
        {
            var wrapper = Wrapper("Attack"); // 2 s, blend curve 1 until 0.9
            wrapper.Modules.Add(BlendOut(0.5f, 0.75f));
            var task = _runner.PlayAnimation(wrapper);

            Run(0.95f);
            Assert.AreEqual(UniTaskStatus.Pending, task.Status);
            Assert.AreEqual(1f, _runner.Voices[0].Weight, 1e-3f);

            Run(0.1f);
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status, "done at the range's start");
            Assert.AreEqual(1, _runner.Voices.Count, "still blending out");
            Assert.IsTrue(_runner.Voices[0].IsReleased);

            Run(0.2f); // the middle of the range
            Assert.AreEqual(0.5f, _runner.Voices[0].Weight, 0.06f);
            Run(0.3f);
            Assert.AreEqual(0, _runner.Voices.Count, "gone at the range's end, before the clip's");
        }

        [Test]
        public void BlendOutModule_IsIgnoredByHolds()
        {
            var wrapper = Wrapper("Pose", oneShot: false);
            wrapper.Modules.Add(BlendOut(0.25f, 0.5f));
            var task = _runner.PlayAnimation(wrapper);
            Run(1.5f);
            Assert.AreEqual(UniTaskStatus.Pending, task.Status);
            Assert.AreEqual(1, _runner.Voices.Count);
        }

        private class FakeHands : IHandsIK
        {
            public readonly float[] Weights = { 1f, 1f };
            public void SetGrips(HandGrips grips) { }
            public void SetHandWeight(HandSide side, float weight) => Weights[(int)side] = weight;
            public void SetHandOffset(HandSide side, Vector3 position, Quaternion rotation) { }
            public void SetAimWeight(float? weight) { }
        }

        private AnimationWrapper HandsOff(string name, AnimationCurve leftHand)
        {
            var wrapper = Wrapper(name);
            Set(wrapper.IKCurves, "<Enabled>k__BackingField", true);
            Set(wrapper.IKCurves, "<LeftHandWeightCurve>k__BackingField", leftHand);
            return wrapper;
        }

        [Test]
        public void DrivenWeights_BlendFromTheReplacedVoiceToTheNewOne_AndReturnToRest()
        {
            var hands = new FakeHands();
            _context.IK = hands;
            _runner.PlayAnimation(HandsOff("A", AnimationCurve.Constant(0f, 1f, 0f))).Forget();
            Run(0.5f);
            Assert.AreEqual(0f, hands.Weights[0], 1e-3f);

            _runner.PlayAnimation(HandsOff("B", AnimationCurve.Constant(0f, 1f, 0.8f))).Forget();
            Assert.AreEqual(0f, hands.Weights[0], 1e-3f, "no jump as the new voice starts");
            Run(0.1f); // half of A's 0.2 s crossfade
            Assert.AreEqual(0.4f, hands.Weights[0], 0.08f);
            Run(0.2f);
            Assert.AreEqual(0.8f, hands.Weights[0], 1e-3f);

            _runner.ForceStopQueuedAnimations();
            Assert.AreEqual(1f, hands.Weights[0], "at rest once nothing plays");
        }

        [Test]
        public void BlendOutModule_FadesDrivenWeightsToRest()
        {
            var hands = new FakeHands();
            _context.IK = hands;
            var wrapper = HandsOff("Attack", AnimationCurve.Constant(0f, 1f, 0f));
            wrapper.Modules.Add(BlendOut(0.5f, 0.75f));
            _runner.PlayAnimation(wrapper).Forget();
            Run(0.9f);
            Assert.AreEqual(0f, hands.Weights[0], 1e-3f);
            Run(0.35f);
            Assert.AreEqual(0.5f, hands.Weights[0], 0.06f);
            Run(0.22f);
            Assert.AreEqual(1f, hands.Weights[0], 0.02f, "already there before the voice goes");
        }

        private class FakeCamera : IAnimationTarget
        {
            public Vector3 Position;
            public void ApplyOffset(Vector3 position, Quaternion rotation) => Position = position;
        }

        [Test]
        public void CurveAnimationModule_TakesItsOffsetBack_WhenTheWrapperIsCut()
        {
            var camera = new FakeCamera();
            _context.RegisterTarget(AnimationTarget.Camera, camera);
            var axis = new LoopingCurve();
            Set(axis, "_curve", AnimationCurve.Constant(0f, 1f, 1f));
            var position = new Curve3D();
            Set(position, "_xCurve", axis);
            var part = new CurveSequencePart();
            Set(part, "_target", AnimationTarget.Camera);
            Set(part, "_positionCurve", position);
            Set(part, "_rotationCurve", new Curve3D());
            var module = new CurveAnimationModule();
            Set(module, "_curveSequences", new[] { part });

            var wrapper = CurvesOnly("Bump", length: 1f);
            wrapper.Modules.Add(module);
            _runner.PlayAnimation(wrapper).Forget();
            Run(0.5f);
            Assert.AreEqual(1f, camera.Position.x, 1e-3f);
            _runner.ForceStopQueuedAnimations();
            Assert.AreEqual(0f, camera.Position.x);
        }

        [Test]
        public void NoClipAndNoLength_IsNotPlayable_AndSkipped()
        {
            var wrapper = CurvesOnly("Empty", length: 0f);
            Assert.IsFalse(wrapper.IsPlayable);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("PlayableSequencer.Play"));
            var task = _runner.PlayAnimation(wrapper);
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status);
            Assert.AreEqual(0, _runner.Voices.Count);
        }

        private static void Set(object target, string field, object value)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var info = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (info == null) continue;
                info.SetValue(target, value);
                return;
            }
            Assert.Fail($"No field {field} on {target.GetType().Name}");
        }
    }
}
