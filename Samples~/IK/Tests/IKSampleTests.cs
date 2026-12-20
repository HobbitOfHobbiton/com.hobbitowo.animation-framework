using System.Collections;
using System.Linq;
using Hobbitowo.IK.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Hobbitowo.Animation.Samples.Tests.SampleTestUtility;

namespace Hobbitowo.Animation.Samples.Tests
{
    public class IKSampleTests
    {
        private const string SceneGuid = "b0e0e6080b0740c290e7b4515b935919";

        [UnityTest]
        public IEnumerator Reaches_Looks_AndPlantsTheFootOnTheStep()
        {
            yield return LoadScene(SceneGuid);
            try
            {
                var samples = LoadedScene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<IKSample>()).ToArray();
                IKSample reacher = samples.Single(s => s.Arm), stander = samples.Single(s => s.Feet);
                Assert.IsNotNull(reacher.Look);
                Assert.IsNotNull(reacher.Body);

                // A target within reach, held still.
                reacher.AnimateTarget = false;
                reacher.Target.position = reacher.transform.TransformPoint(new Vector3(0.2f, 1.3f, 0.35f));
                var animator = reacher.GetComponent<Animator>();
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand), head = animator.GetBoneTransform(HumanBodyBones.Head);
                float LookError() => Vector3.Angle(head.rotation * reacher.Look.HeadForward, reacher.Target.position - head.position);

                // The foot over the step (on the character's left), against the one on the ground.
                var standerAnimator = stander.GetComponent<Animator>();
                Transform onStep = standerAnimator.GetBoneTransform(HumanBodyBones.LeftFoot), onGround = standerAnimator.GetBoneTransform(HumanBodyBones.RightFoot);

                reacher.IKEnabled = stander.IKEnabled = false;
                yield return Frames(20);
                float handOff = Vector3.Distance(hand.position, reacher.Target.position), lookOff = LookError();
                float stepOff = onStep.position.y, groundOff = onGround.position.y;

                reacher.IKEnabled = stander.IKEnabled = true;
                yield return Frames(40);
                float handOn = Vector3.Distance(hand.position, reacher.Target.position), lookOn = LookError();
                float stepOn = onStep.position.y, groundOn = onGround.position.y;

                Assert.Less(handOn, 0.02f, $"hand {handOn:F3} m from the target (without IK {handOff:F3})");
                Assert.Less(lookOn, lookOff - 10f, $"look off by {lookOn:F1}° (without IK {lookOff:F1}°)");
                Assert.Greater(stepOn - stepOff, 0.15f, $"the foot over the step rose {stepOn - stepOff:F3} m");
                Assert.Less(Mathf.Abs(groundOn - groundOff), 0.03f, $"the foot on the ground moved {groundOn - groundOff:F3} m");
                AssertUpright(animator, "reaching");
            }
            finally
            {
                UnloadScene();
            }
            yield return null;
        }
    }
}
