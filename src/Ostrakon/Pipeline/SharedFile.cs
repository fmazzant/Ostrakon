using System.Text;

namespace Mafesoft.Logging.Ostrakon.Pipeline;

/// <summary>
/// Appends text to a file that other processes may be reading, such as a tail tool or an editor.
/// </summary>
internal static class SharedFile
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Appends <paramref name="text"/>, retrying briefly while another process holds the file.</summary>
    public static void Append(string path, string text, int attempts = 5)
    {
        var bytes = s_utf8.GetBytes(text);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(bytes);
                return;
            }
            catch (IOException) when (attempt < attempts && File.Exists(path))
            {
                // Sharing violation: a reader opened the file without allowing writers. Try again shortly.
                Thread.Sleep(20 * attempt);
            }
        }
    }
}
