using LionFire.Avalon;
using LionFire.Inputs;
using LionFire.UI.Commands;
using System.ComponentModel;
using System.Windows.Input;
using Xunit;

namespace Commands_;

public class _LionDelegateCommand
{
    [Fact]
    public void ExecutesWithTheParameter()
    {
        object? got = null;
        var command = new LionDelegateCommand(p => got = p);
        Assert.True(command.CanExecute(null));
        command.Execute("ship");
        Assert.Equal("ship", got);
    }

    [Fact]
    public void AsksWhetherItCanExecute()
    {
        var command = new LionDelegateCommand(_ => { }, p => p is int);
        Assert.True(command.CanExecute(1));
        Assert.False(command.CanExecute("one"));

        var allowed = false; var count = 0;
        command = new LionDelegateCommand(() => count++, () => allowed);
        Assert.False(command.CanExecute(null));
        allowed = true;
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        Assert.Equal(1, count);
    }

    [Fact]
    public void NeedsSomethingToExecute()
        => Assert.Equal("executeMethod", Assert.Throws<ArgumentNullException>(() => new LionDelegateCommand((Action<object?>)null!)).ParamName);

    /// <summary>The program's UI framework says when commands may have changed: WPF, or nobody.</summary>
    [Fact]
    public void ListenersGoToTheCommandManager()
    {
        var (add, remove, invalidate) = (LionFireCommandManager.AddRequerySuggested, LionFireCommandManager.RemoveRequerySuggested, LionFireCommandManager.InvalidateRequerySuggested);
        try
        {
            EventHandler? listeners = null;
            LionFireCommandManager.AddRequerySuggested = h => listeners += h;
            LionFireCommandManager.RemoveRequerySuggested = h => listeners -= h;
            LionFireCommandManager.InvalidateRequerySuggested = () => listeners?.Invoke(null, EventArgs.Empty);

            var map = new CommandMap();
            map.AddCommand("Go", _ => { });
            var mine = new LionDelegateCommand(_ => { });
            foreach (var command in new[] { mine, map["Go"] })
            {
                var heard = 0;
                void Listen(object? sender, EventArgs e) => heard++;
                command.CanExecuteChanged += Listen;
                mine.RaiseCanExecuteChanged();
                Assert.Equal(1, heard);
                command.CanExecuteChanged -= Listen;
                mine.RaiseCanExecuteChanged();
                Assert.Equal(1, heard);
            }
        }
        finally
        {
            (LionFireCommandManager.AddRequerySuggested, LionFireCommandManager.RemoveRequerySuggested, LionFireCommandManager.InvalidateRequerySuggested) = (add, remove, invalidate);
        }
    }
}

public class _CommandMap
{
    static CommandMap Map(List<string> log)
    {
        var map = new CommandMap();
        map.AddCommand("Clear", p => log.Add($"Clear {p}"));
        map.AddCommand("Register", p => log.Add($"Register {p}"), p => p is string);
        return map;
    }

    [Fact]
    public void FindsCommandsByName()
    {
        var log = new List<string>();
        var map = Map(log);
        map["Clear"].Execute(1);
        Assert.True(map["Clear"].CanExecute(null));
        Assert.True(map["Register"].CanExecute("key"));
        Assert.False(map["Register"].CanExecute(null));
        Assert.Equal(["Clear 1"], log);
        Assert.Throws<KeyNotFoundException>(() => map["clear"]);
    }

    [Fact]
    public void ACommandCanBeReplacedAndRemoved()
    {
        var log = new List<string>();
        var map = Map(log);
        map.AddCommand("Clear", _ => log.Add("other"));
        map["Clear"].Execute(null);
        Assert.Equal(["other"], log);

        map.RemoveCommand("Clear");
        map.RemoveCommand("never there");
        Assert.Throws<KeyNotFoundException>(() => map["Clear"]);
    }

    [Fact]
    public void NeedsSomethingToExecute() => Assert.Throws<ArgumentNullException>(() => new CommandMap().AddCommand("Clear", null!));

    /// <summary>This is how a binding such as {Binding Commands.Clear} finds a command.</summary>
    [Fact]
    public void HasAPropertyForEachCommand()
    {
        var log = new List<string>();
        var map = Map(log);
        var properties = TypeDescriptor.GetProperties(map);
        Assert.Equal(["Clear", "Register"], properties.Cast<PropertyDescriptor>().Select(p => p.Name));

        var clear = properties["Clear"]!;
        Assert.Same(map["Clear"], clear.GetValue(map));
        Assert.Equal(typeof(ICommand), clear.PropertyType);
        Assert.True(clear.IsReadOnly);
        Assert.False(clear.CanResetValue(map));
        Assert.False(clear.ShouldSerializeValue(map));

        map.RemoveCommand("Clear");
        Assert.Null(TypeDescriptor.GetProperties(map)["Clear"]);
        Assert.Empty(TypeDescriptor.GetProperties(new CommandMap()));
    }

    [Fact]
    public void APropertyGivesTheCommandThatTheMapHasNow()
    {
        var map = Map([]);
        var clear = TypeDescriptor.GetProperties(map)["Clear"]!;
        map.AddCommand("Clear", _ => { });
        Assert.Same(map["Clear"], clear.GetValue(map));
        Assert.Throws<ArgumentException>(() => clear.GetValue("no map"));
    }
}
