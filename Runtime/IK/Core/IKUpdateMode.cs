namespace Hobbitowo.IK
{
    public enum IKUpdateMode
    {
        /// <summary>The rig solves itself after animation.</summary>
        LateUpdate,
        /// <summary>The owner calls <see cref="IKRig.Solve"/>.</summary>
        Manual,
    }
}
