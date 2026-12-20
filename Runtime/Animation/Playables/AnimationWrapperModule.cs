using System;

namespace Hobbitowo.Animation.Playables
{
    /// <summary>
    /// A wrapper's extra behaviour over its duration, in two faces, both functions of the wrapper's progress (0..1):
    /// <see cref="Sample"/> = state at a moment (offsets, weights), sampled every frame by playback and at any moment by
    /// editor previews; <see cref="Cross"/> = one-off events (sounds...) fired when playback passes them — by the game every
    /// frame, by previews only while playing, never when jumping to a moment.
    /// Embedded in its <see cref="AnimationWrapper"/> (<c>[SerializeReference]</c>, picked by type in the inspector), so it is
    /// shared by every character playing that wrapper: keep per-character state keyed by the context.
    /// </summary>
    [Serializable]
    public abstract class AnimationWrapperModule
    {
        /// <summary>The wrapper starts playing, or is attached for sampling: resolve targets.</summary>
        public virtual void Begin(PlayableRunnerContext context) { }

        /// <summary>The module's state at <paramref name="progress"/>; must depend on nothing else.</summary>
        public virtual void Sample(PlayableRunnerContext context, float progress) { }

        /// <summary>
        /// Playback went from <paramref name="fromProgress"/> to <paramref name="toProgress"/>: fire the events in
        /// (from, to]. A negative <paramref name="fromProgress"/> = the wrapper just started, events at 0 included.
        /// </summary>
        public virtual void Cross(PlayableRunnerContext context, float fromProgress, float toProgress) { }

        /// <summary>
        /// The wrapper stops applying: a one-shot finished or faded out, it was cut off by a newer one, stopped, a hold was
        /// replaced (a hold keeps its last sampled state until then), or editor sampling ended. Put back what
        /// <see cref="Begin"/>/<see cref="Sample"/> changed (a hidden prop shown again...). Called once per
        /// <see cref="Begin"/>, except when the runner's owner is destroyed: then nothing is touched.
        /// </summary>
        public virtual void End(PlayableRunnerContext context) { }
    }
}
