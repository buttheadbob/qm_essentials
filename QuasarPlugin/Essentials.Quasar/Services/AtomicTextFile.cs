#nullable enable
using System.Text;

namespace EssentialsQuasar.Services;

/// <summary>
/// Writes a text file through a unique temp file in the same folder, then
/// replaces the destination. A crash or full disk leaves the old file intact.
/// </summary>
internal static class AtomicTextFile
{
    public static void Write(string path, string text)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (FileStream stream = new(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None
            ))
            using (StreamWriter writer = new(stream, new UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (IOException)
            {
                // The replace already succeeded or the failure is being reported.
            }
            catch (UnauthorizedAccessException)
            {
                // The replace already succeeded or the failure is being reported.
            }
        }
    }
}
