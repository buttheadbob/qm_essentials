using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using VRage.FileSystem;

namespace E2EHelper;

/// <summary>
/// Writes and inspects a main-branch Essentials.cfg for the import tests. The test identity keeps
/// its files under UserData/EssentialsTest, so nothing here can touch a production install.
/// </summary>
internal static class E2ELegacy
{
    private const string FolderName = "EssentialsTest";
    private const string LegacyFolder = "Legacy";
    private const string ImportedFolder = "Imported";
    private const string FileName = "Essentials.cfg";

    private static string DataFolder => Path.Combine(MyFileSystem.UserDataPath, FolderName);

    internal static string LegacyPath => Path.Combine(DataFolder, LegacyFolder, FileName);

    public static JsonObject Write(string motd)
    {
        string message = string.IsNullOrWhiteSpace(motd)
            ? "Imported from the end-to-end test"
            : motd;
        Directory.CreateDirectory(Path.GetDirectoryName(LegacyPath));
        string xml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>"
            + "<PluginConfig><Motd>"
            + SecurityElement.Escape(message)
            + "</Motd></PluginConfig>";
        string temporary = LegacyPath + ".tmp";
        using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            writer.Write(xml);
        if (File.Exists(LegacyPath))
            File.Replace(temporary, LegacyPath, null);
        else
            File.Move(temporary, LegacyPath);
        return JsonObject.Ok().Str("path", LegacyPath).Bool("legacyExists", File.Exists(LegacyPath));
    }

    public static JsonObject Status()
    {
        string imported = Path.Combine(DataFolder, ImportedFolder);
        List<string> archived = Directory.Exists(imported)
            ? Directory
                .GetFiles(imported, FileName, SearchOption.AllDirectories)
                .Select(path => path.Substring(imported.Length + 1))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToList()
            : new List<string>();
        return JsonObject
            .Ok()
            .Str("path", LegacyPath)
            .Bool("legacyExists", File.Exists(LegacyPath))
            .Strs("archived", archived);
    }
}
