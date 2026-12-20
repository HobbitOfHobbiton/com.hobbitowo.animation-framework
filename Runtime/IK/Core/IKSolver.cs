using System.Collections.Generic;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// One IK step over a character's bones. Solvers never run on their own: an <see cref="IKRig"/> solves its list in order, or
    /// code calls <see cref="Solve"/> exactly where it belongs in the frame. Each solve starts from whatever pose the bones are in
    /// (the animated one, plus earlier solvers), so the order is the design.
    /// </summary>
    public abstract class IKSolver : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float _weight = 1f;

        public float Weight
        {
            get => _weight;
            set => _weight = Mathf.Clamp01(value);
        }

        /// <summary>Everything the solver needs is assigned.</summary>
        public abstract bool IsValid { get; }

        /// <summary>
        /// Enabled on an active GameObject. Unlike <c>isActiveAndEnabled</c> this doesn't depend on <c>OnEnable</c> having run,
        /// which never happens in Edit mode (editor previews solve rigs without entering Play mode).
        /// </summary>
        public bool IsActive => enabled && gameObject.activeInHierarchy;

        /// <summary>Seconds the current solve smooths over (<see cref="Solve(float, float)"/>); infinity = smoothing settled at once.</summary>
        protected float DeltaTime { get; private set; }

        /// <summary>Solves once with <see cref="Weight"/> × <paramref name="weight"/> over this frame's <c>Time.deltaTime</c>; see <see cref="Solve(float, float)"/>.</summary>
        public void Solve(float weight = 1f) => Solve(weight, Time.deltaTime);

        /// <summary>
        /// Solves once with <see cref="Weight"/> × <paramref name="weight"/>; does nothing at zero weight or when not valid. Runs
        /// whether or not the component is enabled — the rig is the one that skips disabled solvers. Smoothing solvers smooth
        /// over <paramref name="deltaTime"/>; <see cref="float.PositiveInfinity"/> lands on the settled result at once (previews).
        /// </summary>
        public void Solve(float weight, float deltaTime)
        {
            if (!IsValid) return;
            DeltaTime = deltaTime;
            float total = _weight * Mathf.Clamp01(weight);
            if (total <= 0f)
            {
                OnSkipped();
                return;
            }
            OnSolve(total);
        }

        protected abstract void OnSolve(float weight);

        /// <summary>Called instead of <see cref="OnSolve"/> at zero weight: undo anything a solve leaves behind that animation may not reset.</summary>
        protected virtual void OnSkipped() { }

        /// <summary>Adds the solvers this one runs itself (so a rig must not run them too).</summary>
        public virtual void GetOwnedSolvers(List<IKSolver> owned) { }

        // Gives the component its enable checkbox.
        protected virtual void OnEnable() { }
    }
}
