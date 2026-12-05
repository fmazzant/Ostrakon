namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Marks the asynchronous flow of Ostrakon's background work. Entries logged from that flow
/// (for instance by an HttpClient used inside a target) are ignored, so they cannot loop back.
/// </summary>
internal static class OstrakonContext
{
    private static readonly AsyncLocal<bool> s_internal = new();

    public static bool IsInternal => s_internal.Value;

    /// <summary>Marks the current flow and every flow started from it.</summary>
    public static void MarkInternal() => s_internal.Value = true;
}
