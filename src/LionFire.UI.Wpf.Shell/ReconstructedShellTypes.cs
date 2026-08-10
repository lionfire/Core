// Types the LionFire.Avalon shell was written against that exist in NO surviving source - not in
// LionFire.Avalon, not in the net10 tree, not in git history. They are referenced from both the
// net4.8 shell and the net10 rewrite (LionFire.UI.Wpf.Controls/Tabs/WpfTabsView.xaml.cs), so they
// were evidently real and simply never committed.
//
// Reconstructed 2026-08 from their call sites. Shapes are fully determined by usage; naming
// conventions follow the surrounding code.

using System;
using System.Reflection;

namespace LionFire.UI
{
    /// <summary>
    /// Marks a view as the UI for a named entity, so the shell can locate/identify it by key
    /// rather than by type.
    /// </summary>
    /// <remarks>
    /// Call sites: ShellContentPresenter reads <c>attr.Key</c> after
    /// <c>GetCustomAttribute&lt;UIEntityAttribute&gt;()</c> to name a tab and to match the visible
    /// modal against a requested view name; consumers apply it as <c>[UIEntity("SomeName")]</c>.
    /// Hence: single required string Key, class-targeted.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
    public class UIEntityAttribute : Attribute
    {
        public string Key { get; }

        public UIEntityAttribute(string key) => Key = key;
    }

    /// <summary>
    /// Derives stable tab names for view types.
    /// </summary>
    /// <remarks>
    /// Call sites only ever use <c>GetTabNameFromType&lt;T&gt;()</c> to supply a default when no
    /// explicit tab name was given. Prefers the view's <see cref="UIEntityAttribute"/> key so a
    /// view keeps one identity whether it is opened by key or by type, and otherwise falls back to
    /// the type name.
    /// </remarks>
    public static class TabManager
    {
        public static string GetTabNameFromType<T>() => GetTabNameFromType(typeof(T));

        public static string GetTabNameFromType(Type type)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            return type.GetCustomAttribute<UIEntityAttribute>()?.Key ?? type.Name;
        }

        public static string GetTabNameFromType(object obj)
            => obj == null ? null : GetTabNameFromType(obj.GetType());
    }
}
