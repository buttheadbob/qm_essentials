#nullable enable
using System.Globalization;
using System.Text.Json;
using EssentialsQuasar.Ui;
using Microsoft.Extensions.Logging;

namespace EssentialsQuasar.Services;

/// <summary>
/// Named snapshots of the Essentials config, kept in Quasar's install folder.
/// Loading a profile fills the config editor; applying it is still the normal
/// server call, so validation and the live apply path are unchanged.
/// </summary>
public sealed class EssentialsConfigProfiles
{
    private sealed class Profile
    {
        public string Name { get; set; } = "";
        public string ConfigJson { get; set; } = "";
        public DateTime UpdatedUtc { get; set; }
    }

    private sealed class FileModel
    {
        public List<Profile> Profiles { get; set; } = [];
    }

    private readonly object sync = new();
    private readonly List<Profile> profiles = [];
    private readonly string path;
    private readonly ILogger<EssentialsConfigProfiles>? log;
    private bool loadFailed;

    public EssentialsConfigProfiles(
        string path,
        ILogger<EssentialsConfigProfiles>? log = null
    )
    {
        this.path = path;
        this.log = log;
        Load();
    }

    public string Path => path;

    /// <summary>Set when the profile file could not be read; empty when it loaded.</summary>
    public string? LoadWarning { get; private set; }

    public IReadOnlyList<string> Names
    {
        get
        {
            lock (sync)
                return profiles
                    .Select(profile => profile.Name)
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList();
        }
    }

    public void Save(string name, JsonElement config)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("A profile name is required.", nameof(name));
        if (config.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("The profile must be a config object.", nameof(config));

        string json = config.GetRawText();
        lock (sync)
        {
            if (loadFailed)
                throw new IOException(
                    LoadWarning ?? "The profile store could not be read; refusing to overwrite it."
                );

            Profile? profile = profiles.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)
            );
            Profile? previous = null;
            if (profile is null)
            {
                profile = new Profile { Name = name };
                profiles.Add(profile);
            }
            else
            {
                previous = new Profile
                {
                    Name = profile.Name,
                    ConfigJson = profile.ConfigJson,
                    UpdatedUtc = profile.UpdatedUtc,
                };
            }

            profile.ConfigJson = json;
            profile.UpdatedUtc = DateTime.UtcNow;

            try
            {
                SaveFileLocked();
            }
            catch
            {
                if (previous is null)
                    profiles.Remove(profile);
                else
                {
                    profile.Name = previous.Name;
                    profile.ConfigJson = previous.ConfigJson;
                    profile.UpdatedUtc = previous.UpdatedUtc;
                }

                throw;
            }

            LoadWarning = null;
            loadFailed = false;
        }
    }

    public JsonElement? Load(string name)
    {
        name = name.Trim();
        string json;
        lock (sync)
        {
            Profile? profile = profiles.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)
            );
            if (profile == null)
                return null;
            json = profile.ConfigJson;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public bool Delete(string name)
    {
        name = name.Trim();
        lock (sync)
        {
            if (loadFailed)
                throw new IOException(
                    LoadWarning ?? "The profile store could not be read; refusing to overwrite it."
                );

            Profile? profile = profiles.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)
            );
            if (profile is null)
                return false;

            profiles.Remove(profile);
            try
            {
                SaveFileLocked();
            }
            catch
            {
                profiles.Add(profile);
                throw;
            }

            LoadWarning = null;
            loadFailed = false;
            return true;
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(path))
                return;

            FileModel model =
                JsonSerializer.Deserialize<FileModel>(
                    File.ReadAllText(path),
                    EssentialsJson.Options
                ) ?? new FileModel();

            List<Profile> loaded = (model.Profiles ?? [])
                .Where(profile =>
                    profile is not null
                    && !string.IsNullOrWhiteSpace(profile.Name)
                    && !string.IsNullOrWhiteSpace(profile.ConfigJson)
                )
                .ToList();

            lock (sync)
            {
                profiles.Clear();
                profiles.AddRange(loaded);
            }
        }
        catch (Exception e)
        {
            log?.LogWarning(e, "Could not read the Essentials config profiles from {Path}", path);
            bool moved = TryMoveAside();
            loadFailed = !moved;
            LoadWarning =
                $"The config profile file {path} could not be read: {e.Message}"
                + (
                    moved
                        ? " The damaged file was moved aside."
                        : " The damaged file could not be moved aside; profile changes are disabled."
                );
        }
    }

    private bool TryMoveAside()
    {
        try
        {
            if (!File.Exists(path))
                return true;

            string damaged =
                path
                + ".bad."
                + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            File.Move(path, damaged);
            return true;
        }
        catch (IOException)
        {
            // Best effort: the load warning says profiles are disabled when this fails.
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort: the load warning says profiles are disabled when this fails.
            return false;
        }
    }

    /// <summary>Writes while <see cref="sync"/> is held, so two admins cannot race.</summary>
    private void SaveFileLocked() =>
        AtomicTextFile.Write(
            path,
            JsonSerializer.Serialize(
                new FileModel { Profiles = profiles },
                EssentialsJson.Options
            )
        );
}
