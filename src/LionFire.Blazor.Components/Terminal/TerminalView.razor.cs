using DynamicData;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using System.Reactive.Linq;
using System.Reactive.Subjects;

namespace LionFire.Blazor.Components.Terminal;

public partial class TerminalView
{
    [Parameter]
    public LogVM ViewModel { get; set; } = new();

    [Parameter]
    public string? Style { get; set; }

    /// <summary>
    /// Controls the display order without changing the order in which the log view model stores
    /// entries. The default keeps the newest entries at the top.
    /// </summary>
    [Parameter]
    public bool MostRecentFirst { get; set; } = true;

    private IQueryable<LogEntry> OrderedLines
        => LogEntryOrdering.Order(ViewModel.Lines.Items, MostRecentFirst, ViewModel.Reverse).AsQueryable();
}

public static class LogEntryOrdering
{
    public static IEnumerable<LogEntry> Order(
        IEnumerable<LogEntry> entries,
        bool mostRecentFirst,
        bool newestIndexComesFirst = false)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (mostRecentFirst)
        {
            var ordered = entries.OrderByDescending(x => x.Timestamp);
            return newestIndexComesFirst
                ? ordered.ThenBy(x => x.Index)
                : ordered.ThenByDescending(x => x.Index);
        }

        var oldestFirst = entries.OrderBy(x => x.Timestamp);
        return newestIndexComesFirst
            ? oldestFirst.ThenByDescending(x => x.Index)
            : oldestFirst.ThenBy(x => x.Index);
    }

    public static LogEntry? MostRecent(
        IEnumerable<LogEntry> entries,
        bool newestIndexComesFirst = false)
        => Order(entries, mostRecentFirst: true, newestIndexComesFirst)
            .Select(x => (LogEntry?)x)
            .FirstOrDefault();

    public static bool ShouldFollowBottom(bool mostRecentFirst, bool isAtBottom)
        => !mostRecentFirst && isAtBottom;
}

public readonly struct LogEntry
{
    public readonly DateTimeOffset Timestamp;
    public readonly DateTimeOffset LocalTimestamp => Timestamp.ToLocalTime();
    public readonly LogLevel Level;
    public string LevelAbbreviation
            => Level switch
            {
                LogLevel.Trace => "TR",
                LogLevel.Debug => "DB",
                LogLevel.Information => "IN",
                LogLevel.Warning => "WN",
                LogLevel.Error => "ER",
                LogLevel.Critical => "CR",
                _ => "???",
            };

    public readonly string Category;
    public readonly string ShortCategory => Category?.Substring(Category.LastIndexOf('.') + 1) ?? string.Empty;

    public readonly string Text;
    public readonly int Index;

    public LogEntry(DateTimeOffset timestamp, LogLevel level, string text, int index, string category = "")
    {
        Timestamp = timestamp;
        Level = level;
        Category = category;
        Text = text;
        Index = index;
    }
}

public class LogVM : ILogger
{
    #region Parameters

    public int MaxBufferSize { get; set; } = 1000;
    public bool IsEnabled { get; set; } = true;
    public LogLevel LogLevel { get; set; } = LogLevel.Information;

    public bool Reverse { get; set; } = true;

    public TimeSpan Debounce
    {
        get => debounce; set
        {
            if (debounce == value) return;

            debounceSubscription?.Dispose();
            debounceSubscription = null;

            debounce = value;
            if (value != TimeSpan.Zero)
            {
                // Batch, never drop: Throttle kept only the last line of each burst, so most of a busy log vanished.
                debounceSubscription = debouncedChanges
                    .Buffer(value)
                    .Where(batch => batch.Count > 0)
                    .Subscribe(_AppendBatch);
            }
        }
    }
    private TimeSpan debounce;
    IDisposable? debounceSubscription;

    #endregion

    public LogVM()
    {
        Debounce = TimeSpan.FromSeconds(2.0);
    }

    public IObservableCache<LogEntry, int> Lines => sourceCache;
    private SourceCache<LogEntry, int> sourceCache = new SourceCache<LogEntry, int>(x => x.Index);

    int index = 0;
    public void Append(string line, LogLevel logLevel = LogLevel.Information, string category = "")
    {
        if (Debounce == TimeSpan.Zero)
        {
            _Append(line, logLevel, category);
        }
        else
        {
            debouncedChanges.OnNext((line, logLevel, category));
        }
    }
    Subject<(string, LogLevel, string)> debouncedChanges = new();
    private void _AppendBatch(IList<(string Line, LogLevel Level, string Category)> batch)
    {
        sourceCache.Edit(u =>
        {
            foreach (var (line, level, category) in batch)
            {
                u.AddOrUpdate(new LogEntry(DateTimeOffset.UtcNow, level, line, Reverse ? index-- : index++, category));
            }
            TrimOldest(u);
        });
    }

    private void _Append(string line, LogLevel logLevel = LogLevel.Information, string category = "")
    {
        sourceCache.Edit(u =>
        {
            u.AddOrUpdate(new LogEntry(DateTimeOffset.UtcNow, logLevel, line, Reverse ? index-- : index++, category));
            TrimOldest(u);
        });
    }

    /// <summary>Drops the oldest entries beyond <see cref="MaxBufferSize"/>. Index runs down when <see cref="Reverse"/>,
    /// so the oldest entry has the highest index there and the lowest otherwise.</summary>
    private void TrimOldest(ISourceUpdater<LogEntry, int> u)
    {
        var excess = u.Count - MaxBufferSize;
        if (excess <= 0) return;
        var oldest = (Reverse ? u.Items.OrderByDescending(x => x.Index) : u.Items.OrderBy(x => x.Index))
            .Take(excess).Select(x => x.Index).ToList();
        u.RemoveKeys(oldest);
    }

    public void Clear()
    {
        sourceCache.Clear();
    }


    #region ILogger

    void ILogger.Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled) return;
        if (logLevel < LogLevel) return;
        Append(formatter(state, exception), logLevel, this.GetType().FullName!);
    }

    bool ILogger.IsEnabled(LogLevel logLevel)
    {
        if (!IsEnabled) return false;
        return logLevel >= LogLevel;
    }

    IDisposable? ILogger.BeginScope<TState>(TState state)
    {
        throw new NotImplementedException();
    }

    #endregion
}
