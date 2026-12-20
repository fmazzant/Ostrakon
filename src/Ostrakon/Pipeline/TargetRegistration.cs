using Microsoft.Extensions.Logging;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>A target as registered on the builder: how to create it and which levels it receives.</summary>
internal sealed record TargetRegistration(Func<IServiceProvider, IOstrakonTarget> Factory, LogLevel MinLevel);

/// <summary>
/// The targets of one key of <c>Logging:Ostrakon</c>, with the signature of its settings: when a reload of the
/// configuration gives a key another signature, its targets are replaced.
/// </summary>
internal sealed record ConfiguredTargets(string Signature, IReadOnlyList<TargetRegistration> Registrations);
