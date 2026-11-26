#nullable enable
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EssentialsQuasar.Services;

/// <summary>
/// Pulls homes and tombstones from every connected server, merges them in the
/// central store, then pushes the merged set back. Runs off the game thread; the
/// server applies imports on its own game thread.
/// </summary>
public sealed class EssentialsHomesSyncService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly EssentialsCompanion companion;
    private readonly EssentialsHomesSync sync;
    private readonly ILogger<EssentialsHomesSyncService> log;
    private readonly HashSet<string> pushedServers = new(StringComparer.Ordinal);
    private bool savePending;
    private bool warnedLoad;
    private bool warnedSave;

    public EssentialsHomesSyncService(
        EssentialsCompanion companion,
        EssentialsHomesSync sync,
        ILogger<EssentialsHomesSyncService> log
    )
    {
        this.companion = companion;
        this.sync = sync;
        this.log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SyncAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                log.LogDebug(e, "Essentials homes sync tick failed");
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

    private async Task SyncAsync(CancellationToken token)
    {
        if (!warnedLoad && sync.LoadWarning is { } warning)
        {
            warnedLoad = true;
            log.LogWarning("{Warning}", warning);
        }

        var servers = companion.GetServers();
        if (servers.Count == 0)
        {
            if (savePending)
                TrySave();
            return;
        }

        HashSet<string> connected = servers
            .Select(server => server.ServerId)
            .ToHashSet(StringComparer.Ordinal);
        pushedServers.RemoveWhere(serverId => !connected.Contains(serverId));

        bool changed = false;
        foreach (var server in servers)
        {
            try
            {
                JsonElement export = await companion.SendToAsync(
                    server.ServerId,
                    "homes.export-all",
                    null,
                    token
                );
                changed |= sync.Merge(export);
            }
            catch (Exception e)
            {
                log.LogDebug(e, "Could not export homes from {Server}", server.DisplayName);
            }
        }

        if (changed || savePending)
            TrySave();

        if (
            !changed
            && servers.All(server => pushedServers.Contains(server.ServerId))
        )
            return;

        object payload = sync.SnapshotPayload();
        foreach (var server in servers)
        {
            try
            {
                await companion.SendToAsync(
                    server.ServerId,
                    "homes.import-all",
                    payload,
                    token
                );
                pushedServers.Add(server.ServerId);
            }
            catch (Exception e)
            {
                pushedServers.Remove(server.ServerId);
                log.LogDebug(e, "Could not import homes to {Server}", server.DisplayName);
            }
        }
    }

    private void TrySave()
    {
        if (sync.Save())
        {
            savePending = false;
            warnedSave = false;
            return;
        }

        savePending = true;
        if (warnedSave)
            return;

        warnedSave = true;
        log.LogWarning(
            "Could not save the central Essentials homes copy at {Path}; retrying",
            sync.Path
        );
    }
}
