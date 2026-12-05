using OpenTelemetry.Exporter;

namespace Mafesoft.Logging.Ostrakon;

/// <summary>
/// Settings of the OpenTelemetry target. Every setting is optional: what is left out comes from the standard
/// <c>OTEL_EXPORTER_OTLP_*</c> and <c>OTEL_SERVICE_NAME</c> environment variables (set by .NET Aspire for
/// its projects), then from the OTLP defaults.
/// </summary>
public sealed class OpenTelemetryTargetOptions
{
    /// <summary>
    /// The OTLP endpoint, e.g. <c>http://collector:4317</c> (gRPC) or <c>http://collector:4318</c> (HTTP/protobuf).
    /// For HTTP/protobuf, <c>/v1/logs</c> is added when the endpoint has no path.
    /// Default: <c>OTEL_EXPORTER_OTLP_LOGS_ENDPOINT</c> or <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, else <c>http://localhost:4317</c>.
    /// </summary>
    public Uri? Endpoint { get; set; }

    /// <summary>
    /// The OTLP protocol. Default: <c>OTEL_EXPORTER_OTLP_PROTOCOL</c> (<c>grpc</c> or <c>http/protobuf</c>), else
    /// <see cref="OtlpExportProtocol.HttpProtobuf"/> when the endpoint uses port 4318 or ends with <c>/v1/logs</c>,
    /// otherwise <see cref="OtlpExportProtocol.Grpc"/>.
    /// </summary>
    public OtlpExportProtocol? Protocol { get; set; }

    /// <summary>
    /// Headers sent with every export, as <c>key1=value1,key2=value2</c>, e.g. an API key.
    /// Default: <c>OTEL_EXPORTER_OTLP_HEADERS</c> (Aspire puts the dashboard's API key there).
    /// </summary>
    public string? Headers { get; set; }

    /// <summary>
    /// The <c>service.name</c> resource attribute. Default: the <c>OTEL_SERVICE_NAME</c> environment variable,
    /// or the application name.
    /// </summary>
    public string? ServiceName { get; set; }

    /// <summary>How long one export may take, retries included. Default: 10 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
