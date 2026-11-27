using System;
using System.IO;
using VRage.FileSystem;

namespace ServerPlugin.Features.Support;

/// <summary>
/// Where Essentials keeps its files. Everything lives under
/// UserData/Essentials/, so the old root-level Essentials.cfg of qm
/// Essentials and the Sens Essentials folder cannot collide with it.
/// </summary>
public static class PluginPaths
{
    private static string FolderName => ServerIdentity.DataFolderName;
    private static string dataDir;

    /// <summary>The plugin's data folder. Falls back to UserData when it cannot be created.</summary>
    public static string DataDir
    {
        get
        {
            if (dataDir != null)
                return dataDir;

            string userData = MyFileSystem.UserDataPath;
            string candidate = Path.Combine(userData, FolderName);
            try
            {
                Directory.CreateDirectory(candidate);
                dataDir = candidate;
            }
            catch (Exception e)
            {
                ServerPlugin.Plugin.Instance?.Log.Warning(
                    e,
                    "Could not create {0}; using {1} instead",
                    candidate,
                    userData
                );
                dataDir = userData;
            }

            return dataDir;
        }
    }

    public static string ConfigFile => Path.Combine(DataDir, "Essentials.cfg");
    public static string HomesFile => Path.Combine(DataDir, "Essentials.Homes.xml");
    public static string KnownSteamIdsFile => Path.Combine(DataDir, "Essentials.KnownSteamIds.txt");
    public static string ImportReportFile => Path.Combine(DataDir, "Essentials.import-report.txt");
    public static string ImportedDir => Path.Combine(DataDir, "Imported");
    public static string ExportedGridsDir => Path.Combine(DataDir, "ExportedGrids");

    /// <summary>Legacy paths. The test identity keeps them inside its own folder.</summary>
    public static string LegacySensEssentials =>
        ServerIdentity.IsTest
            ? Path.Combine(DataDir, "Legacy", "SensEssentials.cfg")
            : Path.Combine(MyFileSystem.UserDataPath, "SensEssentials", "SensEssentials.cfg");

    public static string LegacySensEssentialsTorchCopy =>
        ServerIdentity.IsTest
            ? Path.Combine(DataDir, "Legacy", "SensEssentials.cfg")
            : Path.Combine(MyFileSystem.UserDataPath, "SensEssentials.cfg");

    /// <summary>The Senxs Utilities config, when an admin copied it into UserData.</summary>
    public static string LegacySenxsUtilities =>
        ServerIdentity.IsTest
            ? Path.Combine(DataDir, "Legacy", "Senxs_UtilitiesConfig.cfg")
            : Path.Combine(MyFileSystem.UserDataPath, "Senxs_UtilitiesConfig.cfg");

    public static string LegacyQmEssentials =>
        ServerIdentity.IsTest
            ? Path.Combine(DataDir, "Legacy", "Essentials.cfg")
            : Path.Combine(MyFileSystem.UserDataPath, "Essentials.cfg");

    /// <summary>The Steam ids Sens Essentials has shown its message of the day to.</summary>
    public static string LegacySensKnownSteamIds =>
        ServerIdentity.IsTest
            ? Path.Combine(DataDir, "Legacy", "SensEssentials.KnownSteamIds.txt")
            : Path.Combine(MyFileSystem.UserDataPath, "SensEssentials", "SensEssentials.KnownSteamIds.txt");

    /// <summary>The grids exported with Sens Essentials.</summary>
    public static string LegacySensExportedGrids =>
        ServerIdentity.IsTest
            ? Path.Combine(DataDir, "Legacy", "SensEssentials.ExportedGrids")
            : Path.Combine(MyFileSystem.UserDataPath, "SensEssentials", "ExportedGrids");

    /// <summary>
    /// Moves the pre-merge homes and known-player files into the new folder the
    /// first time the plugin starts. Existing files in the new folder always win.
    /// The Sens Essentials known-player list is merged into the list here (the union of both), and
    /// its exported grids are copied next to the ones here; the Sens files stay where they are.
    /// Every step can run again at the next start and then finds nothing left to do.
    /// </summary>
    public static void MigrateLegacyFiles(Shared.Logging.IPluginLogger log)
    {
        if (ServerIdentity.IsTest)
        {
            // The test plugin must never move or consume production Essentials files.
            log?.Info("Test identity: legacy file migration is disabled.");
            return;
        }

        MoveIfMissing(Path.Combine(MyFileSystem.UserDataPath, "Essentials.Homes.xml"), HomesFile, log);
        MoveIfMissing(
            Path.Combine(MyFileSystem.UserDataPath, "Essentials.KnownSteamIds.txt"),
            KnownSteamIdsFile,
            log
        );

        // Without its list every player would count as new again: the new-player message and URL
        // would reach the whole server.
        LegacyFileMigration.MergeKnownIds(LegacySensKnownSteamIds, KnownSteamIdsFile, log);
        LegacyFileMigration.CopyMissingFiles(LegacySensExportedGrids, ExportedGridsDir, log);
    }

    private static void MoveIfMissing(string source, string target, Shared.Logging.IPluginLogger log)
    {
        try
        {
            if (File.Exists(source) && !File.Exists(target))
            {
                File.Move(source, target);
                log?.Info("Moved legacy file {0} to {1}", source, target);
            }
        }
        catch (Exception e)
        {
            log?.Warning(e, "Could not move legacy file {0} to {1}", source, target);
        }
    }
}
