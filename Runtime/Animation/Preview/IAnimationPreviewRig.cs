using System.Collections.Generic;
using System.Threading;
using Hobbitowo.Animation.Playables;
using UnityEngine;

namespace Hobbitowo.Animation.Preview
{
    /// <summary>
    /// A character the animation preview can drive in Edit mode, implemented by the component that animates it in game (on
    /// the prefab's root or below). The preview instantiates the prefab with its scripts asleep — Awake/OnEnable never run —
    /// so the rig builds what its Awake would, and replays its own frame order (graph, IK, camera, held prop) on request.
    /// </summary>
    public interface IAnimationPreviewRig
    {
        /// <summary>Builds the animation runner the preview samples wrappers on, as Awake would.</summary>
        PlayableRunner BeginPreview(CancellationToken token);

        /// <summary>Lets go of everything <see cref="BeginPreview"/> built.</summary>
        void EndPreview();

        /// <summary>
        /// Holds <paramref name="prop"/> (an instance of a held-item prefab the preview made, scripts asleep) as if equipped, at
        /// once; null puts the current one away. Adds the prop's own animations to <paramref name="animations"/> (for picking).
        /// </summary>
        void SetPreviewProp(GameObject prop, List<AnimationPreviewClip> animations);

        /// <summary>Names of the poses a held prop can be in, for picking (<see cref="AnimationPreviewFrame.PropPose"/> is an index into it); empty when there are none.</summary>
        IReadOnlyList<string> PropPoses { get; }

        /// <summary>One frame in the character's own order, after the wrappers were sampled: graph, IK, camera, prop.</summary>
        void EvaluatePreview(in AnimationPreviewFrame frame);

        /// <summary>The first-person camera, placed by the last <see cref="EvaluatePreview"/>; null when the character has none.</summary>
        Camera FirstPersonCamera { get; }
    }

    /// <summary>What a preview frame asks of a rig.</summary>
    public struct AnimationPreviewFrame
    {
        /// <summary>Seconds the animation graph advances; 0 = the sampled moment as it is.</summary>
        public float DeltaTime;
        /// <summary>Seconds IK blends and smoothing run over; <see cref="float.PositiveInfinity"/> = settled.</summary>
        public float SmoothingDeltaTime;
        /// <summary>The view in degrees relative to the character's facing: x = pitch (down positive), y = yaw.</summary>
        public Vector2 Look;
        /// <summary>The held prop's pose, an index into <see cref="IAnimationPreviewRig.PropPoses"/>.</summary>
        public int PropPose;
        /// <summary>How fast the view turns, degrees per second (x = pitch, y = yaw): what drives the prop's sway.</summary>
        public Vector2 LookVelocity;
        /// <summary>The character stands on ground (feet placement on).</summary>
        public bool Grounded;

        /// <summary>Every blend, spring and smoothing lands on its rest state: the start of a simulated window.</summary>
        public bool IsSettled => float.IsPositiveInfinity(SmoothingDeltaTime);

        /// <summary>A moment at rest: nothing advances, everything settled.</summary>
        public static AnimationPreviewFrame Settled(Vector2 look, int propPose) => new()
        {
            DeltaTime = 0f,
            SmoothingDeltaTime = float.PositiveInfinity,
            Look = look,
            PropPose = propPose,
        };

        /// <summary>One simulation step of <paramref name="deltaTime"/> seconds (the graph itself still holds the sampled moment).</summary>
        public static AnimationPreviewFrame Simulated(float deltaTime, Vector2 look, Vector2 lookVelocity, int propPose) => new()
        {
            DeltaTime = 0f,
            SmoothingDeltaTime = deltaTime,
            Look = look,
            LookVelocity = lookVelocity,
            PropPose = propPose,
        };
    }

    /// <summary>A named wrapper a rig or prop offers for previewing (the item's reload...).</summary>
    public readonly struct AnimationPreviewClip
    {
        public readonly string Name;
        public readonly AnimationWrapper Wrapper;

        public AnimationPreviewClip(string name, AnimationWrapper wrapper)
        {
            Name = name;
            Wrapper = wrapper;
        }
    }
}
