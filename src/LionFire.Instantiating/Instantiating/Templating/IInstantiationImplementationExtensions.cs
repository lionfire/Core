#nullable enable
using System;

namespace LionFire.Instantiating;

public static class IInstantiationImplementationExtensions
{
    // RENAME Instantiate
    public static TInstance Create<TInstance>(this IInstantiation template) => (TInstance)template.Create();

    public static object Create(this IInstantiation template, Type? instanceType = null) // RENAME Instantiate
    {
        (template as INotifyInstantiating)?.OnInstantiating(); // May choose the template

        if (template.Template == null) throw new ArgumentNullException($"Missing template.  Reference: {template.RTemplate?.Reference?.ToString() ?? "null"}");
        var result = ITemplateExtensions.CreateWithoutNotifying(template.Template, instanceType);

        if (result  is IParameterizedTemplateInstance pti)
        {
            pti.Parameters = (template as ITemplateParameters) ?? template.Parameters;
        }

        ITemplateExtensions.AddChildren(result, template.Template, template);

        (result as ITemplateInstanceNotifyInstantiated)?.OnInstantiated(); // Has its template, parameters and children by now

        template.InitializationMethod?.Invoke(result);

        // After InitializationMethod, which may give the instance what it needs to accept state.
        if (template.State is { } state && result is IStateful stateful) { stateful.State = state; }

        (result as ITemplateInstanceNotifyCreated)?.OnCreated();

        return result;
    }
}