using UnityEngine;

namespace Hobbitowo.Animation.Targets
{
    /// <summary>
    /// A held item pose a wrapper can switch to while it plays. What a pose holds is up to the game: derive from this and read
    /// it back in the <see cref="IHeldItemRig"/>.
    /// </summary>
    public abstract class HeldPoseAsset : ScriptableObject
    {
    }
}
