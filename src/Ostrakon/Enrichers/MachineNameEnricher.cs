namespace Mafesoft.Logging.Ostrakon.Enrichers;

/// <summary>Adds <c>MachineName</c>.</summary>
internal sealed class MachineNameEnricher : IOstrakonEnricher
{
    private static readonly string s_machineName = Environment.MachineName;

    public void Enrich(LogEntryBuilder entry) => entry.Add("MachineName", s_machineName);
}
