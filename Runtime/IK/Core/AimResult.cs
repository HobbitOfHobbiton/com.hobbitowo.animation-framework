namespace Hobbitowo.IK
{
    /// <summary>The outcome of an aim solve.</summary>
    public struct AimResult
    {
        /// <summary>The weight actually applied: the goal's weight × the fade.</summary>
        public float Weight;
        /// <summary>Radians between the pointer and the weighted aim direction after the solve: limits that ran out, or passes too few for an offset pointer.</summary>
        public float Error;
    }
}
