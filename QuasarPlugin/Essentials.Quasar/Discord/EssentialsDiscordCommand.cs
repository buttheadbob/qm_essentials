#nullable enable
using System.Globalization;
using System.Text.Json;
using Discord;
using EssentialsQuasar.Services;
using EssentialsQuasar.Ui;
using Microsoft.Extensions.Logging;
using Quasar.Plugin.Abstractions.Companion;
using Quasar.Plugin.Abstractions.Discord;

namespace EssentialsQuasar.Discord;

/// <summary>
/// The /essentials slash command. It reads live state through the companion
/// and applies the same Discord role rules the server enforces. Destructive actions
/// ask for a button confirmation first.
/// </summary>
public sealed class EssentialsDiscordCommand : IQuasarDiscordCommand
{
    private static readonly string[] Actions =
    [
        "status",
        "commands",
        "autocommands",
        "config-check",
        "homes-list",
        "homes-delete",
        "run",
        "log-drain",
    ];

    private readonly EssentialsCompanion companion;
    private readonly IQuasarDiscordChannels channels;
    private readonly ILogger<EssentialsDiscordCommand> log;

    public EssentialsDiscordCommand(
        EssentialsCompanion companion,
        IQuasarDiscordChannels channels,
        ILogger<EssentialsDiscordCommand> log
    )
    {
        this.companion = companion;
        this.channels = channels;
        this.log = log;
    }

    public ApplicationCommandProperties BuildCommand()
    {
        SlashCommandBuilder builder = new SlashCommandBuilder()
            .WithName(EssentialsIdentity.DiscordCommandName)
            .WithDescription($"{EssentialsIdentity.DisplayName} server administration.")
            .AddOption(
                "action",
                ApplicationCommandOptionType.String,
                "What to do.",
                isRequired: true,
                choices: Actions
                    .Select(action => new ApplicationCommandOptionChoiceProperties
                    {
                        Name = action,
                        Value = action,
                    })
                    .ToArray()
            )
            .AddOption(
                "server",
                ApplicationCommandOptionType.String,
                "Connected server.",
                isRequired: true,
                isAutocomplete: true
            )
            .AddOption(
                "player",
                ApplicationCommandOptionType.String,
                "Player name or Steam ID, for the homes actions.",
                isRequired: false,
                isAutocomplete: true
            )
            .AddOption(
                "home",
                ApplicationCommandOptionType.String,
                "Home name, for homes-delete.",
                isRequired: false
            )
            .AddOption(
                "command",
                ApplicationCommandOptionType.String,
                "Server command to run, for run. Include the leading !.",
                isRequired: false
            );

        return builder.Build();
    }

    public async Task HandleAutocompleteAsync(
        IAutocompleteInteraction interaction,
        CancellationToken cancellationToken
    )
    {
        string focused = interaction.Data.Current.Name;
        string text = interaction.Data.Current.Value?.ToString() ?? "";
        if (focused == "server")
        {
            AutocompleteResult[] choices = companion
                .GetServers()
                .Where(server =>
                    text.Length == 0
                    || server.DisplayName.Contains(text, StringComparison.OrdinalIgnoreCase)
                )
                .Take(25)
                .Select(server => new AutocompleteResult(server.DisplayName, server.ServerId))
                .ToArray();
            await interaction.RespondAsync(choices);
            return;
        }

        if (focused != "player")
        {
            await interaction.RespondAsync(Array.Empty<AutocompleteResult>());
            return;
        }

        string server = interaction.Data.Options
            .FirstOrDefault(option => option.Name == "server")
            ?.Value?.ToString() ?? "";
        List<QuasarCompanionServer> connected = companion.GetServers().ToList();
        QuasarCompanionServer? target = connected.FirstOrDefault(candidate =>
            string.Equals(candidate.ServerId, server, StringComparison.OrdinalIgnoreCase)
            || string.Equals(candidate.DisplayName, server, StringComparison.OrdinalIgnoreCase)
        );
        if (
            target is null
            || interaction.User is not IGuildUser user
            || !await AllowedAsync(
                user,
                target.ServerId,
                "admin homes list",
                cancellationToken
            )
        )
        {
            await interaction.RespondAsync(Array.Empty<AutocompleteResult>());
            return;
        }

        try
        {
            JsonElement response = await companion.SendToAsync(
                target.ServerId,
                "players.list",
                null,
                cancellationToken
            );
            if (
                !EssentialsCompanion.Succeeded(response)
                || !response.TryGetProperty("players", out JsonElement players)
                || players.ValueKind != JsonValueKind.Array
            )
            {
                await interaction.RespondAsync(Array.Empty<AutocompleteResult>());
                return;
            }

            AutocompleteResult[] choices = players
                .EnumerateArray()
                .Select(player =>
                {
                    string name = player.TryGetProperty("name", out JsonElement n)
                        ? n.GetString() ?? ""
                        : "";
                    string steamId = player.TryGetProperty("steamId", out JsonElement s)
                        ? s.GetString() ?? ""
                        : "";
                    return new { Name = name, SteamId = steamId };
                })
                .Where(player =>
                    player.Name.Length > 0
                    && (
                        text.Length == 0
                        || player.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                        || player.SteamId.Contains(text, StringComparison.Ordinal)
                    )
                )
                .Take(25)
                .Select(player =>
                    new AutocompleteResult(
                        player.SteamId.Length == 0
                            ? player.Name
                            : player.Name + " (" + player.SteamId + ")",
                        player.SteamId.Length == 0 ? player.Name : player.SteamId
                    )
                )
                .ToArray();
            await interaction.RespondAsync(choices);
        }
        catch (Exception e)
        {
            log.LogDebug(e, "Essentials player autocomplete failed");
            await interaction.RespondAsync(Array.Empty<AutocompleteResult>());
        }
    }

    public async Task HandleAsync(
        IApplicationCommandInteraction interaction,
        CancellationToken cancellationToken
    )
    {
        if (interaction.User is not IGuildUser user)
        {
            await interaction.RespondAsync(
                $"Use /{EssentialsIdentity.DiscordCommandName} inside the configured Discord guild.",
                ephemeral: true
            );
            return;
        }

        await interaction.DeferAsync(ephemeral: true);

        try
        {
            IReadOnlyDictionary<string, string> options = ReadOptions(interaction);
            string action = options.GetValueOrDefault("action", "");
            string server = options.GetValueOrDefault("server", "");
            string player = options.GetValueOrDefault("player", "");
            string home = options.GetValueOrDefault("home", "");
            string command = options.GetValueOrDefault("command", "");

            List<QuasarCompanionServer> connected = companion.GetServers().ToList();
            QuasarCompanionServer? target = connected.FirstOrDefault(candidate =>
                string.Equals(candidate.ServerId, server, StringComparison.OrdinalIgnoreCase)
            );
            if (target is null)
            {
                List<QuasarCompanionServer> byName = connected
                    .Where(candidate =>
                        string.Equals(
                            candidate.DisplayName,
                            server,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    .ToList();
                if (byName.Count > 1)
                {
                    await FollowupAsync(
                        interaction,
                        "Several connected servers have that name; choose one from the list."
                    );
                    return;
                }

                target = byName.FirstOrDefault();
            }

            if (target == null)
            {
                await FollowupAsync(interaction, "That server is not connected.");
                return;
            }

            switch (action)
            {
                case "status":
                {
                    if (!await AllowedAsync(user, target.ServerId, "admin status", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "status",
                        null,
                        cancellationToken
                    );
                    if (!EssentialsCompanion.Succeeded(response))
                    {
                        await FollowupAsync(
                            interaction,
                            "The server reported: " + EssentialsCompanion.ErrorOf(response)
                        );
                        return;
                    }

                    StatusDto status =
                        JsonSerializer.Deserialize<StatusDto>(
                            response.GetRawText(),
                            EssentialsJson.Options
                        ) ?? new StatusDto();
                    await FollowupAsync(
                        interaction,
                        $"**{status.SessionName}**\n"
                            + $"Plugin {status.Version}, world loaded: {status.WorldLoaded}, "
                            + "pending logs: "
                            + status.PendingLogs.ToString(CultureInfo.InvariantCulture)
                    );
                    return;
                }

                case "commands":
                {
                    if (!await AllowedAsync(user, target.ServerId, "admin commands", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "commands.list",
                        null,
                        cancellationToken
                    );
                    if (!EssentialsCompanion.Succeeded(response))
                    {
                        await FollowupAsync(
                            interaction,
                            "The server reported: " + EssentialsCompanion.ErrorOf(response)
                        );
                        return;
                    }

                    if (!response.TryGetProperty("commands", out JsonElement commands))
                    {
                        await FollowupAsync(interaction, "The server returned no command list.");
                        return;
                    }

                    List<string> names = commands
                        .EnumerateArray()
                        .Select(commandEntry =>
                            commandEntry.TryGetProperty("path", out JsonElement path)
                                ? path.GetString() ?? ""
                                : ""
                        )
                        .Where(name => name.Length > 0)
                        .ToList();

                    await FollowupAsync(
                        interaction,
                        names.Count == 0
                            ? "No commands are registered."
                            : string.Join(", ", names.Take(60))
                    );
                    return;
                }

                case "autocommands":
                {
                    if (!await AllowedAsync(user, target.ServerId, "admin listauto", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "autocommands.snapshot",
                        null,
                        cancellationToken
                    );
                    if (!EssentialsCompanion.Succeeded(response))
                    {
                        await FollowupAsync(
                            interaction,
                            "The server reported: " + EssentialsCompanion.ErrorOf(response)
                        );
                        return;
                    }

                    AutomationSnapshotDto snapshot = AutomationSnapshotDto.From(response);
                    await FollowupAsync(interaction, FormatAutomation(snapshot));
                    return;
                }

                case "config-check":
                {
                    if (!await AllowedAsync(user, target.ServerId, "admin configcheck", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "config.check",
                        null,
                        cancellationToken
                    );
                    await FollowupAsync(interaction, FormatProblems(response));
                    return;
                }

                case "homes-list":
                {
                    if (string.IsNullOrWhiteSpace(player))
                    {
                        await FollowupAsync(interaction, "Pass the player option.");
                        return;
                    }

                    if (!await AllowedAsync(user, target.ServerId, "admin homes list", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "homes.list",
                        new { player },
                        cancellationToken
                    );
                    await FollowupAsync(interaction, FormatHomes(response));
                    return;
                }

                case "homes-delete":
                {
                    if (string.IsNullOrWhiteSpace(player) || string.IsNullOrWhiteSpace(home))
                    {
                        await FollowupAsync(interaction, "Pass the player and home options.");
                        return;
                    }

                    if (!await AllowedAsync(user, target.ServerId, "admin homes delete", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    string id = EssentialsInteractionButtons.Pend(
                        target.ServerId,
                        user.Id,
                        player,
                        home
                    );
                    MessageComponent components = new ComponentBuilder()
                        .WithButton(
                            "Delete",
                            $"{EssentialsIdentity.DiscordCommandName}:confirm:{id}",
                            ButtonStyle.Danger
                        )
                        .WithButton(
                            "Cancel",
                            $"{EssentialsIdentity.DiscordCommandName}:cancel:{id}",
                            ButtonStyle.Secondary
                        )
                        .Build();

                    await interaction.FollowupAsync(
                        $"Delete home '{home}' of {player} on {target.DisplayName}?",
                        components: components,
                        ephemeral: true
                    );
                    return;
                }

                case "run":
                {
                    if (string.IsNullOrWhiteSpace(command))
                    {
                        await FollowupAsync(interaction, "Pass the command option.");
                        return;
                    }

                    if (!await AllowedAsync(user, target.ServerId, command, cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "command.run",
                        new { command },
                        cancellationToken
                    );
                    await FollowupAsync(interaction, FormatCommand(response));
                    return;
                }

                case "log-drain":
                {
                    if (!await AllowedAsync(user, target.ServerId, "admin logdrain", cancellationToken))
                    {
                        await FollowupAsync(interaction, Denied);
                        return;
                    }

                    string? channel = await FirstConfiguredChannelAsync(
                        target.ServerId,
                        cancellationToken
                    );
                    if (channel == null)
                    {
                        await FollowupAsync(
                            interaction,
                            "No enabled Discord log handler has a channel ID."
                        );
                        return;
                    }

                    JsonElement response = await companion.SendToAsync(
                        target.ServerId,
                        "log.drain",
                        new { max = 20 },
                        cancellationToken
                    );
                    if (
                        response.TryGetProperty("success", out JsonElement success)
                        && success.ValueKind == JsonValueKind.False
                    )
                    {
                        await FollowupAsync(
                            interaction,
                            "The server reported: " + EssentialsCompanion.ErrorOf(response)
                        );
                        return;
                    }

                    int count =
                        response.TryGetProperty("entries", out JsonElement entries)
                        && entries.ValueKind == JsonValueKind.Array
                            ? entries.GetArrayLength()
                            : 0;

                    if (count == 0)
                    {
                        await FollowupAsync(interaction, "No pending log entries.");
                        return;
                    }

                    int posted = 0;
                    foreach (JsonElement entry in entries.EnumerateArray())
                    {
                        if (
                            !await channels.PostAsync(
                                channel,
                                FormatEntry(entry),
                                cancellationToken
                            )
                        )
                            break;
                        posted++;
                    }

                    string noun = count == 1 ? "entry" : "entries";
                    await FollowupAsync(
                        interaction,
                        posted == 0
                            ? "Discord did not accept any of the "
                                + count.ToString(CultureInfo.InvariantCulture)
                                + " drained "
                                + noun
                                + "."
                            : "Posted "
                                + posted.ToString(CultureInfo.InvariantCulture)
                                + " of "
                                + count.ToString(CultureInfo.InvariantCulture)
                                + " "
                                + noun
                                + " to <#"
                                + channel
                                + ">."
                    );
                    return;
                }

                default:
                    await FollowupAsync(interaction, "Unknown action.");
                    return;
            }
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Essentials Discord command failed");
            try
            {
                await FollowupAsync(interaction, "Request failed: " + e.Message);
            }
            catch (Exception followupError)
            {
                log.LogDebug(
                    followupError,
                    "Could not report the Essentials Discord command failure"
                );
            }
        }
    }

    private const string Denied = "You do not have permission to use that command.";

    private async Task<bool> AllowedAsync(
        IGuildUser user,
        string serverId,
        string command,
        CancellationToken token
    )
    {
        // Discord administrators are trusted, as they are for every other Quasar
        // action. Everyone else needs an explicit matching role rule that allows
        // the command; with permissions off the server reports no match.
        if (user.GuildPermissions.Administrator)
            return true;

        string[] roles = user.RoleIds.Select(role => role.ToString()).ToArray();
        JsonElement response = await companion.SendToAsync(
            serverId,
            "permissions.check-discord",
            new { roles, command },
            token
        );

        if (response.ValueKind != JsonValueKind.Object)
            return false;

        bool allowed =
            response.TryGetProperty("allowed", out JsonElement allowedValue)
            && allowedValue.ValueKind == JsonValueKind.True;
        bool matched =
            response.TryGetProperty("matched", out JsonElement matchedValue)
            && matchedValue.ValueKind == JsonValueKind.True;

        return allowed && matched;
    }

    private async Task<string?> FirstConfiguredChannelAsync(
        string serverId,
        CancellationToken token
    )
    {
        JsonElement response = await companion.SendToAsync(serverId, "config.get", null, token);
        if (!EssentialsCompanion.Succeeded(response))
            return null;

        string channel = EssentialsConfigJson.FirstLogChannel(response);
        return channel.Length == 0 ? null : channel;
    }

    private static Dictionary<string, string> ReadOptions(
        IApplicationCommandInteraction interaction
    )
    {
        Dictionary<string, string> options = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var option in interaction.Data.Options)
            options[option.Name] = option.Value?.ToString() ?? "";
        return options;
    }

    private static Task FollowupAsync(IApplicationCommandInteraction interaction, string text) =>
        interaction.FollowupAsync(Truncate(text, 2000), ephemeral: true);

    private static string Truncate(string text, int maximum)
    {
        if (text.Length <= maximum)
            return text;

        int length = maximum;
        if (length > 0 && char.IsHighSurrogate(text[length - 1]))
            length--;
        return text.Substring(0, length);
    }

    private static string FormatAutomation(AutomationSnapshotDto snapshot)
    {
        if (snapshot.Commands.Count == 0)
            return "No auto commands are configured.";

        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.AppendLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Auto commands: {snapshot.Commands.Count} configured, {snapshot.Runs.Count} running"
            )
        );

        foreach (AutomationCommandDto command in snapshot.Commands.Take(20))
        {
            text.Append("- ").Append(command.Name).Append(" [").Append(command.Trigger).Append("] ");
            text.Append(command.StepCount).Append(" step(s)");
            if (command.RunningCount > 0)
                text.Append(", running ").Append(command.RunningCount);
            if (!string.IsNullOrWhiteSpace(command.Problem))
                text.Append(", blocked: ").Append(command.Problem);
            text.AppendLine();
        }

        return text.ToString();
    }

    private static string FormatProblems(JsonElement response)
    {
        if (!EssentialsCompanion.Succeeded(response))
            return "The server reported: " + EssentialsCompanion.ErrorOf(response);

        if (
            !response.TryGetProperty("problems", out JsonElement problems)
            || problems.ValueKind != JsonValueKind.Array
            || problems.GetArrayLength() == 0
        )
            return "No configuration problems found.";

        return string.Join(
            '\n',
            problems.EnumerateArray().Select(problem => "- " + problem.GetString()).Take(20)
        );
    }

    private static string FormatHomes(JsonElement response)
    {
        if (
            !response.TryGetProperty("homes", out JsonElement homes)
            || homes.ValueKind != JsonValueKind.Array
        )
            return EssentialsCompanion.ErrorOf(response);

        List<string> lines = ["Homes:"];
        foreach (JsonElement home in homes.EnumerateArray())
        {
            string name = home.TryGetProperty("name", out JsonElement value)
                ? value.GetString() ?? ""
                : "";
            lines.Add("- " + name);
        }

        return lines.Count == 1
            ? "This player has no homes."
            : string.Join('\n', lines.Take(40));
    }

    private static string FormatCommand(JsonElement response)
    {
        if (
            !response.TryGetProperty("replies", out JsonElement replies)
            || replies.ValueKind != JsonValueKind.Array
        )
            return EssentialsCompanion.ErrorOf(response);

        List<string> lines = replies
            .EnumerateArray()
            .Select(reply => reply.GetString() ?? "")
            .Where(line => line.Length > 0)
            .ToList();

        return lines.Count == 0 ? "The command produced no output." : string.Join('\n', lines);
    }

    internal static string FormatEntry(JsonElement entry) => FormatEntry(entry, 2000);

    internal static string FormatEntry(JsonElement entry, int maxLength)
    {
        string level = entry.TryGetProperty("level", out JsonElement l)
            ? l.GetString() ?? "Info"
            : "Info";
        string logger = entry.TryGetProperty("logger", out JsonElement g)
            ? g.GetString() ?? EssentialsIdentity.DisplayName
            : EssentialsIdentity.DisplayName;
        string message = entry.TryGetProperty("message", out JsonElement m)
            ? m.GetString() ?? ""
            : "";
        string exception = entry.TryGetProperty("exception", out JsonElement e)
            ? e.GetString() ?? ""
            : "";

        string text = $"**{level}** `{logger}` {message}";
        if (!string.IsNullOrWhiteSpace(exception))
            text += $"\n```\n{exception}\n```";
        return Truncate(text, maxLength);
    }
}
