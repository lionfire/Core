using System;
using System.Windows.Input;
using LionFire.UI.Commands;

namespace LionFire.Avalon; // RENAME LionFire.UI.Commands

/// <summary>A command made of a method to run, and one that says whether it may run now. Without the second it always may.</summary>
public class LionDelegateCommand(Action<object?> executeMethod, Predicate<object?>? canExecuteMethod) : ICommand
{
    private readonly Action<object?> execute = executeMethod ?? throw new ArgumentNullException(nameof(executeMethod));

    public LionDelegateCommand(Action<object?> executeMethod) : this(executeMethod, null) { }

    public LionDelegateCommand(Action executeMethod, Func<bool> canExecuteMethod) : this(_ => executeMethod(), _ => canExecuteMethod()) { }

    public void Execute(object? parameter) => execute(parameter);

    public bool CanExecute(object? parameter) => canExecuteMethod?.Invoke(parameter) ?? true;

    /// <summary>Which commands can run may change with anything the user does, so the UI framework's command manager tells when to ask again.</summary>
    public event EventHandler? CanExecuteChanged
    {
        add => LionFireCommandManager.RequerySuggested += value;
        remove => LionFireCommandManager.RequerySuggested -= value;
    }

    public void RaiseCanExecuteChanged() => LionFireCommandManager.InvalidateRequerySuggested();
}
