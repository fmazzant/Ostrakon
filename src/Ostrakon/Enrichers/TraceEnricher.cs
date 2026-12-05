using System.Diagnostics;

namespace Mafesoft.Logging.Ostrakon.Enrichers;

/// <summary>Sets <c>TraceId</c> and <c>SpanId</c> from <see cref="Activity.Current"/>.</summary>
internal sealed class TraceEnricher : IOstrakonEnricher
{
    public void Enrich(LogEntryBuilder entry)
    {
        var activity = Activity.Current;
        if (activity is null)
        {
            return;
        }

        if (activity.IdFormat == ActivityIdFormat.W3C)
        {
            entry.TraceId ??= activity.TraceId.ToHexString();
            entry.SpanId ??= activity.SpanId.ToHexString();
        }
        else
        {
            entry.TraceId ??= activity.RootId;
            entry.SpanId ??= activity.Id;
        }
    }
}
