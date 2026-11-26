using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using ServerPlugin.Features.Core;
using VRageMath;

namespace ServerPlugin;

// Homes by Steam id. A plain server keeps them all in one file of its own. On a cluster a
// player's homes go wherever the player goes: one file per player in the cluster's shared
// storage, read on every use. A player is on one node at a time, so each file has one writer.
internal static class HomeStore
{
    private static readonly object Sync = new object();
    private static HomeStoreData data;

    private static string Path => PluginPaths.HomesFile;

    // Null on a plain server
    private static string SharedDirectory =>
        EssentialsCluster.SharedDirectory() is string shared
            ? System.IO.Path.Combine(shared, "homes")
            : null;

    public static bool TryAdd(
        ulong steamId,
        string name,
        Vector3D position,
        int maxHomes,
        out string error
    )
    {
        error = null;
        name = NormalizeName(name);
        if (string.IsNullOrWhiteSpace(name))
        {
            error = "Usage: !ess home add <name>";
            return false;
        }

        lock (Sync)
        {
            HomePlayerRecord player = GetOrCreatePlayer(steamId);
            if (player.Homes.Any(home => SameHomeName(home.Name, name)))
            {
                error = $"Home '{name}' already exists.";
                return false;
            }

            if (maxHomes >= 0 && player.Homes.Count >= maxHomes)
            {
                error = $"You have the maximum amount of homes ({maxHomes}).";
                return false;
            }

            player.Homes.Add(
                new HomeLocation
                {
                    Name = name,
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    UpdatedUtc = DateTime.UtcNow,
                }
            );
            player.Deleted?.RemoveAll(home => SameHomeName(home.Name, name));

            Save(player);
            return true;
        }
    }

    public static bool TryRemove(ulong steamId, string name)
    {
        name = NormalizeName(name);
        lock (Sync)
        {
            HomePlayerRecord player = FindPlayer(steamId);
            if (player == null)
                return false;

            HomeLocation home = player.Homes.FirstOrDefault(candidate =>
                SameHomeName(candidate.Name, name)
            );
            if (home == null)
                return false;

            player.Homes.Remove(home);
            player.Deleted ??= new List<DeletedHome>();
            player.Deleted.RemoveAll(candidate => SameHomeName(candidate.Name, name));
            player.Deleted.Add(new DeletedHome { Name = name, RemovedUtc = DateTime.UtcNow });
            Save(player);
            return true;
        }
    }

    public static IReadOnlyList<string> List(ulong steamId)
    {
        lock (Sync)
        {
            HomePlayerRecord player = FindPlayer(steamId);
            return player?.Homes.Select(home => home.Name).OrderBy(name => name).ToList()
                ?? new List<string>();
        }
    }

    public static bool TryGet(ulong steamId, string name, out Vector3D position)
    {
        name = NormalizeName(name);
        lock (Sync)
        {
            HomeLocation home = FindPlayer(steamId)
                ?.Homes.FirstOrDefault(candidate => SameHomeName(candidate.Name, name));
            if (home != null)
            {
                position = new Vector3D(home.X, home.Y, home.Z);
                return true;
            }
        }

        position = default;
        return false;
    }

    /// <summary>Every saved home and tombstone, for Quasar's central store.</summary>
    public static HomeExport ExportAll()
    {
        HomeExport export = new HomeExport();
        lock (Sync)
        {
            if (SharedDirectory is string shared)
            {
                if (!Directory.Exists(shared))
                    return export;

                foreach (string file in Directory.EnumerateFiles(shared, "*.xml"))
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(file);
                    if (!ulong.TryParse(name, out ulong steamId))
                        continue;

                    HomePlayerRecord player = LoadShared(shared, steamId);
                    if (player == null)
                        continue;

                    AddToExport(export, player);
                }
            }
            else
            {
                EnsureLoaded();
                foreach (HomePlayerRecord player in data.Players)
                    AddToExport(export, player);
            }
        }

        return export;
    }

    private static void AddToExport(HomeExport export, HomePlayerRecord player)
    {
        foreach (HomeLocation home in player.Homes ?? new List<HomeLocation>())
        {
            export.Homes.Add(
                new HomeExportItem
                {
                    SteamId = player.SteamId,
                    Name = home.Name,
                    X = home.X,
                    Y = home.Y,
                    Z = home.Z,
                    UpdatedUtc = home.UpdatedUtc,
                }
            );
        }

        foreach (DeletedHome deleted in player.Deleted ?? new List<DeletedHome>())
        {
            export.Deleted.Add(
                new HomeTombstone
                {
                    SteamId = player.SteamId,
                    Name = deleted.Name,
                    RemovedUtc = deleted.RemovedUtc,
                }
            );
        }
    }

    /// <summary>
    /// Merges homes and tombstones from Quasar. A home is added or updated only
    /// when it is newer than the local copy; a tombstone removes a home only when
    /// it is at least as new. Returns how many local homes changed.
    /// </summary>
    public static int ImportAll(
        IEnumerable<HomeExportItem> homes,
        IEnumerable<HomeTombstone> deleted,
        int maxPerPlayer
    )
    {
        int changed = 0;
        lock (Sync)
        {
            Dictionary<ulong, HomePlayerRecord> touched = new Dictionary<ulong, HomePlayerRecord>();

            foreach (HomeTombstone tombstone in deleted ?? Array.Empty<HomeTombstone>())
            {
                HomePlayerRecord player = GetOrCreatePlayer(tombstone.SteamId);
                HomeLocation home = player.Homes.FirstOrDefault(candidate =>
                    SameHomeName(candidate.Name, tombstone.Name)
                );
                if (home == null || home.UpdatedUtc > tombstone.RemovedUtc)
                    continue;

                player.Homes.Remove(home);
                player.Deleted ??= new List<DeletedHome>();
                player.Deleted.RemoveAll(candidate => SameHomeName(candidate.Name, tombstone.Name));
                player.Deleted.Add(
                    new DeletedHome { Name = tombstone.Name, RemovedUtc = tombstone.RemovedUtc }
                );
                touched[tombstone.SteamId] = player;
                changed++;
            }

            foreach (HomeExportItem item in homes ?? Array.Empty<HomeExportItem>())
            {
                HomePlayerRecord player = GetOrCreatePlayer(item.SteamId);
                DeletedHome tombstone = player.Deleted?.FirstOrDefault(candidate =>
                    SameHomeName(candidate.Name, item.Name)
                );
                if (tombstone != null && tombstone.RemovedUtc >= item.UpdatedUtc)
                    continue;

                HomeLocation home = player.Homes.FirstOrDefault(candidate =>
                    SameHomeName(candidate.Name, item.Name)
                );
                if (home == null)
                {
                    if (maxPerPlayer >= 0 && player.Homes.Count >= maxPerPlayer)
                        continue;

                    player.Homes.Add(
                        new HomeLocation
                        {
                            Name = item.Name,
                            X = item.X,
                            Y = item.Y,
                            Z = item.Z,
                            UpdatedUtc = item.UpdatedUtc,
                        }
                    );
                    changed++;
                }
                else if (item.UpdatedUtc > home.UpdatedUtc)
                {
                    home.X = item.X;
                    home.Y = item.Y;
                    home.Z = item.Z;
                    home.UpdatedUtc = item.UpdatedUtc;
                    changed++;
                }

                player.Deleted?.RemoveAll(candidate => SameHomeName(candidate.Name, item.Name));
                touched[item.SteamId] = player;
            }

            foreach (HomePlayerRecord player in touched.Values)
            {
                if (maxPerPlayer >= 0 && player.Homes.Count > maxPerPlayer)
                {
                    foreach (
                        HomeLocation home in player
                            .Homes.OrderBy(candidate => candidate.UpdatedUtc)
                            .Take(player.Homes.Count - maxPerPlayer)
                            .ToList()
                    )
                        player.Homes.Remove(home);
                }

                Save(player);
            }
        }

        return changed;
    }

    private static HomePlayerRecord GetOrCreatePlayer(ulong steamId)
    {
        HomePlayerRecord player = FindPlayer(steamId);
        if (player != null)
            return player;

        player = new HomePlayerRecord { SteamId = steamId };
        if (SharedDirectory == null)
            data.Players.Add(player);
        return player;
    }

    private static HomePlayerRecord FindPlayer(ulong steamId)
    {
        if (SharedDirectory is string shared)
            return LoadShared(shared, steamId);

        EnsureLoaded();
        return data.Players.FirstOrDefault(player => player.SteamId == steamId);
    }

    private static string SharedPath(string shared, ulong steamId) =>
        System.IO.Path.Combine(shared, steamId + ".xml");

    private static HomePlayerRecord LoadShared(string shared, ulong steamId)
    {
        string path = SharedPath(shared, steamId);
        try
        {
            if (!File.Exists(path))
                return null;

            XmlSerializer serializer = new XmlSerializer(typeof(HomePlayerRecord));
            using Stream stream = File.OpenRead(path);
            HomePlayerRecord player = (HomePlayerRecord)serializer.Deserialize(stream);
            player.Homes ??= new List<HomeLocation>();
            player.Deleted ??= new List<DeletedHome>();
            return player;
        }
        catch (Exception ex)
        {
            Plugin.Instance?.Log.Warning(ex, "Failed to load homes: {0}", path);
            return null;
        }
    }

    private static void EnsureLoaded()
    {
        if (data != null)
            return;

        try
        {
            if (File.Exists(Path))
            {
                XmlSerializer serializer = new XmlSerializer(typeof(HomeStoreData));
                using Stream stream = File.OpenRead(Path);
                data = (HomeStoreData)serializer.Deserialize(stream);
                data.Players ??= new List<HomePlayerRecord>();
                foreach (HomePlayerRecord player in data.Players)
                {
                    player.Homes ??= new List<HomeLocation>();
                    player.Deleted ??= new List<DeletedHome>();
                }
                return;
            }
        }
        catch (Exception ex)
        {
            Plugin.Instance?.Log.Warning(ex, "Failed to load home store: {0}", Path);
        }

        data = new HomeStoreData();
    }

    private static void Save(HomePlayerRecord player)
    {
        if (SharedDirectory is string shared)
            SaveShared(shared, player);
        else
            Save();
    }

    // Written under a temporary name and renamed into place: a node reading it never sees half a file
    private static void SaveShared(string shared, HomePlayerRecord player)
    {
        string path = SharedPath(shared, player.SteamId);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(shared);
            XmlSerializer serializer = new XmlSerializer(typeof(HomePlayerRecord));
            using (Stream stream = File.Create(temporary))
                serializer.Serialize(stream, player);
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        catch (Exception ex)
        {
            Plugin.Instance?.Log.Warning(ex, "Failed to save homes: {0}", path);
            try
            {
                File.Delete(temporary);
            }
            catch (IOException) { }
        }
    }

    private static void Save()
    {
        string temporary = Path + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            XmlSerializer serializer = new XmlSerializer(typeof(HomeStoreData));
            using (Stream stream = File.Create(temporary))
                serializer.Serialize(stream, data);

            if (File.Exists(Path))
                File.Replace(temporary, Path, null);
            else
                File.Move(temporary, Path);
        }
        catch (Exception ex)
        {
            Plugin.Instance?.Log.Warning(ex, "Failed to save home store: {0}", Path);
            try
            {
                File.Delete(temporary);
            }
            catch (IOException) { }
        }
    }

    private static string NormalizeName(string name) => name?.Trim();

    private static bool SameHomeName(string left, string right) =>
        string.Equals(left, right, StringComparison.InvariantCultureIgnoreCase);
}

[XmlRoot("Homes")]
public sealed class HomeStoreData
{
    public List<HomePlayerRecord> Players { get; set; } = new List<HomePlayerRecord>();
}

[XmlRoot("Player")]
public sealed class HomePlayerRecord
{
    [XmlAttribute]
    public ulong SteamId { get; set; }

    public List<HomeLocation> Homes { get; set; } = new List<HomeLocation>();

    public List<DeletedHome> Deleted { get; set; } = new List<DeletedHome>();
}

public sealed class HomeLocation
{
    [XmlAttribute]
    public string Name { get; set; }

    [XmlAttribute]
    public double X { get; set; }

    [XmlAttribute]
    public double Y { get; set; }

    [XmlAttribute]
    public double Z { get; set; }

    [XmlAttribute]
    public DateTime UpdatedUtc { get; set; }
}

public sealed class DeletedHome
{
    [XmlAttribute]
    public string Name { get; set; }

    [XmlAttribute]
    public DateTime RemovedUtc { get; set; }
}

/// <summary>Homes and tombstones as the companion exchanges them with Quasar.</summary>
public sealed class HomeExport
{
    public List<HomeExportItem> Homes { get; set; } = new List<HomeExportItem>();
    public List<HomeTombstone> Deleted { get; set; } = new List<HomeTombstone>();
}

public sealed class HomeExportItem
{
    public ulong SteamId { get; set; }
    public string Name { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public DateTime UpdatedUtc { get; set; }
}

public sealed class HomeTombstone
{
    public ulong SteamId { get; set; }
    public string Name { get; set; }
    public DateTime RemovedUtc { get; set; }
}
