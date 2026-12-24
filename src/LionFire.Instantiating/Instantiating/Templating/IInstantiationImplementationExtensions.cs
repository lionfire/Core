#nullable enable
using System;

namespace LionFire.Instantiating;

public static class IInstantiationImplementationExtensions
{
    // RENAME Instantiate
    public static TInstance Create<TInstance>(this IInstantiation template) => template.Parameters.ToInstantiator().Instantiate<TInstance>();

    public static object Create(this IInstantiation template, Type? instanceType = null) // RENAME Instantiate
    {
        (template as INotifyInstantiating)?.OnInstantiating(); // May choose the template

        if (template.Template == null) throw new ArgumentNullException($"Missing template.  Reference: {template.RTemplate?.Reference?.ToString() ?? "null"}");
        var result = template.Template.Create(instanceType);

        if (result  is IParameterizedTemplateInstance pti)
        {
            pti.Parameters = (template as ITemplateParameters) ?? template.Parameters;
        }

        template.InitializationMethod?.Invoke(result);

        // After InitializationMethod, which may give the instance what it needs to accept state.
        if (template.State is { } state && result is IStateful stateful) { stateful.State = state; }

        return result;
    }
}