namespace LionFire.Instantiating;

/// <summary>A template with its own kind of instantiation (parameters), for when it is added to a collection by itself.</summary>
public interface IProvidesInstantiation
{
    /// <returns>An empty instantiation: the caller sets its template and key.</returns>
    IInstantiation CreateInstantiation();
}
