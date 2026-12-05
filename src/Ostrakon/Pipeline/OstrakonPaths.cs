namespace Mafesoft.Logging.Ostrakon.Pipeline;

internal static class OstrakonPaths
{
    /// <summary>
    /// Resolves relative paths against the application's base directory rather than the current
    /// directory, which for services and scheduled tasks is often a system folder.
    /// </summary>
    public static string Resolve(string path)
        => Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, path));

    /// <summary>Replaces characters that are not valid in file names.</summary>
    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0)
            {
                chars[i] = '_';
            }
        }

        return new string(chars);
    }
}
