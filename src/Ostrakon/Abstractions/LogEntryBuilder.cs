using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// A log entry while it is being built, before it becomes an immutable <see cref="LogEntry"/>.
/// Enrichers receive it to add their own properties.
/// </summary>
public sealed class LogEntryBuilder
{
    private const string ScopeProperty = "Scope";

    private readonly Dictionary<string, object?> _properties = new(StringComparer.Ordinal);
    private List<string>? _scopes;

    internal LogEntryBuilder(
        DateTimeOffset timestamp,
        LogLevel level,
        string category,
        EventId eventId,
        string message,
        string? exception)
    {
        Timestamp = timestamp;
        Level = level;
        Category = category;
        EventId = eventId;
        Message = message;
        Exception = exception;
    }

    /// <summary>When the event was logged (UTC).</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>The log level.</summary>
    public LogLevel Level { get; }

    /// <summary>The logger category.</summary>
    public string Category { get; }

    /// <summary>The event id passed to the logger.</summary>
    public EventId EventId { get; }

    /// <summary>The formatted message.</summary>
    public string Message { get; }

    /// <summary>The message template, when available.</summary>
    public string? Template { get; internal set; }

    /// <summary>The exception text, if any.</summary>
    public string? Exception { get; }

    /// <summary>The trace id; set by the default trace enricher from <see cref="System.Diagnostics.Activity.Current"/>.</summary>
    public string? TraceId { get; set; }

    /// <summary>The span id; set by the default trace enricher from <see cref="System.Diagnostics.Activity.Current"/>.</summary>
    public string? SpanId { get; set; }

    /// <summary>The properties collected so far.</summary>
    public IReadOnlyDictionary<string, object?> Properties => _properties;

    /// <summary>
    /// Adds a property unless one with the same name already exists.
    /// Message arguments and scope values therefore win over enrichers.
    /// </summary>
    /// <returns><see langword="true"/> if the property was added.</returns>
    public bool Add(string name, object? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _properties.TryAdd(name, value);
    }

    /// <summary>Adds a property, replacing any existing one with the same name.</summary>
    public void Set(string name, object? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        _properties[name] = value;
    }

    internal void AddScopeText(string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            (_scopes ??= []).Add(text);
        }
    }

    internal LogEntry Build()
    {
        if (_scopes is not null)
        {
            _properties.TryAdd(ScopeProperty, _scopes.ToArray());
        }

        return new LogEntry(
            Timestamp,
            Level,
            Category,
            EventId,
            Message,
            Template,
            _properties,
            Exception,
            TraceId,
            SpanId);
    }
}
