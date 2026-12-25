using LionFire.Applications.Hosting;
using LionFire.Dependencies;
using LionFire.ExtensionMethods.Validation;
using LionFire.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace LionFire.Instantiating
{
    public static class ITemplateExtensions
    {
        public static TInstance Create<TInstance>(this ITemplate<TInstance> template, bool inject = true)
            where TInstance : new()
        {
            if (template is IValidatesCreate validates) { validates.Validate().ValidateCreate().EnsureValid(); }

            return (TInstance)ITemplateExtensions.Create((ITemplate)template, typeof(TInstance), inject);
        }

        public static TInstance CreateWithoutValidate<TInstance>(this ITemplate<TInstance> template, bool inject = true)
            where TInstance : new()
            => (TInstance)ITemplateExtensions.Create((ITemplate)template, typeof(TInstance), inject);


        /// <summary>
        /// 
        /// </summary>
        /// <param name="template"></param>
        /// <param name="instanceType"></param>
        /// <param name="inject">Create using ActivatorUtilities.CreateInstance using ServiceProvider (if it is set) from DependencyContext.Current.ServiceProvider</param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public static object Create(this ITemplate template, Type instanceType = null, bool inject = true, IServiceProvider serviceProvider = null)
        {
            var instance = CreateWithoutNotifying(template, instanceType, inject, serviceProvider);
            AddChildren(instance, template);
            (instance as ITemplateInstanceNotifyInstantiated)?.OnInstantiated();
            (instance as ITemplateInstanceNotifyCreated)?.OnCreated();
            return instance;
        }

        /// <summary>For a caller that still has to give the instance its parameters, children or state, and notifies it afterwards.</summary>
        internal static object CreateWithoutNotifying(ITemplate template, Type instanceType = null, bool inject = true, IServiceProvider serviceProvider = null)
        {
            if (instanceType == null)
            {
                var interfaceType = template.GetType().GetInterfaces().Where(t => t.Name == typeof(ITemplate).Name + "`1").FirstOrDefault();
                instanceType = interfaceType.GenericTypeArguments[0];
            }

            var inst = inject && (serviceProvider != null || DependencyContext.Current?.ServiceProvider != null) ? ActivatorUtilities.CreateInstance(serviceProvider ?? DependencyContext.Current.ServiceProvider, instanceType) : Activator.CreateInstance(instanceType);

            var templateInstance = inst as ITemplateInstance;
            if (templateInstance != null)
            {
                templateInstance.SetTemplate(template);
            }

            return inst;
        }

        /// <summary>
        /// Creates and adds the children of an instantiation (if there is one), then those of its template. A child that names a parent
        /// (<see cref="GetParentKey"/>) goes into the child with that key instead, once all the others are there.
        /// </summary>
        /// <exception cref="InvalidOperationException">The template contains itself.</exception>
        internal static void AddChildren(object instance, ITemplate template, IInstantiation instantiation = null)
        {
            // Templates name each other in files, which can come from anybody. A stack overflow would end the whole program.
            RuntimeHelpers.EnsureSufficientExecutionStack();
            var children = new List<IInstantiation>();
            if (instantiation != null && instantiation.HasChildren) children.AddRange(instantiation.Children.Values);
            var ownCount = children.Count;
            if (template is IHierarchicalTemplate { Children: { } templateChildren }) children.AddRange(templateChildren.Values);
            if (children.Count == 0) return;

            if (instance is not IHierarchicalTemplateInstance parent)
            {
                throw new Exception($"Template of type '{template.GetType().Name}' or its instantiation has children, but the instance type '{instance.GetType().Name}' does not implement {typeof(IHierarchicalTemplateInstance).Name}");
            }

            var added = new List<object>();
            for (int i = 0; i < children.Count; i++)
            {
                if (!string.IsNullOrEmpty(children[i].GetParentKey())) continue;
                var childInstance = Create(i);
                parent.Add(childInstance);
                added.Add(childInstance);
            }

            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                var parentKey = child.GetParentKey();
                if (string.IsNullOrEmpty(parentKey)) continue;

                var slot = added.OfType<IHierarchicalTemplateInstance>().FirstOrDefault(c => (c as IParameterizedTemplateInstance)?.Parameters?.Key == parentKey);
                if (slot == null)
                {
                    l.LogError("Child '{child}' of '{template}' is left out: there is no '{parentKey}' to put it in.", child.Template, template, parentKey);
                    continue;
                }
                slot.Add(Create(i));
            }

            object Create(int i)
            {
                if (i < ownCount) return children[i].Create(); // An instantiation can have others of its own template in it
                var within = templatesWithin ??= new(ReferenceEqualityComparer.Instance);
                if (!within.Add(template)) throw new InvalidOperationException($"The template '{template}' contains itself.");
                try { return children[i].Create(); }
                finally { within.Remove(template); }
            }
        }

        /// <summary>The templates whose own children are being created at the moment, each somewhere in another</summary>
        [ThreadStatic] private static HashSet<ITemplate> templatesWithin;

        /// <summary>The key of the sibling that a child belongs in: its own choice, otherwise what its kind of template asks for. Null if it stays where it is.</summary>
        public static string GetParentKey(this IInstantiation child)
        {
            var key = ((child as IParentedTemplateParameters) ?? child.Parameters as IParentedTemplateParameters)?.ParentKey;
            return !string.IsNullOrEmpty(key) ? key : child.Template?.GetType().GetCustomAttribute<DefaultParentKeyAttribute>()?.DefaultParentKey;
        }

        private static readonly ILogger l = Log.Get(typeof(ITemplateExtensions).FullName);

        public static IAppHost InstantiateTemplates(IAppHost appHost) // MOVE to ITemplateAppHostExtensions
        {
            foreach (var tComponent in appHost.Children.OfType<ITemplate>().ToArray())
            {
                var component = tComponent.Create();
                //appHost.Add(component);
                appHost.Replace(tComponent, component);
            }

            return appHost;
        }
    }

}