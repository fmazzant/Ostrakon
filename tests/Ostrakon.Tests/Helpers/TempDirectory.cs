namespace Ostrakon.Tests.Helpers;

/// <summary>A unique temporary folder, deleted when the test ends.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ostrakon-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Fallback => Combine("fallback");

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public string[] Files(string pattern = "*", string? subfolder = null)
    {
        var folder = subfolder is null ? Path : Combine(subfolder);
        return Directory.Exists(folder)
            ? Directory.GetFiles(folder, pattern).Select(f => System.IO.Path.GetFileName(f)).Order(StringComparer.Ordinal).ToArray()
            : [];
    }

    /// <summary>The lines written to the fallback files of <paramref name="targetName"/>.</summary>
    public string[] FallbackLines(string targetName)
        => Directory.Exists(Fallback)
            ? Directory.GetFiles(Fallback, $"{targetName}-*.jsonl").SelectMany(ReadSharedLines).ToArray()
            : [];

    /// <summary>Reads a file that Ostrakon may be writing at the same time, as a tail tool would.</summary>
    public static string[] ReadSharedLines(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}
