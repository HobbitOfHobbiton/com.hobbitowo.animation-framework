using Hobbitowo.Animation.Targets;
using Hobbitowo.Inspector;
using UnityEngine;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// Hides a prop over a span of the wrapper (a sword still sheathed until the hand reaches it...). Sampled, so previews
    /// scrub it; the prop is shown again when the wrapper ends. Targets that can't hide (no <see cref="IPropVisibility"/>) are skipped.
    /// </summary>
    [System.Serializable]
    public class TogglePropModule : AnimationWrapperModule
    {
        [field: SerializeField] public AnimationTarget Target { get; private set; } = AnimationTarget.Prop;

        [field: SerializeField, MinMaxSlider(0f, 1f), Tooltip("Progress (0..1) the prop is hidden in, both ends included; it is visible outside it.")]
        public MinMaxFloat Hidden { get; private set; } = new(0f, 0.3f);

        public override void Sample(PlayableRunnerContext context, float progress)
        {
            if (TryGetProp(context, out var prop)) prop.SetVisible(!Hidden.Contains(progress));
        }

        public override void End(PlayableRunnerContext context)
        {
            if (TryGetProp(context, out var prop)) prop.SetVisible(true);
        }

        // Resolved on every call: the module is shared by every character playing the wrapper.
        private bool TryGetProp(PlayableRunnerContext context, out IPropVisibility prop)
        {
            prop = context.TryGetTarget(Target, out var target) ? target as IPropVisibility : null;
            return prop != null;
        }
    }
}
