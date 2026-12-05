using System.Diagnostics;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Exports entries over OTLP to an OpenTelemetry Collector or any OTLP endpoint.
/// </summary>
/// <remarks>
/// Each batch becomes one OTLP export. The entries keep their own timestamp, level, category, event id,
/// message template, properties (as attributes) and TraceId/SpanId; the exception text goes to the
/// <c>exception.stacktrace</c> attribute. An export that fails throws, so Ostrakon retries the batch and,
/// if it keeps failing, writes it to the fallback file.
/// </remarks>
public sealed class OpenTelemetryTarget : OstrakonTarget
{
    private const string OriginalFormat = "{OriginalFormat}";
    private const string ExceptionStackTrace = "exception.stacktrace";

    private readonly OpenTelemetryTargetOptions _options;
    private readonly string _serviceName;
    private readonly string? _headers;
    private readonly bool _generateInstanceId;
    private readonly Dictionary<string, ILogger> _loggers = new(StringComparer.Ordinal);

    private ILoggerFactory? _factory;
    private BatchLogRecordExportProcessor? _processor;
    private ExportOutcomeHandler? _outcome;

    // The entry being emitted. Writes are never concurrent for one target, and the SDK calls the
    // processors on the thread that logs, so the processor reads it while the entry is emitted.
    private LogEntry? _current;

    /// <summary>Creates an OpenTelemetry target.</summary>
    /// <param name="options">
    /// The settings. Whatever they leave out comes from the standard <c>OTEL_EXPORTER_OTLP_*</c> environment
    /// variables, as set by .NET Aspire, and then from the OTLP defaults (<c>http://localhost:4317</c>, gRPC).
    /// </param>
    public OpenTelemetryTarget(OpenTelemetryTargetOptions? options = null)
        : this(options, applicationName: null, Environment.GetEnvironmentVariable)
    {
    }

    internal OpenTelemetryTarget(OpenTelemetryTargetOptions? options, string? applicationName)
        : this(options, applicationName, Environment.GetEnvironmentVariable)
    {
    }

    internal OpenTelemetryTarget(OpenTelemetryTargetOptions? options, string? applicationName, Func<string, string?> environment)
    {
        _options = options ?? new OpenTelemetryTargetOptions();

        // The signal-specific variables (..._LOGS_...) win over the generic ones, as in every OpenTelemetry SDK.
        string? Variable(string name) => NonEmpty(environment($"OTEL_EXPORTER_OTLP_LOGS_{name}")) ?? NonEmpty(environment($"OTEL_EXPORTER_OTLP_{name}"));

        var protocol = _options.Protocol ?? ParseProtocol(Variable("PROTOCOL"));
        if (_options.Endpoint is { } endpoint)
        {
            Protocol = protocol ?? DefaultProtocol(endpoint);
            Endpoint = EndpointFor(endpoint, Protocol);
        }
        else if (Uri.TryCreate(NonEmpty(environment("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT")), UriKind.Absolute, out var logsEndpoint))
        {
            // The full URL of the logs endpoint: used as it is.
            Protocol = protocol ?? DefaultProtocol(logsEndpoint);
            Endpoint = logsEndpoint;
        }
        else if (Uri.TryCreate(NonEmpty(environment("OTEL_EXPORTER_OTLP_ENDPOINT")), UriKind.Absolute, out var baseEndpoint))
        {
            // The base URL of every signal: HTTP/protobuf adds the logs path to it.
            Protocol = protocol ?? DefaultProtocol(baseEndpoint);
            Endpoint = Protocol == OtlpExportProtocol.HttpProtobuf
                ? new Uri(baseEndpoint.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/v1/logs")
                : baseEndpoint;
        }
        else
        {
            Protocol = protocol ?? OtlpExportProtocol.Grpc;
            Endpoint = EndpointFor(new Uri(Protocol == OtlpExportProtocol.Grpc ? "http://localhost:4317" : "http://localhost:4318"), Protocol);
        }

        _headers = NonEmpty(_options.Headers) ?? Variable("HEADERS");
        _serviceName = NonEmpty(_options.ServiceName)
            ?? NonEmpty(environment("OTEL_SERVICE_NAME"))
            ?? applicationName
            ?? System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name
            ?? "unknown_service";

        // Aspire sets service.instance.id in OTEL_RESOURCE_ATTRIBUTES to tell the replicas apart: keep it.
        _generateInstanceId = !(environment("OTEL_RESOURCE_ATTRIBUTES") ?? "").Contains("service.instance.id=", StringComparison.Ordinal);
    }

    /// <summary>The endpoint the logs are exported to.</summary>
    public Uri Endpoint { get; }

    /// <summary>The OTLP protocol used.</summary>
    public OtlpExportProtocol Protocol { get; }

    /// <inheritdoc />
    public override ValueTask InitializeAsync(CancellationToken ct)
    {
        if (_factory is not null)
        {
            return default;
        }

        var timeout = (int)Math.Clamp(_options.Timeout.TotalMilliseconds, 1, int.MaxValue);
        _outcome = new ExportOutcomeHandler(new SocketsHttpHandler());
        var exporterOptions = new OtlpExporterOptions
        {
            Endpoint = Endpoint,
            Protocol = Protocol,
            TimeoutMilliseconds = timeout,
            HttpClientFactory = () => new HttpClient(_outcome, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan },
        };
        if (_headers is not null)
        {
            exporterOptions.Headers = _headers;
        }

        // Exports happen only when a batch is flushed: the queue and the export batch are large enough
        // for any Ostrakon batch, and the scheduled export is far away.
        _processor = new BatchLogRecordExportProcessor(
            new OtlpLogExporter(exporterOptions),
            maxQueueSize: 65536,
            scheduledDelayMilliseconds: int.MaxValue,
            exporterTimeoutMilliseconds: timeout,
            maxExportBatchSize: 65536);

        var resource = ResourceBuilder.CreateDefault().AddService(_serviceName, autoGenerateServiceInstanceId: _generateInstanceId);
        var processor = _processor;
        _factory = LoggerFactory.Create(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Trace);
            logging.AddOpenTelemetry(o =>
            {
                o.SetResourceBuilder(resource);
                o.IncludeFormattedMessage = true;
                o.IncludeScopes = false;
                o.AddProcessor(new EntryProcessor(this));
                o.AddProcessor(processor);
            });
        });

        return default;
    }

    /// <inheritdoc />
    public override async ValueTask WriteAsync(IReadOnlyList<LogEntry> batch, CancellationToken ct)
    {
        if (_factory is null)
        {
            await InitializeAsync(ct).ConfigureAwait(false);
        }

        if (batch.Count == 0)
        {
            return;
        }

        var exported = _outcome!.Start();
        foreach (var entry in batch)
        {
            _current = entry;
            try
            {
                LoggerFor(entry.Category).Log(entry.Level, entry.EventId, new EntryState(entry), null, static (s, _) => s.Entry.Message);
            }
            finally
            {
                _current = null;
            }
        }

        // ForceFlush starts the export, but returns once the records are taken from the queue, before the
        // request completes: the outcome comes from the HTTP handler. Both block, so they run off the pipeline's thread.
        var processor = _processor!;
        var timeout = _options.Timeout * 2;
        _ = Task.Run(() => processor.ForceFlush((int)Math.Clamp(timeout.TotalMilliseconds, 1, int.MaxValue)), CancellationToken.None);

        string? failure;
        try
        {
            failure = await exported.WaitAsync(timeout, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"The OTLP export to {Endpoint} did not complete within {timeout.TotalSeconds:0.#} s.");
        }

        if (failure is not null)
        {
            throw new InvalidOperationException($"The OTLP export to {Endpoint} failed: {failure}");
        }
    }

    /// <inheritdoc />
    public override async ValueTask FlushAsync(CancellationToken ct)
    {
        if (_processor is { } processor)
        {
            var timeout = (int)Math.Clamp(_options.Timeout.TotalMilliseconds, 1, int.MaxValue);
            await Task.Run(() => processor.ForceFlush(timeout), ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        _factory?.Dispose();
        _factory = null;
        _processor = null;
        _outcome?.Dispose();
        _outcome = null;
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>The service name sent as the <c>service.name</c> resource attribute.</summary>
    public string ServiceName => _serviceName;

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // The values of OTEL_EXPORTER_OTLP_PROTOCOL; http/json is not supported by the .NET exporter.
    private static OtlpExportProtocol? ParseProtocol(string? value) => value?.ToLowerInvariant() switch
    {
        "grpc" => OtlpExportProtocol.Grpc,
        "http/protobuf" => OtlpExportProtocol.HttpProtobuf,
        _ => null,
    };

    internal static OtlpExportProtocol DefaultProtocol(Uri endpoint)
        => endpoint.Port == 4318 || endpoint.AbsolutePath.EndsWith("/v1/logs", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.HttpProtobuf
            : OtlpExportProtocol.Grpc;

    // The exporter uses an endpoint set in code as it is: for HTTP/protobuf it must include the signal path.
    internal static Uri EndpointFor(Uri endpoint, OtlpExportProtocol protocol)
        => protocol == OtlpExportProtocol.HttpProtobuf && endpoint.AbsolutePath is "" or "/"
            ? new Uri(endpoint, "/v1/logs")
            : endpoint;

    private ILogger LoggerFor(string category)
    {
        if (!_loggers.TryGetValue(category, out var logger))
        {
            logger = _factory!.CreateLogger(category);
            _loggers[category] = logger;
        }

        return logger;
    }

    /// <summary>Gives the record the entry's own timestamp and trace context instead of those of the export.</summary>
    private sealed class EntryProcessor(OpenTelemetryTarget owner) : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data)
        {
            if (owner._current is not { } entry)
            {
                return;
            }

            data.Timestamp = entry.Timestamp.UtcDateTime;
            data.TraceId = TryParseTraceId(entry.TraceId);
            data.SpanId = TryParseSpanId(entry.SpanId);
            data.TraceFlags = ActivityTraceFlags.None;
        }

        private static ActivityTraceId TryParseTraceId(string? value)
        {
            if (value is { Length: 32 })
            {
                try
                {
                    return ActivityTraceId.CreateFromString(value);
                }
                catch (ArgumentOutOfRangeException)
                {
                }
            }

            return default;
        }

        private static ActivitySpanId TryParseSpanId(string? value)
        {
            if (value is { Length: 16 })
            {
                try
                {
                    return ActivitySpanId.CreateFromString(value);
                }
                catch (ArgumentOutOfRangeException)
                {
                }
            }

            return default;
        }
    }

    /// <summary>The state logged for an entry: its properties, the template and the exception, as attributes.</summary>
    private sealed class EntryState : IReadOnlyList<KeyValuePair<string, object?>>
    {
        private readonly KeyValuePair<string, object?>[] _items;

        public EntryState(LogEntry entry)
        {
            Entry = entry;
            var items = new List<KeyValuePair<string, object?>>(entry.Properties.Count + 2);
            foreach (var property in entry.Properties)
            {
                items.Add(new(property.Key, Attribute(property.Value)));
            }

            if (entry.Exception is not null)
            {
                items.Add(new(ExceptionStackTrace, entry.Exception));
            }

            if (entry.Template is not null)
            {
                items.Add(new(OriginalFormat, entry.Template));
            }

            _items = [.. items];
        }

        public LogEntry Entry { get; }

        public int Count => _items.Length;

        public KeyValuePair<string, object?> this[int index] => _items[index];

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object?>>)_items).GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        // OTLP has strings, booleans, integers, doubles and arrays of them; anything else is sent as text.
        private static object? Attribute(object? value) => value switch
        {
            null or string or bool or long or int or short or byte or sbyte or ushort or uint or double or float => value,
            string[] or bool[] or long[] or int[] or double[] => value,
            DateTimeOffset d => d.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            DateTime d => d.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };
    }

    /// <summary>
    /// Watches the exporter's HTTP calls to know how the export of a batch ended: the exporter itself
    /// only reports failures to its EventSource.
    /// </summary>
    private sealed class ExportOutcomeHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private TaskCompletionSource<string?> _outcome = NewOutcome();

        /// <summary>
        /// Starts waiting for the next export. The task completes when its request ends: with
        /// <see langword="null"/> on success, or with the reason of the failure.
        /// </summary>
        public Task<string?> Start()
        {
            var outcome = NewOutcome();
            Volatile.Write(ref _outcome, outcome);
            return outcome.Task;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                Complete(Describe(response));
                return response;
            }
            catch (Exception ex)
            {
                Complete($"{ex.GetType().Name}: {ex.Message}");
                throw;
            }
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                var response = base.Send(request, cancellationToken);
                Complete(Describe(response));
                return response;
            }
            catch (Exception ex)
            {
                Complete($"{ex.GetType().Name}: {ex.Message}");
                throw;
            }
        }

        private static TaskCompletionSource<string?> NewOutcome() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        private void Complete(string? failure) => Volatile.Read(ref _outcome).TrySetResult(failure);

        private static string? Describe(HttpResponseMessage response)
        {
            if (!response.IsSuccessStatusCode)
            {
                return $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
            }

            // gRPC errors returned without a body carry grpc-status in the headers.
            return GrpcStatus(response.Headers) is { } status and not "0" ? $"gRPC status {status}" : null;
        }

        private static string? GrpcStatus(HttpResponseHeaders headers)
            => headers.TryGetValues("grpc-status", out var values) ? values.FirstOrDefault() : null;
    }
}
