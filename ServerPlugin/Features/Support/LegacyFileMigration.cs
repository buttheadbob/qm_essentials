using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Shared.Logging;

namespace ServerPlugin.Features.Support;

/// <summary>
/// Brings the data files of Sens Essentials into this plugin's folder: the list of Steam ids it has
/// shown the message of the day to, and the grids it exported. Nothing is ever overwritten or deleted:
/// the source stays where it is (so going back to the old plugin loses nothing), a file is written
/// under a temporary name and checked before it takes its place, and a second run finds the work
/// done and changes nothing.
/// </summary>
internal static class LegacyFileMigration
{
    /// <summary>
    /// The union of two lists of Steam id lines, as a list of ids written the way this plugin writes
    /// them. The ids already in <paramref name="current"/> come first and keep their order, then the new
    /// ones of <paramref name="incoming"/>. A line that is not a non-zero number is dropped, as the
    /// reader of the file drops it. <paramref name="added"/> is how many ids came from
    /// <paramref name="incoming"/> only.
    /// </summary>
    internal static List<string> MergeSteamIds(
        IEnumerable<string> current,
        IEnumerable<string> incoming,
        out int added
    )
    {
        HashSet<ulong> seen = new HashSet<ulong>();
        List<string> merged = new List<string>();
        foreach (string line in current ?? new string[0])
        {
            if (TryParseId(line, out ulong id) && seen.Add(id))
                merged.Add(id.ToString(CultureInfo.InvariantCulture));
        }

        added = 0;
        foreach (string line in incoming ?? new string[0])
        {
            if (TryParseId(line, out ulong id) && seen.Add(id))
            {
                merged.Add(id.ToString(CultureInfo.InvariantCulture));
                added++;
            }
        }

        return merged;
    }

    /// <summary>
    /// Adds the ids of the Sens Essentials list at <paramref name="source"/> to the list at
    /// <paramref name="target"/>, creating it when it is not there. Returns true when the target changed.
    /// The merged list is written to a temporary file, read back and compared before it replaces the
    /// target, and the source is left alone.
    /// </summary>
    internal static bool MergeKnownIds(string source, string target, IPluginLogger log)
    {
        try
        {
            if (!File.Exists(source))
                return false;

            string[] current = File.Exists(target) ? File.ReadAllLines(target) : new string[0];
            List<string> merged = MergeSteamIds(current, File.ReadAllLines(source), out int added);
            if (added == 0)
                return false;

            WriteLinesAtomically(target, merged);
            log?.Info(
                "Added {0} known Steam id(s) from {1} to {2}; players on that list no longer get the new-player message",
                added,
                source,
                target
            );
            return true;
        }
        catch (Exception e)
        {
            log?.Warning(e, "Could not merge the known Steam ids of {0} into {1}", source, target);
            return false;
        }
    }

    /// <summary>
    /// Copies the files of <paramref name="sourceDirectory"/>, with their folders, that are not yet in
    /// <paramref name="targetDirectory"/>. A file that is already there is never replaced, whether its
    /// size matches or not. Returns how many files were copied.
    /// </summary>
    internal static int CopyMissingFiles(string sourceDirectory, string targetDirectory, IPluginLogger log)
    {
        int copied = 0;
        int different = 0;
        int failed = 0;
        try
        {
            if (!Directory.Exists(sourceDirectory))
                return 0;

            string root = Path.GetFullPath(sourceDirectory);
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                string relative = file
                    .Substring(root.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string destination = Path.Combine(targetDirectory, relative);
                try
                {
                    if (File.Exists(destination))
                    {
                        if (new FileInfo(destination).Length != new FileInfo(file).Length)
                            different++;
                        continue;
                    }

                    CopyAtomically(file, destination);
                    copied++;
                }
                catch (Exception e)
                {
                    failed++;
                    log?.Warning(e, "Could not copy {0} to {1}", file, destination);
                }
            }
        }
        catch (Exception e)
        {
            log?.Warning(e, "Could not read the files in {0}", sourceDirectory);
            return copied;
        }

        if (copied > 0)
            log?.Info("Copied {0} file(s) from {1} to {2}; the originals were left in place", copied, sourceDirectory, targetDirectory);
        if (different > 0)
            log?.Info(
                "{0} file(s) in {1} differ from a file of the same name in {2}; the ones in {2} were kept",
                different,
                sourceDirectory,
                targetDirectory
            );
        if (failed > 0)
            log?.Warning("{0} file(s) in {1} could not be copied; they will be tried again at the next start", failed, sourceDirectory);

        return copied;
    }

    private static bool TryParseId(string line, out ulong id)
    {
        id = 0;
        return line != null
            && ulong.TryParse(line.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out id)
            && id != 0;
    }

    /// <summary>
    /// Writes the lines to a temporary file next to <paramref name="path"/>, reads it back and checks it
    /// against the lines, and only then moves it into place.
    /// </summary>
    private static void WriteLinesAtomically(string path, List<string> lines)
    {
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporary = path + ".tmp";
        StringBuilder text = new StringBuilder();
        foreach (string line in lines)
            text.Append(line).Append(Environment.NewLine);

        byte[] bytes = new UTF8Encoding(false).GetBytes(text.ToString());
        using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }

        try
        {
            List<string> back = MergeSteamIds(File.ReadAllLines(temporary), new string[0], out _);
            if (back.Count != lines.Count)
                throw new IOException("The merged list could not be read back from " + temporary);

            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static void CopyAtomically(string source, string destination)
    {
        string directory = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporary = destination + ".tmp";
        try
        {
            File.Copy(source, temporary, true);
            if (new FileInfo(temporary).Length != new FileInfo(source).Length)
                throw new IOException("The copy of " + source + " is not the same size");

            File.Move(temporary, destination);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // A temporary file that cannot be removed is overwritten by the next run.
        }
        catch (UnauthorizedAccessException)
        {
            // Same: nothing depends on it.
        }
    }
}
