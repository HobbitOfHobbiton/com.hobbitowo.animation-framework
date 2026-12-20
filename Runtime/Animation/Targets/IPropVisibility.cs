namespace Hobbitowo.Animation.Targets
{
    /// <summary>
    /// An animation target whose visuals a wrapper can hide (<c>TogglePropModule</c>), resolved by type from the target
    /// registered under its <c>AnimationTarget</c>. Hides only the visuals: whatever runs on the prop keeps running.
    /// </summary>
    public interface IPropVisibility
    {
        void SetVisible(bool visible);
    }
}
