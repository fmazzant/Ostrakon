using Microsoft.Extensions.Hosting;

namespace Mafesoft.Logging.Ostrakon.Enrichers;

/// <summary>
/// Adds <c>Application</c> (the host's application name, or the entry assembly's name)
/// and <c>Environment</c> (from <see cref="IHostEnvironment"/>, when there is a host).
/// </summary>
internal sealed class ApplicationEnricher(IHostEnvironment? hostEnvironment) : IOstrakonEnricher
{
    private readonly string? _application = ApplicationName(hostEnvironment);
    private readonly string? _environment = hostEnvironment?.EnvironmentName;

    public void Enrich(LogEntryBuilder entry)
    {
        if (_application is not null)
        {
            entry.Add("Application", _application);
        }

        if (_environment is not null)
        {
            entry.Add("Environment", _environment);
        }
    }

    internal static string? ApplicationName(IHostEnvironment? hostEnvironment)
    {
        var name = hostEnvironment?.ApplicationName;
        return string.IsNullOrEmpty(name) ? System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name : name;
    }
}
