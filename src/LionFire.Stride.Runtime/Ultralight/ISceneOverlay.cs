namespace LionFire.Stride3D.UI;

/// <summary>A component that draws a user interface over the scene, and takes the mouse where it does.</summary>
public interface ISceneOverlay
{
    /// <summary>False where the overlay is transparent: there the mouse belongs to the scene behind it.</summary>
    bool IsPointerOverPage { get; }
}
