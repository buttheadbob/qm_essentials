#nullable enable
using System.Text.Json;
using EssentialsQuasar.Ui;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EssentialsQuasar.Services;

/// <summary>
/// Polls every connected Essentials companion for buffered log entries and posts
/// them to the configured Discord channels. The server decides who receives what;
/// this service only delivers. It never throws out of a tick.
/// </summary>
public sealed class EssentialsLogRelay : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly EssentialsCompanion companion;
    private readonly Quasar.Plugin.Abstractions.Discord.IQuasarDiscordChannels channels;
    private readonly ILogger<EssentialsLogRelay> log;
    private readonly HashSet<string> failingChannels = new(StringComparer.Ordinal);

    public EssentialsLogRelay(
        EssentialsCompanion companion,
        Quasar.Plugin.Abstractions.Discord.IQuasarDiscordChannels channels,
        ILogger<EssentialsLogRelay> log
    )
    {
        this.companion = companion;
        this.channels = channels;
        this.log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DeliverAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                log.LogDebug(e, "Essentials log relay tick failed");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task DeliverAsync(CancellationToken token)
    {
        foreach (var server in companion.GetServers())
        {
            JsonElement response;
            try
            {
                response = await companion.SendToAsync(
                    server.ServerId,
                    "log.drain",
                    new { max = 100 },
                    token
                );
            }
            catch (Exception e)
            {
                log.LogDebug(
                    e,
                    "Could not drain Essentials logs from {Server}",
                    server.DisplayName
                );
                continue;
            }

            if (
                response.ValueKind != JsonValueKind.Object
                || !response.TryGetProperty("entries", out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array
            )
                continue;

            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (
                    !entry.TryGetProperty("handlers", out JsonElement handlers)
                    || handlers.ValueKind != JsonValueKind.Array
                )
                    continue;

                string text = FormatEntry(entry);
                foreach (JsonElement handler in handlers.EnumerateArray())
                {
                    string channelId = handler.TryGetProperty("channelId", out JsonElement id)
                        ? id.GetString() ?? ""
                        : "";
                    if (string.IsNullOrWhiteSpace(channelId))
                        continue;

                    bool posted;
                    try
                    {
                        posted = await channels.PostAsync(channelId, text, token);
                    }
                    catch (Exception e)
                    {
                        log.LogDebug(
                            e,
                            "Could not post an Essentials log entry to {ChannelId}",
                            channelId
                        );
                        continue;
                    }

                    if (posted)
                    {
                        if (failingChannels.Remove(channelId))
                            log.LogInformation(
                                "Discord channel {ChannelId} accepts Essentials logs again",
                                channelId
                            );
                    }
                    else if (failingChannels.Add(channelId))
                    {
                        log.LogWarning(
                            "Discord channel {ChannelId} did not accept an Essentials log entry; "
                                + "the bot may be disconnected, and drained entries are dropped",
                            channelId
                        );
                    }
                }
            }
        }
    }

    private static string FormatEntry(JsonElement entry)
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

        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append("**").Append(level).Append("** `").Append(logger).Append("` ");
        text.Append(message);
        if (!string.IsNullOrWhiteSpace(exception))
            text.Append("\n```\n").Append(exception).Append("\n```");
        return text.ToString();
    }
}
