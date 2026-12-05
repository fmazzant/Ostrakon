using Mafesoft.Logging.Ostrakon.Pipeline;
using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Turns a log call into an immutable <see cref="LogEntry"/>, enriches it and enqueues it.
/// The only part of Ostrakon that runs on the calling thread.
/// </summary>
internal sealed class OstrakonLogger(string category, OstrakonLoggerProvider provider) : ILogger
{
    private const string OriginalFormat = "{OriginalFormat}";

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => provider.ScopeProvider?.Push(state);

    // Levels are filtered by Microsoft.Extensions.Logging (Logging:LogLevel) before reaching this logger.
    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        // Logs produced while a target writes (e.g. by HttpClient) would loop back into Ostrakon.
        if (!IsEnabled(logLevel) || OstrakonContext.IsInternal)
        {
            return;
        }

        string message;
        try
        {
            message = formatter(state, exception);
        }
        catch (Exception ex)
        {
            message = $"(message formatting failed: {ex.Message})";
        }

        var entry = new LogEntryBuilder(
            DateTimeOffset.UtcNow,
            logLevel,
            category,
            eventId,
            message,
            exception?.ToString());

        // Scopes first, outermost to innermost, so inner scopes override outer ones.
        provider.ScopeProvider?.ForEachScope(static (scope, builder) => AddScope(scope, builder), entry);

        // Message arguments override scope values.
        AddState(state, entry);

        foreach (var enricher in provider.Enrichers)
        {
            try
            {
                enricher.Enrich(entry);
            }
            catch (Exception ex)
            {
                SelfLog.Write($"Enricher '{enricher.GetType().Name}' failed.", ex);
            }
        }

        provider.Pipeline.Enqueue(entry.Build());
    }

    private static void AddState<TState>(TState state, LogEntryBuilder entry)
    {
        if (state is IReadOnlyList<KeyValuePair<string, object?>> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                AddPair(list[i], entry);
            }
        }
        else if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            foreach (var pair in pairs)
            {
                AddPair(pair, entry);
            }
        }
    }

    private static void AddPair(KeyValuePair<string, object?> pair, LogEntryBuilder entry)
    {
        if (pair.Key == OriginalFormat)
        {
            entry.Template = pair.Value as string;
        }
        else
        {
            entry.Set(pair.Key, pair.Value);
        }
    }

    private static void AddScope(object? scope, LogEntryBuilder entry)
    {
        if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            foreach (var pair in pairs)
            {
                switch (pair.Key)
                {
                    case OriginalFormat:
                        break;

                    // Added by Microsoft.Extensions.Logging's activity tracking: they have their own fields.
                    case "TraceId":
                        entry.TraceId = pair.Value?.ToString();
                        break;
                    case "SpanId":
                        entry.SpanId = pair.Value?.ToString();
                        break;

                    default:
                        entry.Set(pair.Key, pair.Value);
                        break;
                }
            }
        }
        else if (scope is not null)
        {
            entry.AddScopeText(scope.ToString());
        }
    }
}
