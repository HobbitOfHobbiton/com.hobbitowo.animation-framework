using UnityEngine;

namespace Hobbitowo.Animation.IK
{
    /// <summary>
    /// What held items and animations ask of a character's hand IK, whatever solves it (the player's <c>PlayerIK</c>). The
    /// character decides the rest: which hand leads, how the arms reach, when it is solved.
    /// </summary>
    public interface IHandsIK
    {
        /// <summary>The held item's grips — the hands go to them; null lets the hands go (blended).</summary>
        void SetGrips(HandGrips grips);

        /// <summary>Animation-driven share of a hand's IK (a wrapper's IK curves); 1 = full, the default.</summary>
        void SetHandWeight(HandSide side, float weight);

        /// <summary>An animated offset of a hand from its grip, in the grip's frame (curve modules).</summary>
        void SetHandOffset(HandSide side, Vector3 position, Quaternion rotation);

        /// <summary>How far the arm turns to aim the empty or loosely held hand at the aim point; null = the character's default.</summary>
        void SetAimWeight(float? weight);
    }
}
