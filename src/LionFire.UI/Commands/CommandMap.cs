using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using LionFire.Avalon;

namespace LionFire.Inputs;

/// <summary>
/// Commands by name. To data binding each command looks like a property of the map, so XAML can say <c>{Binding Commands.Clear}</c>.
/// </summary>
public class CommandMap : CustomTypeDescriptor
{
    protected Dictionary<string, ICommand> Commands { get; } = [];

    public ICommand this[string commandName] => Commands[commandName];

    /// <summary>A command that was there under this name is replaced.</summary>
    public void AddCommand(string commandName, Action<object?> executeMethod) => Commands[commandName] = new LionDelegateCommand(executeMethod);

    /// <inheritdoc cref="AddCommand(string, Action{object?})"/>
    public void AddCommand(string commandName, Action<object?> executeMethod, Predicate<object?>? canExecuteMethod)
        => Commands[commandName] = new LionDelegateCommand(executeMethod, canExecuteMethod);

    public void RemoveCommand(string commandName) => Commands.Remove(commandName);

    #region For data binding

    public override PropertyDescriptorCollection GetProperties() => new([.. Commands.Keys.Select(name => new CommandProperty(name))], readOnly: true);
    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => GetProperties();
    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;

    private sealed class CommandProperty(string name) : PropertyDescriptor(name, null)
    {
        public override Type ComponentType => typeof(CommandMap);
        public override Type PropertyType => typeof(ICommand);
        public override bool IsReadOnly => true;

        public override object? GetValue(object? component)
            => component is CommandMap map ? map[Name] : throw new ArgumentException($"Not a {nameof(CommandMap)}", nameof(component));

        public override bool CanResetValue(object component) => false;
        public override bool ShouldSerializeValue(object component) => false;
        public override void ResetValue(object component) => throw new NotSupportedException();
        public override void SetValue(object? component, object? value) => throw new NotSupportedException();
    }

    #endregion
}
