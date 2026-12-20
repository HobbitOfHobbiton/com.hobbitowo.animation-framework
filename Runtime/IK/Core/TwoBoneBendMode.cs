namespace Hobbitowo.IK
{
    /// <summary>Where a <see cref="TwoBoneIK"/>'s middle joint bends.</summary>
    public enum TwoBoneBendMode
    {
        /// <summary>Toward the hint, or along the animated bend plane without one.</summary>
        Hint,
        /// <summary>Toward a direction computed each solve from the body, the animation and the tip's goal rotation (<see cref="NaturalBend"/>); a set hint is only a reference, blended in by its own weight.</summary>
        Natural,
    }
}
