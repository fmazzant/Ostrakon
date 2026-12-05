using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>A target as registered on the builder: how to create it and which levels it receives.</summary>
internal sealed record TargetRegistration(Func<IServiceProvider, IOstrakonTarget> Factory, LogLevel MinLevel);
