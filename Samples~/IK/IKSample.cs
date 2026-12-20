using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Hobbitowo.IK.Samples
{
    /// <summary>
    /// Plays one looping clip on a humanoid and sets an <see cref="IKRig"/> up on it at runtime, straight from its humanoid
    /// Animator: foot placement, a body that leans after a reaching hand, a look and the reaching right arm, solved in that order
    /// after animation. On your own character you would add the same components in the editor and fill them with their
    /// <i>Setup From Humanoid</i> / <i>Bones From Humanoid</i> context menus; this sample builds them in code so it runs on any
    /// humanoid you drop it on. The rig is created under an "IK" child: select it in Play mode to tune the solvers.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class IKSample : MonoBehaviour
    {
        [SerializeField] private AnimationClip clip;
        [SerializeField, Tooltip("Shown over the character.")] private string label = "IK";
        [SerializeField] private bool ikEnabled = true;

        [Header("Look and reach")]
        [SerializeField, Tooltip("What the character looks at and reaches for.")] private Transform target;
        [SerializeField] private bool look = true;
        [SerializeField] private bool reach = true;
        [SerializeField, Tooltip("Moves the target along a loop in front of the character, partly out of the arm's reach (the body leans after it). Off: drag the target in the Scene view.")]
        private bool animateTarget = true;
        [SerializeField, Tooltip("The loop's centre and half-size, in the character's space.")] private Vector3 loopCentre = new(0.2f, 1.25f, 0.4f);
        [SerializeField] private Vector3 loopSize = new(0.35f, 0.3f, 0.25f);
        [SerializeField, Min(0f)] private float loopSpeed = 0.6f;

        [Header("Feet")]
        [SerializeField, Tooltip("Plants the feet on the colliders under them; the hips lower to the lowest foot.")] private bool footPlacement;

        private PlayableGraph _graph;
        private float _loopTime;

        public IKRig Rig { get; private set; }
        public LookIK Look { get; private set; }
        public TwoBoneIK Arm { get; private set; }
        public BodyPullIK Body { get; private set; }
        public FootPlacementIK Feet { get; private set; }
        public Transform Target => target;

        public bool IKEnabled
        {
            get => ikEnabled;
            set
            {
                ikEnabled = value;
                if (Rig) Rig.Weight = value ? 1f : 0f;
            }
        }

        public bool AnimateTarget
        {
            get => animateTarget;
            set => animateTarget = value;
        }

        private void Awake()
        {
            var animator = GetComponent<Animator>();
            if (!animator.isHuman)
            {
                Debug.LogWarning($"[{nameof(IKSample)}] {name}: needs a humanoid Animator.", this);
                enabled = false;
                return;
            }

            // Set up first: the solvers read the character's axes from the bind pose it is still in, before animation runs.
            BuildRig(animator);
            if (clip) AnimationPlayableUtilities.PlayClip(animator, clip, out _graph);
        }

        private void BuildRig(Animator animator)
        {
            var root = new GameObject("IK").transform;
            root.SetParent(transform, false);
            Rig = root.gameObject.AddComponent<IKRig>(); // solves in LateUpdate, after animation
            Rig.Weight = ikEnabled ? 1f : 0f;

            if (footPlacement)
            {
                Feet = root.gameObject.AddComponent<FootPlacementIK>();
                Feet.SetupFromHumanoid(animator, NewLeg(root, "Left Leg"), NewLeg(root, "Right Leg"));
                Rig.Add(Feet); // the legs are solved by Feet, not by the rig
            }

            if (target && reach)
            {
                Arm = new GameObject("Right Arm").AddComponent<TwoBoneIK>();
                Arm.transform.SetParent(root, false);
                Arm.SetBones(animator, HumanLimb.RightArm);
                Arm.Target.Transform = target;
                Arm.RotationWeight = 0f; // the hand goes to the target but keeps its animated rotation

                // Natural bend: the elbow picks a direction from the chest, the animation and the wrist, so it never flips.
                Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (!chest) chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                Arm.SetBody(chest, transform.rotation);
                Arm.BendMode = TwoBoneBendMode.Natural;

                // The body leans and shifts toward a target past the arm's comfortable reach; solved before the arm.
                Body = root.gameObject.AddComponent<BodyPullIK>();
                Body.Limbs.Add(new BodyPullIK.Limb(Arm));
                Body.Space = transform;
                Body.AxisScale = new Vector3(1f, 0.3f, 1f);
                Body.Lean = animator.GetBoneTransform(HumanBodyBones.Spine);
                Body.MaxLeanAngle = 20f;
                Body.Translate = animator.GetBoneTransform(HumanBodyBones.Hips);
                Body.MaxTranslation = 0.15f;
                Rig.Add(Body);
            }

            if (target && look)
            {
                Look = root.gameObject.AddComponent<LookIK>();
                Look.SetupFromHumanoid(animator);
                Look.Target.Transform = target;
                Rig.Add(Look);
            }

            if (Arm) Rig.Add(Arm); // last, so the spine the look and lean turned carries the shoulder first
        }

        private static TwoBoneIK NewLeg(Transform parent, string objectName)
        {
            var leg = new GameObject(objectName).AddComponent<TwoBoneIK>();
            leg.transform.SetParent(parent, false);
            return leg;
        }

        private void Update()
        {
            if (!target || !animateTarget) return;

            _loopTime += Time.deltaTime * loopSpeed;
            float t = _loopTime * Mathf.PI * 2f;
            var local = new Vector3(Mathf.Sin(t) * loopSize.x, Mathf.Sin(t * 2f) * loopSize.y, Mathf.Cos(t) * loopSize.z);
            target.position = transform.TransformPoint(loopCentre + local);
        }

        private void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        private void OnGUI()
        {
            var camera = Camera.main;
            if (!camera) return;
            Vector3 screen = camera.WorldToScreenPoint(transform.position + Vector3.up * 2.05f);
            if (screen.z <= 0f) return;

            float x = screen.x - 80f, y = Screen.height - screen.y - 12f;
            GUI.Label(new Rect(x, y, 160f, 22f), label, new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter });
            IKEnabled = GUI.Toggle(new Rect(x + 40f, y + 22f, 120f, 20f), ikEnabled, " IK");
            if (target) animateTarget = GUI.Toggle(new Rect(x + 40f, y + 42f, 120f, 20f), animateTarget, " Move target");
        }
    }
}
