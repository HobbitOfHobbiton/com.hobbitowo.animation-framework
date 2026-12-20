using System.Collections.Generic;
using UnityEngine;

namespace Hobbitowo.IK
{
    /// <summary>
    /// Runs a character's IK solvers in a fixed, authored order over the animated pose. <see cref="IKUpdateMode.LateUpdate"/> solves
    /// after animation (execution order <see cref="ExecutionOrder"/>); <see cref="IKUpdateMode.Manual"/> leaves the call to the
    /// owner, for a frame that has to interleave IK with other work (FPP: camera from the head, then items, then hands). A
    /// character can have several rigs for several such points in its frame.
    /// </summary>
    [DefaultExecutionOrder(ExecutionOrder)]
    [AddComponentMenu("Hobbitowo/IK/IK Rig")]
    public class IKRig : MonoBehaviour
    {
        public const int ExecutionOrder = 15000;

        [SerializeField] private IKUpdateMode _updateMode = IKUpdateMode.LateUpdate;
        [SerializeField, Range(0f, 1f)] private float _weight = 1f;
        [SerializeField, Tooltip("Solved top to bottom; disabled ones are skipped. Context menu: Collect Solvers (leaves out solvers another solver runs, e.g. Foot Placement legs).")]
        private List<IKSolver> _solvers = new();

        public IKUpdateMode UpdateMode
        {
            get => _updateMode;
            set => _updateMode = value;
        }

        public float Weight
        {
            get => _weight;
            set => _weight = Mathf.Clamp01(value);
        }

        public IReadOnlyList<IKSolver> Solvers => _solvers;

        public void Add(IKSolver solver)
        {
            if (solver && !_solvers.Contains(solver)) _solvers.Add(solver);
        }

        public void Insert(int index, IKSolver solver)
        {
            if (solver && !_solvers.Contains(solver)) _solvers.Insert(Mathf.Clamp(index, 0, _solvers.Count), solver);
        }

        public bool Remove(IKSolver solver) => _solvers.Remove(solver);

        private void LateUpdate()
        {
            if (_updateMode == IKUpdateMode.LateUpdate) Solve();
        }

        /// <summary>Solves every enabled solver once, in order, scaled by the rig's weight, over this frame's <c>Time.deltaTime</c>.</summary>
        public void Solve() => Solve(Time.deltaTime);

        /// <summary>Solves every enabled solver once, in order, scaled by the rig's weight; smoothing runs over <paramref name="deltaTime"/> (infinity = settled at once).</summary>
        public void Solve(float deltaTime)
        {
            if (_weight <= 0f) return;

            for (int i = 0; i < _solvers.Count; i++)
            {
                IKSolver solver = _solvers[i];
                if (solver && solver.IsActive) solver.Solve(_weight, deltaTime);
            }
        }

#if UNITY_EDITOR
        private void Reset() => CollectSolvers();

        [ContextMenu("Collect Solvers")]
        private void CollectSolvers()
        {
            UnityEditor.Undo.RecordObject(this, "Collect IK Solvers");
            _solvers.Clear();
            GetComponentsInChildren(true, _solvers);
            var owned = new List<IKSolver>();
            foreach (IKSolver solver in _solvers) solver.GetOwnedSolvers(owned);
            _solvers.RemoveAll(owned.Contains);
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif
    }
}
