#nullable enable
using System.Globalization;
using System.Text.Json;
using EssentialsQuasar.Discord;
using EssentialsQuasar.Ui;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Discord;
using Quasar.Plugin.Abstractions.Operations;
using Quasar.Plugin.Abstractions.Security;

namespace EssentialsQuasar.Services;

/// <summary>
/// The browser SDK operations the Quasar 1.7 page calls. The page runs in the
/// browser; the companion channel, files and Discord stay in the worker, so every
/// request is authorized and audited here.
/// </summary>
public static class EssentialsUiOperations
{
    private const long MaximumJsonUploadBytes = 8L * 1024 * 1024;
    private const int MaximumServerIdLength = 256;
    private const int MaximumProfileNameLength = 128;
    private const int MaximumPlayerNameLength = 128;
    private const int MaximumHomeNameLength = 128;
    private const int MaximumCommandLength = 4000;
    private const int MaximumPathLength = 4096;
    private const int MaximumLogEntryLength = 10000;

    public static void Register(IServiceCollection services, QuasarPluginContext context)
    {
        string plugin = context.PluginId;

        services.AddQuasarOperation<EmptyPayload, ServerListResponse>(
            plugin,
            EssentialsOperations.Servers,
            [QuasarPolicyNames.CanView],
            (caller, _, _) => Task.FromResult(Servers(caller)),
            Read("Lists the Essentials servers connected to Quasar.")
        );

        services.AddQuasarOperation<ServerIdRequest, StateResponse>(
            plugin,
            EssentialsOperations.State,
            [QuasarPolicyNames.CanEditConfigs],
            StateAsync,
            Read(
                "Reads one server's status, config schema, config values, config profile names and central homes counts.",
                TimeSpan.FromSeconds(60)
            )
        );

        services.AddQuasarUpload<ConfigApplyUploadRequest, MessageResponse>(
            plugin,
            EssentialsOperations.ConfigApply,
            [QuasarPolicyNames.CanEditConfigs],
            MaximumJsonUploadBytes,
            async (caller, request, stream, token) =>
            {
                JsonElement config = await ReadUploadedJsonAsync(stream, token);
                return new QuasarUpload<MessageResponse>(
                    commitToken => ApplyConfigAsync(caller, request.ServerId, config, commitToken)
                );
            },
            Change(
                "Validates and applies a complete Essentials config on one connected server.",
                TimeSpan.FromSeconds(60)
            )
        );

        services.AddQuasarOperation<ServerIdRequest, ConfigCheckResponse>(
            plugin,
            EssentialsOperations.ConfigCheck,
            [QuasarPolicyNames.CanEditConfigs],
            ConfigCheckAsync,
            Read(
                "Validates the live Essentials config of one connected server and returns its problems."
            )
        );

        services.AddQuasarOperation<EmptyPayload, ProfilesResponse>(
            plugin,
            EssentialsOperations.ProfilesList,
            [QuasarPolicyNames.CanEditConfigs],
            (caller, _, _) =>
            {
                EssentialsConfigProfiles profiles = Profiles(caller);
                return Task.FromResult(
                    new ProfilesResponse
                    {
                        Names = profiles.Names.ToList(),
                        Warning = profiles.LoadWarning ?? "",
                    }
                );
            },
            Read("Lists the named Essentials config profiles saved beside the Quasar install.")
        );

        services.AddQuasarUpload<ProfileSaveUploadRequest, ProfilesResponse>(
            plugin,
            EssentialsOperations.ProfilesSave,
            [QuasarPolicyNames.CanEditConfigs],
            MaximumJsonUploadBytes,
            async (caller, request, stream, token) =>
            {
                JsonElement config = await ReadUploadedJsonAsync(stream, token);
                return new QuasarUpload<ProfilesResponse>(
                    commitToken => Task.FromResult(SaveProfile(caller, request.Name, config, commitToken))
                );
            },
            Change("Saves a config value object as a named profile beside the Quasar install.")
        );

        services.AddQuasarOperation<ProfileLoadRequest, ProfileLoadResponse>(
            plugin,
            EssentialsOperations.ProfilesLoad,
            [QuasarPolicyNames.CanEditConfigs],
            LoadProfile,
            Read(
                "Reads a saved config profile so the editor can show it without applying it."
            )
        );

        services.AddQuasarOperation<ProfileDeleteRequest, ProfilesResponse>(
            plugin,
            EssentialsOperations.ProfilesDelete,
            [QuasarPolicyNames.CanEditConfigs],
            DeleteProfile,
            Change("Deletes a saved config profile.")
        );

        services.AddQuasarOperation<ServerIdRequest, AutomationSnapshotDto>(
            plugin,
            EssentialsOperations.AutomationRead,
            [QuasarPolicyNames.CanEditConfigs],
            AutomationAsync,
            Read(
                "Reads the auto-command trigger, schedule and running-run snapshot of one server."
            )
        );

        services.AddQuasarOperation<HomesListRequest, HomesListResponse>(
            plugin,
            EssentialsOperations.HomesList,
            [QuasarPolicyNames.CanEditConfigs],
            HomesListAsync,
            Read("Lists one player's homes on a connected server.")
        );

        services.AddQuasarOperation<HomeDeleteRequest, MessageResponse>(
            plugin,
            EssentialsOperations.HomesDelete,
            [QuasarPolicyNames.CanControlServers],
            HomesDeleteAsync,
            Change("Deletes one home of one player on a connected server.")
        );

        services.AddQuasarOperation<HomesPlayerRequest, MessageResponse>(
            plugin,
            EssentialsOperations.HomesClear,
            [QuasarPolicyNames.CanControlServers],
            HomesClearAsync,
            Change("Deletes every home of one player on a connected server.")
        );

        services.AddQuasarOperation<ServerIdRequest, MessageResponse>(
            plugin,
            EssentialsOperations.HomesBackup,
            [QuasarPolicyNames.CanEditConfigs],
            HomesBackupAsync,
            Change(
                "Exports every home from a connected server and saves it beside the Quasar install.",
                TimeSpan.FromSeconds(60)
            )
        );

        services.AddQuasarOperation<ServerIdRequest, MessageResponse>(
            plugin,
            EssentialsOperations.HomesRestore,
            [QuasarPolicyNames.CanEditConfigs],
            HomesRestoreAsync,
            Change(
                "Imports the saved homes backup into a connected server without deleting its other homes.",
                TimeSpan.FromSeconds(60)
            )
        );

        services.AddQuasarOperation<LogsDrainRequest, LogsDrainResponse>(
            plugin,
            EssentialsOperations.LogsDrain,
            [QuasarPolicyNames.CanControlServers],
            LogsDrainAsync,
            Change(
                "Removes buffered Essentials log entries from one server and returns them for preview or posting.",
                TimeSpan.FromSeconds(60)
            )
        );

        services.AddQuasarUpload<LogsPostUploadRequest, LogsPostResponse>(
            plugin,
            EssentialsOperations.LogsPost,
            [QuasarPolicyNames.CanControlServers],
            MaximumJsonUploadBytes,
            async (caller, request, stream, token) =>
            {
                LogsPostBody body;
                try
                {
                    body =
                        await JsonSerializer.DeserializeAsync<LogsPostBody>(
                            stream,
                            EssentialsJson.Options,
                            token
                        ) ?? new LogsPostBody();
                }
                catch (JsonException)
                {
                    throw new QuasarOperationException(
                        400,
                        "The uploaded log entries are not valid JSON."
                    );
                }

                return new QuasarUpload<LogsPostResponse>(
                    commitToken => LogsPostAsync(caller, request.ServerId, body.Entries, commitToken)
                );
            },
            Change(
                "Posts already drained Essentials log entries to the server's first configured Discord log channel.",
                TimeSpan.FromSeconds(120)
            )
        );

        services.AddQuasarOperation<ServerIdRequest, ImportSourcesResponse>(
            plugin,
            EssentialsOperations.ImportSources,
            [QuasarPolicyNames.CanEditConfigs],
            ImportSourcesAsync,
            Read("Finds legacy Essentials config files on one connected server.")
        );

        services.AddQuasarOperation<ImportPathRequest, ImportResultDto>(
            plugin,
            EssentialsOperations.ImportCheck,
            [QuasarPolicyNames.CanEditConfigs],
            (caller, request, token) => ImportAsync(caller, "import.check", request, token),
            Read("Checks a legacy Essentials config on one server without importing it.")
        );

        services.AddQuasarOperation<ImportPathRequest, ImportResultDto>(
            plugin,
            EssentialsOperations.ImportApply,
            [QuasarPolicyNames.CanControlServers],
            (caller, request, token) => ImportAsync(caller, "import.apply", request, token),
            Change(
                "Imports a checked legacy Essentials config on one server and archives the old file.",
                TimeSpan.FromSeconds(120)
            )
        );

        services.AddQuasarOperation<ServerIdRequest, CommandsListResponse>(
            plugin,
            EssentialsOperations.CommandsList,
            [QuasarPolicyNames.CanView],
            CommandsListAsync,
            Read("Lists the registered Essentials commands and their permission levels.")
        );

        services.AddQuasarOperation<CommandRunRequest, CommandRunResponse>(
            plugin,
            EssentialsOperations.CommandsRun,
            [QuasarPolicyNames.CanControlServers],
            CommandsRunAsync,
            Change(
                "Runs one Essentials command as the server console on a connected server.",
                TimeSpan.FromSeconds(60)
            )
        );
    }

    private static QuasarOperationMetadata Read(
        string description,
        TimeSpan? deadline = null
    ) =>
        new()
        {
            Effect = QuasarOperationEffect.Read,
            Reversal = QuasarReversal.NothingToReverse,
            Deadline = deadline,
            Description = description,
        };

    private static QuasarOperationMetadata Change(
        string description,
        TimeSpan? deadline = null
    ) =>
        new()
        {
            Effect = QuasarOperationEffect.Change,
            Deadline = deadline,
            Description = description,
        };

    private static ServerListResponse Servers(QuasarOperationContext caller) =>
        new()
        {
            Servers = Companion(caller)
                .GetServers()
                .Select(server => new ServerInfoDto
                {
                    ServerId = server.ServerId,
                    DisplayName = server.DisplayName,
                    ClusterId = server.ClusterId,
                    ClusterSlot = server.ClusterSlot,
                })
                .ToList(),
        };

    private static async Task<StateResponse> StateAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        try
        {
            return await ReadStateAsync(caller, serverId, token);
        }
        catch (InvalidOperationException e)
        {
            // A connected server without the companion is a normal state for the
            // picker, not a server fault. Return it in-band so the page can show
            // an inline explanation instead of the SDK's generic error toast.
            return new StateResponse { Error = e.Message };
        }
        catch (QuasarOperationException e)
        {
            return new StateResponse { Error = e.Message };
        }
    }

    private static async Task<StateResponse> ReadStateAsync(
        QuasarOperationContext caller,
        string serverId,
        CancellationToken token
    )
    {
        EssentialsCompanion companion = Companion(caller);
        JsonElement status = await companion.SendToAsync(serverId, "status", null, token);
        EnsureSuccess(status, "status");
        JsonElement schema = await companion.SendToAsync(serverId, "config.schema", null, token);
        EnsureSuccess(schema, "config.schema");
        JsonElement config = await companion.SendToAsync(serverId, "config.get", null, token);
        EnsureSuccess(config, "config.get");
        if (
            !config.TryGetProperty("config", out JsonElement values)
            || values.ValueKind != JsonValueKind.Object
        )
            throw new QuasarOperationException(
                502,
                "The server returned no config object."
            );

        EssentialsConfigProfiles profiles = Profiles(caller);
        EssentialsHomesSync homes = HomesSync(caller);
        return new StateResponse
        {
            Status = StatusDto.From(status),
            Schema = ConfigSchemaDto.From(schema),
            Config = values.Clone(),
            Profiles = profiles.Names.ToList(),
            CentralHomeCount = homes.HomeCount,
            CentralDeletedCount = homes.DeletedCount,
            BackupPath = HomesBackup(caller).PathFor(serverId),
            ProfilesWarning = profiles.LoadWarning ?? "",
            HomesWarning = homes.LoadWarning ?? "",
        };
    }

    private static async Task<MessageResponse> ApplyConfigAsync(
        QuasarOperationContext caller,
        string requestedServerId,
        JsonElement config,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(requestedServerId);
        if (config.ValueKind != JsonValueKind.Object)
            throw new QuasarOperationException(400, "A config object is required.");

        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "config.apply", new { config }, token);
        EnsureSuccess(response, "config.apply");

        return new MessageResponse { Notice = "Configuration applied and saved." };
    }

    private static async Task<ConfigCheckResponse> ConfigCheckAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "config.check", null, token);
        EnsureSuccess(response, "config.check");

        return new ConfigCheckResponse { Problems = ReadStrings(response, "problems") };
    }

    private static ProfilesResponse SaveProfile(
        QuasarOperationContext caller,
        string requestedName,
        JsonElement config,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        string name = RequireProfileName(requestedName);
        if (config.ValueKind != JsonValueKind.Object)
            throw new QuasarOperationException(400, "A config object is required.");

        EssentialsConfigProfiles profiles = Profiles(caller);
        try
        {
            profiles.Save(name, config);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new QuasarOperationException(
                500,
                $"Could not save the config profile: {e.Message}"
            );
        }

        token.ThrowIfCancellationRequested();
        return new ProfilesResponse
        {
            Names = profiles.Names.ToList(),
            Warning = profiles.LoadWarning ?? "",
        };
    }

    private static Task<ProfileLoadResponse> LoadProfile(
        QuasarOperationContext caller,
        ProfileLoadRequest request,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        string name = RequireProfileName(request.Name);
        EssentialsConfigProfiles profiles = Profiles(caller);
        JsonElement? config = profiles.Load(name);
        if (config is null)
        {
            bool exists = profiles.Names.Any(candidate =>
                string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)
            );
            throw new QuasarOperationException(
                exists ? 500 : 404,
                exists
                    ? $"The config profile '{name}' is damaged."
                    : $"No profile named '{name}'."
            );
        }

        return Task.FromResult(new ProfileLoadResponse { Config = config.Value });
    }

    private static Task<ProfilesResponse> DeleteProfile(
        QuasarOperationContext caller,
        ProfileDeleteRequest request,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        string name = RequireProfileName(request.Name);
        EssentialsConfigProfiles profiles = Profiles(caller);
        try
        {
            if (!profiles.Delete(name))
                throw new QuasarOperationException(404, $"No profile named '{name}'.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new QuasarOperationException(
                500,
                $"Could not delete the config profile: {e.Message}"
            );
        }

        return Task.FromResult(
            new ProfilesResponse
            {
                Names = profiles.Names.ToList(),
                Warning = profiles.LoadWarning ?? "",
            }
        );
    }

    private static async Task<AutomationSnapshotDto> AutomationAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "autocommands.snapshot", null, token);
        EnsureSuccess(response, "autocommands.snapshot");
        return AutomationSnapshotDto.From(response);
    }

    private static async Task<HomesListResponse> HomesListAsync(
        QuasarOperationContext caller,
        HomesListRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        string player = RequirePlayer(request.Player);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "homes.list", new { player }, token);
        EnsureSuccess(response, "homes.list");

        List<HomeDto> homes = [];
        if (
            response.TryGetProperty("homes", out JsonElement entries)
            && entries.ValueKind == JsonValueKind.Array
        )
        {
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                homes.Add(
                    new HomeDto
                    {
                        Name = ReadString(entry, "name"),
                        X = ReadDouble(entry, "x"),
                        Y = ReadDouble(entry, "y"),
                        Z = ReadDouble(entry, "z"),
                    }
                );
            }
        }

        return new HomesListResponse { Homes = homes };
    }

    private static async Task<MessageResponse> HomesDeleteAsync(
        QuasarOperationContext caller,
        HomeDeleteRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        string player = RequirePlayer(request.Player);
        string home = RequireHome(request.Home);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "homes.delete", new { player, home }, token);
        EnsureSuccess(response, "homes.delete");

        return new MessageResponse { Notice = $"Deleted home '{home}'." };
    }

    private static async Task<MessageResponse> HomesClearAsync(
        QuasarOperationContext caller,
        HomesPlayerRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        string player = RequirePlayer(request.Player);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "homes.clear", new { player }, token);
        EnsureSuccess(response, "homes.clear");

        return new MessageResponse { Notice = "Deleted every home of the player." };
    }

    private static async Task<MessageResponse> HomesBackupAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "homes.export-all", null, token);
        EnsureSuccess(response, "homes.export-all");

        EssentialsHomesBackup backup = HomesBackup(caller);
        await backup.SaveAsync(serverId, response.GetRawText(), token);
        return new MessageResponse
        {
            Notice = "Homes backed up to " + backup.PathFor(serverId),
        };
    }

    private static async Task<MessageResponse> HomesRestoreAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        EssentialsHomesBackup backup = HomesBackup(caller);
        JsonElement? stored;
        try
        {
            stored = await backup.LoadAsync(serverId, token);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new QuasarOperationException(
                400,
                "The homes backup for this server could not be read: " + e.Message
            );
        }

        if (stored is null)
            throw new QuasarOperationException(404, "No backup file exists yet.");
        if (
            !stored.Value.TryGetProperty("homes", out JsonElement homes)
            || homes.ValueKind != JsonValueKind.Array
        )
            throw new QuasarOperationException(400, "The backup file has no homes array.");

        // Restore adds homes; it does not apply the backup's deletion tombstones,
        // which would remove homes saved after the backup was taken.
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "homes.import-all", new { homes }, token);
        EnsureSuccess(response, "homes.import-all");
        int changed = ReadInt(response, "changed");
        int offered = ReadInt(response, "homes");

        return new MessageResponse
        {
            Notice =
                "Restored "
                + changed.ToString(CultureInfo.InvariantCulture)
                + " home change(s) from "
                + offered.ToString(CultureInfo.InvariantCulture)
                + " backup home(s).",
        };
    }

    private static async Task<LogsDrainResponse> LogsDrainAsync(
        QuasarOperationContext caller,
        LogsDrainRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        int max = Math.Clamp(request.Max, 1, 500);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "log.drain", new { max }, token);

        // Older Essentials servers return only { entries }; a success:false is
        // still an error, but a missing success is not.
        if (
            response.TryGetProperty("success", out JsonElement success)
            && success.ValueKind == JsonValueKind.False
        )
            EnsureSuccess(response, "log.drain");

        List<string> entries = [];
        if (
            response.TryGetProperty("entries", out JsonElement values)
            && values.ValueKind == JsonValueKind.Array
        )
        {
            entries.AddRange(
                values
                    .EnumerateArray()
                    .Select(entry =>
                        EssentialsDiscordCommand.FormatEntry(entry, MaximumLogEntryLength)
                    )
            );
        }

        return new LogsDrainResponse { Entries = entries };
    }

    private static async Task<LogsPostResponse> LogsPostAsync(
        QuasarOperationContext caller,
        string requestedServerId,
        List<string> entries,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(requestedServerId);
        if (entries is null || entries.Count == 0)
            throw new QuasarOperationException(400, "There are no log entries to post.");
        if (entries.Count > 100)
            throw new QuasarOperationException(
                400,
                "At most 100 log entries can be posted at once."
            );

        string[] clean = entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry))
            .ToArray();
        if (clean.Length != entries.Count)
            throw new QuasarOperationException(400, "A log entry is empty.");
        if (clean.Any(entry => entry.Length > MaximumLogEntryLength))
            throw new QuasarOperationException(
                400,
                "A log entry must be at most "
                    + MaximumLogEntryLength.ToString(CultureInfo.InvariantCulture)
                    + " characters."
            );

        JsonElement config = await Companion(caller)
            .SendToAsync(serverId, "config.get", null, token);
        EnsureSuccess(config, "config.get");
        string channelId = FirstLogChannel(config);
        if (channelId.Length == 0)
            throw new QuasarOperationException(
                400,
                "No Discord log handler has a channel ID."
            );

        IQuasarDiscordChannels channels = caller.Services.GetRequiredService<IQuasarDiscordChannels>();
        int posted = 0;
        foreach (string entry in clean)
        {
            if (!await channels.PostAsync(channelId, entry, token))
                break;
            posted++;
        }

        if (posted == 0)
            throw new QuasarOperationException(
                502,
                $"Discord did not accept any log entry in <#{channelId}>."
            );

        return new LogsPostResponse
        {
            Notice =
                posted == clean.Length
                    ? "Posted "
                        + posted.ToString(CultureInfo.InvariantCulture)
                        + " entries to <#"
                        + channelId
                        + ">."
                    : "Posted "
                        + posted.ToString(CultureInfo.InvariantCulture)
                        + " of "
                        + clean.Length.ToString(CultureInfo.InvariantCulture)
                        + " entries to <#"
                        + channelId
                        + ">.",
            Posted = posted,
            ChannelId = channelId,
        };
    }

    private static async Task<ImportSourcesResponse> ImportSourcesAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "import.sources", null, token);
        EnsureSuccess(response, "import.sources");
        return new ImportSourcesResponse { Sources = ReadStrings(response, "sources") };
    }

    private static async Task<ImportResultDto> ImportAsync(
        QuasarOperationContext caller,
        string operation,
        ImportPathRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        string path = RequireText(
            request.Path,
            "A config path is required.",
            MaximumPathLength
        );

        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, operation, new { path }, token);

        return new ImportResultDto
        {
            Success = EssentialsCompanion.Succeeded(response),
            Imported = ReadStrings(response, "imported"),
            Skipped = ReadStrings(response, "skipped"),
            Errors = ReadStrings(response, "errors"),
            Error = TryGetProperty(response, "error", out JsonElement error)
                ? error.GetString()
                : null,
        };
    }

    private static async Task<CommandsListResponse> CommandsListAsync(
        QuasarOperationContext caller,
        ServerIdRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "commands.list", null, token);
        EnsureSuccess(response, "commands.list");

        List<CommandRowDto> commands = [];
        if (
            response.TryGetProperty("commands", out JsonElement values)
            && values.ValueKind == JsonValueKind.Array
        )
        {
            foreach (JsonElement command in values.EnumerateArray())
            {
                commands.Add(
                    new CommandRowDto
                    {
                        Path = ReadString(command, "path"),
                        Permission = ReadString(command, "permission"),
                        Description = ReadString(command, "description"),
                    }
                );
            }
        }

        return new CommandsListResponse { Commands = commands };
    }

    private static async Task<CommandRunResponse> CommandsRunAsync(
        QuasarOperationContext caller,
        CommandRunRequest request,
        CancellationToken token
    )
    {
        string serverId = RequireServerId(request.ServerId);
        string command = RequireText(
            request.Command,
            "A command is required.",
            MaximumCommandLength
        );

        JsonElement response = await Companion(caller)
            .SendToAsync(serverId, "command.run", new { command }, token);
        EnsureSuccess(response, "command.run");

        return new CommandRunResponse { Replies = ReadStrings(response, "replies") };
    }

    private static EssentialsCompanion Companion(QuasarOperationContext caller) =>
        caller.Services.GetRequiredService<EssentialsCompanion>();

    private static EssentialsConfigProfiles Profiles(QuasarOperationContext caller) =>
        caller.Services.GetRequiredService<EssentialsConfigProfiles>();

    private static EssentialsHomesBackup HomesBackup(QuasarOperationContext caller) =>
        caller.Services.GetRequiredService<EssentialsHomesBackup>();

    private static EssentialsHomesSync HomesSync(QuasarOperationContext caller) =>
        caller.Services.GetRequiredService<EssentialsHomesSync>();

    private static string RequireServerId(string? serverId) =>
        RequireText(serverId, "A server id is required.", MaximumServerIdLength);

    private static string RequireProfileName(string? name) =>
        RequireText(name, "A profile name is required.", MaximumProfileNameLength);

    private static string RequirePlayer(string? player) =>
        RequireText(player, "A player is required.", MaximumPlayerNameLength);

    private static string RequireHome(string? home) =>
        RequireText(home, "A home name is required.", MaximumHomeNameLength);

    private static string RequireText(string? text, string missing, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new QuasarOperationException(400, missing);

        string value = text.Trim();
        if (value.Length > maximumLength)
            throw new QuasarOperationException(
                400,
                "The value must be at most "
                    + maximumLength.ToString(CultureInfo.InvariantCulture)
                    + " characters."
            );

        return value;
    }

    private static void EnsureSuccess(JsonElement response, string operation)
    {
        if (EssentialsCompanion.Succeeded(response))
            return;

        string message = EssentialsCompanion.ErrorOf(response);
        if (
            response.ValueKind == JsonValueKind.Object
            && response.TryGetProperty("problems", out JsonElement problems)
            && problems.ValueKind == JsonValueKind.Array
            && problems.GetArrayLength() > 0
        )
        {
            message +=
                " "
                + string.Join(
                    "; ",
                    problems.EnumerateArray().Select(problem => problem.GetString() ?? "")
                );
        }

        throw new QuasarOperationException(400, $"{operation}: {message}");
    }

    private static string FirstLogChannel(JsonElement response) =>
        EssentialsConfigJson.FirstLogChannel(response);

    /// <summary>
    /// The server serializes config through Newtonsoft, so its option names are
    /// PascalCase even though most companion payloads use explicit camelCase.
    /// </summary>
    private static bool TryGetProperty(
        JsonElement element,
        string name,
        out JsonElement value
    )
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value))
                return true;

            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (
                    string.Equals(
                        property.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static async Task<JsonElement> ReadUploadedJsonAsync(
        Stream stream,
        CancellationToken token
    )
    {
        try
        {
            using JsonDocument document = await JsonDocument.ParseAsync(
                stream,
                cancellationToken: token
            );
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new QuasarOperationException(
                400,
                "The uploaded JSON is not valid."
            );
        }
    }

    private static List<string> ReadStrings(JsonElement element, string name)
    {
        if (
            !TryGetProperty(element, name, out JsonElement values)
            || values.ValueKind != JsonValueKind.Array
        )
            return [];

        return values
            .EnumerateArray()
            .Select(value => value.GetString() ?? "")
            .Where(value => value.Length > 0)
            .ToList();
    }

    private static string ReadString(JsonElement element, string name) =>
        TryGetProperty(element, name, out JsonElement value)
            ? value.GetString() ?? ""
            : "";

    private static double ReadDouble(JsonElement element, string name) =>
        TryGetProperty(element, name, out JsonElement value)
        && value.TryGetDouble(out double number)
            ? number
            : 0d;

    private static int ReadInt(JsonElement element, string name) =>
        TryGetProperty(element, name, out JsonElement value)
        && value.TryGetInt32(out int number)
            ? number
            : 0;
}
