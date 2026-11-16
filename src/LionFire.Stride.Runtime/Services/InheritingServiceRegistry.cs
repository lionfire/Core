#nullable enable
using Stride.Core;
using Stride.Core.Annotations;

namespace LionFire.Stride_.Core;

public class InheritingServiceRegistry : IServiceRegistry
{
    #region Dependencies

    public IServiceRegistry Parent { get; }

    #endregion

    #region Components

    protected ServiceRegistry Self { get; } = new();

    #endregion

    #region Lifecycle

    public InheritingServiceRegistry(IServiceRegistry parent)
    {
        Parent = parent;
    }

    #endregion


    #region Methods

    public void AddService<T>([NotNull] T service) where T : class => Self.AddService<T>(service);
    public void RemoveService<T>() where T : class => Self.RemoveService<T>();
    public bool RemoveService<T>(T serviceObject) where T : class => Self.RemoveService(serviceObject);

    public T GetService<T>() where T : class => Self.GetService<T>() ?? Parent.GetService<T>();

    /// <summary>
    /// Returns the service from this registry or its parent; otherwise creates it here, passing this
    /// registry so the new service can resolve the parent's services too.
    /// </summary>
    public T GetOrCreate<T>() where T : class, IService
    {
        var existing = GetService<T>();
        if (existing is not null) return existing;

        var created = (T)T.NewInstance(this);
        Self.AddService(created);
        return created;
    }
    //public object? GetService(Type type) => Self.GetService(type) ?? Parent.GetService(type);

    #endregion

    #region Events

    public event EventHandler<ServiceEventArgs> ServiceAdded { add { Self.ServiceAdded += value; } remove { Self.ServiceAdded -= value; } }
    public event EventHandler<ServiceEventArgs> ServiceRemoved { add { Self.ServiceRemoved += value; } remove { Self.ServiceRemoved -= value; } }
    
    #endregion
}
