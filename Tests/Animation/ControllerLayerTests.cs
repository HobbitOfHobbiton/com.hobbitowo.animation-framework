using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Hobbitowo.Animation.Playables;
using NUnit.Framework;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Playables;

namespace Hobbitowo.Animation.Tests
{
    /// <summary>
    /// The runner's bottom layer (<see cref="ControllerLayer"/>): override fades stepped through
    /// <see cref="PlayableRunner.UpdateGraph(float)"/>, crossfades without a dip to the default controller, and parameters
    /// reaching every controller, later ones included.
    /// </summary>
    public class ControllerLayerTests
    {
        private const string Folder = "Assets/";
        private const float Step = 1f / 60f;
        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly int Armed = Animator.StringToHash("Armed");

        private readonly List<string> _paths = new();
        private GameObject _character;
        private PlayableSequencerSettings _settings;
        private PlayableRunner _runner;
        private AnimatorController _a, _b;

        private ControllerLayer Layer => _runner.Controllers;

        [SetUp]
        public void SetUp()
        {
            var defaultController = Controller("Default", withSpeed: true);
            _a = Controller("A", withSpeed: true);
            _b = Controller("B", withSpeed: false);

            _character = new GameObject("Character", typeof(Animator));
            var animator = _character.GetComponent<Animator>();
            animator.runtimeAnimatorController = defaultController;
            _settings = ScriptableObject.CreateInstance<PlayableSequencerSettings>();

            _runner = new PlayableRunner(new PlayableRunnerContext
            {
                Animator = animator,
                DefaultController = defaultController,
                DefaultMask = new AvatarMask(),
                Name = "ControllerLayerTest",
                SequencerSettings = _settings,
            });
        }

        [TearDown]
        public void TearDown()
        {
            _runner?.Destroy();
            Object.DestroyImmediate(_character);
            Object.DestroyImmediate(_settings);
            foreach (var path in _paths) UnityEditor.AssetDatabase.DeleteAsset(path);
            _paths.Clear();
        }

        private AnimatorController Controller(string name, bool withSpeed)
        {
            string path = $"{Folder}__ControllerLayerTest_{name}.controller";
            _paths.Add(path);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            if (withSpeed) controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Armed", AnimatorControllerParameterType.Bool);
            return controller;
        }

        private void Run(float seconds)
        {
            int steps = Mathf.RoundToInt(seconds / Step);
            for (int i = 0; i < steps; i++) _runner.UpdateGraph(Step);
        }

        private float MixerWeight(int input) => Layer.Output.GetInputWeight(input);

        [Test]
        public void Play_BlendsInByTheGraphsDelta_ThenCompletes()
        {
            var play = _runner.PlayBottomOverride(_a, 0.5f);
            Assert.AreEqual(1, Layer.Overrides.Count);
            Assert.AreEqual(0f, Layer.Overrides[0].Weight);

            Run(0.25f);
            Assert.AreEqual(0.5f, Layer.Overrides[0].Weight, 0.02f);
            Assert.AreEqual(0.5f, MixerWeight(1), 0.02f, "the weight reaches the mixer");
            Assert.AreEqual(UniTaskStatus.Pending, play.Status);

            Run(0.3f);
            Assert.AreEqual(1f, Layer.Overrides[0].Weight);
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);
        }

        [Test]
        public void Play_OverAnother_CrossfadesWithoutADip_ThenDropsTheCoveredOne()
        {
            _runner.SetBottomOverride(_a);
            var play = _runner.PlayBottomOverride(_b, 0.5f);
            Assert.AreEqual(2, Layer.Overrides.Count);

            for (int i = 0; i < 29; i++)
            {
                _runner.UpdateGraph(Step);
                Assert.AreEqual(1f, Layer.Overrides[0].Weight, "the one below stays whole while the new one fades in");
            }

            Run(0.1f);
            Assert.AreEqual(1, Layer.Overrides.Count);
            Assert.AreSame(_b, Layer.Overrides[0].Controller);
            Assert.AreEqual(1f, MixerWeight(1));
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);
        }

        [Test]
        public void Stop_FadesOutFromTheCurrentWeight_AndCompletesWhenGone()
        {
            var play = _runner.PlayBottomOverride(_a, 1f);
            Run(0.5f);

            var stop = _runner.StopBottomOverride(1f);
            Assert.IsTrue(Layer.Overrides[0].IsStopping);
            Run(0.4f);
            Assert.AreEqual(0.1f, Layer.Overrides[0].Weight, 0.02f, "down from 0.5, not from 1");
            Assert.AreEqual(UniTaskStatus.Pending, stop.Status);

            Run(0.15f);
            Assert.AreEqual(0, Layer.Overrides.Count);
            Assert.AreEqual(UniTaskStatus.Succeeded, stop.Status);
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status, "an interrupted fade-in ends with the override");
        }

        [Test]
        public void ZeroDurations_ActAtOnce()
        {
            var play = _runner.PlayBottomOverride(_a, 0f);
            Assert.AreEqual(1f, Layer.Overrides[0].Weight);
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);

            var stop = _runner.StopBottomOverride(0f);
            Assert.AreEqual(0, Layer.Overrides.Count);
            Assert.AreEqual(UniTaskStatus.Succeeded, stop.Status);
        }

        [Test]
        public void SetAndForceStop_ActAtOnce_AndEndAwaitedFades()
        {
            var play = _runner.PlayBottomOverride(_a, 1f);
            _runner.SetBottomOverride(_b);
            Assert.AreEqual(1, Layer.Overrides.Count);
            Assert.AreSame(_b, Layer.Overrides[0].Controller);
            Assert.AreEqual(1f, MixerWeight(1));
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);

            play = _runner.PlayBottomOverride(_a, 1f);
            _runner.ForceStopBottomOverride();
            Assert.AreEqual(0, Layer.Overrides.Count);
            Assert.AreEqual(1, Layer.Output.GetInputCount());
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);

            _runner.SetBottomOverride(_a);
            _runner.SetBottomOverride(null);
            Assert.AreEqual(0, Layer.Overrides.Count);
        }

        [Test]
        public void Parameters_ReachEveryController_AndOnesPlayedLater_SkippingThoseWithout()
        {
            _runner.SetFloat(Speed, 2.5f);
            _runner.SetBool(Armed, true);
            _runner.PlayBottomOverride(_a, 0.2f).Forget();
            _runner.PlayBottomOverride(_b, 0.2f).Forget(); // B has no Speed: no warning

            Assert.AreEqual(2.5f, _runner.DefaultControllerPlayable.GetFloat(Speed), 1e-4f);
            Assert.AreEqual(2.5f, Layer.Overrides[0].Playable.GetFloat(Speed), 1e-4f);
            Assert.IsTrue(Layer.Overrides[1].Playable.GetBool(Armed));

            _runner.SetFloat(Speed, 4f);
            Assert.AreEqual(4f, Layer.Overrides[0].Playable.GetFloat(Speed), 1e-4f);
        }

        [Test]
        public void ResetPlayback_KeepsTheOverride_EndsFades_ForgetsParameters()
        {
            _runner.SetFloat(Speed, 3f);
            var play = _runner.PlayBottomOverride(_a, 1f);
            Run(0.3f);

            _runner.ResetPlayback();
            Assert.AreEqual(1, Layer.Overrides.Count);
            Assert.AreEqual(1f, Layer.Overrides[0].Weight);
            Assert.AreEqual(1f, MixerWeight(1));
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);
            Assert.AreEqual(0f, Layer.Overrides[0].Playable.GetFloat(Speed));
            Assert.AreEqual(0f, _runner.DefaultControllerPlayable.GetFloat(Speed));
        }

        [Test]
        public void Destroy_EndsAwaitedFades_AndIsSafeTwice()
        {
            var play = _runner.PlayBottomOverride(_a, 1f);
            _runner.Destroy();
            Assert.AreEqual(UniTaskStatus.Succeeded, play.Status);
            _runner.Destroy();
            _runner.UpdateGraph(Step);
            _runner = null;
        }
    }
}
