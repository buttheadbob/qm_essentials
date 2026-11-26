using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using PluginSdk.Commands;
using Sandbox.Game.World;
using Shared.Config;
using Shared.Logging;
using VRage.Game.ModAPI;

namespace ServerPlugin.Features.Administration;

/// <summary>
/// Buffers plugin log entries for the Quasar bot. There are no webhooks: Quasar asks
/// for pending entries over the companion channel and posts them itself. Entries are
/// filtered per configured handler here, so the bot only receives what it may post.
/// </summary>
public static class DiscordLogRelay
{
    private const int Capacity = 1000;

    private sealed class Entry
    {
        public DateTime TimeUtc;
        public LogEntryLevel Level;
        public string Logger;
        public string Message;
        public string Exception;
    }

    private sealed class Delivery
    {
        public string ChannelId;
        public string RolePings;
        public string UserPings;
        public bool IncludeStackTrace;
    }

    private sealed class Pending
    {
        public Entry Entry;
        public List<Delivery> Deliveries;
    }

    private static readonly object Sync = new object();
    private static readonly Queue<Pending> Buffer = new Queue<Pending>();
    private static readonly Dictionary<string, DateTime> LastSent = new Dictionary<string, DateTime>();
    private static bool hooked;

    public static void Init()
    {
        if (hooked)
            return;
        PluginLogger.EntryWritten += OnEntryWritten;
        hooked = true;
    }

    public static void Shutdown()
    {
        if (!hooked)
            return;
        PluginLogger.EntryWritten -= OnEntryWritten;
        hooked = false;
        Clear();
    }

    public static void Clear()
    {
        lock (Sync)
        {
            Buffer.Clear();
            LastSent.Clear();
        }
    }

    private static void OnEntryWritten(PluginLogEntry entry)
    {
        try
        {
            PluginConfig config = Plugin.Instance?.PluginConfig;
            if (config == null || !config.DiscordLoggingEnabled)
                return;

            List<DiscordLogHandlerConfig> handlers = config.DiscordLogHandlers;
            if (handlers == null || handlers.Count == 0)
                return;

            bool worldReady = MySession.Static?.Ready == true;
            DateTime now = DateTime.UtcNow;
            List<Delivery> deliveries = null;

            foreach (DiscordLogHandlerConfig handler in handlers)
            {
                if (!handler.Enabled || string.IsNullOrWhiteSpace(handler.ChannelId))
                    continue;

                if (!LevelInRange(entry.Level, handler.MinLevel, handler.MaxLevel))
                    continue;

                if (!LoggerMatches(handler, entry.Logger))
                    continue;

                if (
                    (handler.OnlyWhenServerOnline || config.DiscordLogOnlyWhenServerOnline)
                    && !worldReady
                )
                    continue;

                if (config.DiscordLogRateLimitSeconds > 0)
                {
                    if (
                        LastSent.TryGetValue(handler.ChannelId, out DateTime last)
                        && (now - last).TotalSeconds < config.DiscordLogRateLimitSeconds
                    )
                        continue;

                    LastSent[handler.ChannelId] = now;
                }

                deliveries ??= new List<Delivery>();
                deliveries.Add(
                    new Delivery
                    {
                        ChannelId = handler.ChannelId.Trim(),
                        RolePings = handler.RolePings,
                        UserPings = handler.UserPings,
                        IncludeStackTrace =
                            handler.IncludeStackTrace || config.DiscordLogIncludeStackTrace,
                    }
                );
            }

            if (deliveries == null)
                return;

            string exception =
                entry.Exception == null
                    ? null
                    : deliveries.Any(d => d.IncludeStackTrace)
                        ? entry.Exception.ToString()
                        : entry.Exception.Message;

            lock (Sync)
            {
                Buffer.Enqueue(
                    new Pending
                    {
                        Entry = new Entry
                        {
                            TimeUtc = entry.TimeUtc,
                            Level = entry.Level,
                            Logger = entry.Logger,
                            Message = entry.Message,
                            Exception = exception,
                        },
                        Deliveries = deliveries,
                    }
                );

                while (Buffer.Count > Capacity)
                    Buffer.Dequeue();
            }
        }
        catch
        {
            // A relay must never disturb logging.
        }
    }

    /// <summary>Removes up to <paramref name="max"/> buffered entries and returns them as JSON.</summary>
    public static string DrainJson(int max)
    {
        if (max <= 0)
            max = 100;

        List<object> entries = new List<object>();
        lock (Sync)
        {
            while (Buffer.Count > 0 && entries.Count < max)
            {
                Pending pending = Buffer.Dequeue();
                entries.Add(
                    new
                    {
                        timeUtc = pending.Entry.TimeUtc.ToString("o"),
                        level = LevelName(pending.Entry.Level),
                        logger = pending.Entry.Logger,
                        message = pending.Entry.Message,
                        exception = pending.Entry.Exception,
                        handlers = pending.Deliveries.Select(delivery => new
                        {
                            channelId = delivery.ChannelId,
                            rolePings = delivery.RolePings,
                            userPings = delivery.UserPings,
                            includeStackTrace = delivery.IncludeStackTrace,
                        }),
                    }
                );
            }
        }

        return JsonConvert.SerializeObject(new { success = true, entries });
    }

    /// <summary>Entries waiting for the bot.</summary>
    public static int PendingCount
    {
        get
        {
            lock (Sync)
                return Buffer.Count;
        }
    }

    private static string LevelName(LogEntryLevel level) =>
        level switch
        {
            LogEntryLevel.Trace => "Trace",
            LogEntryLevel.Debug => "Debug",
            LogEntryLevel.Info => "Info",
            LogEntryLevel.Warning => "Warning",
            LogEntryLevel.Error => "Error",
            LogEntryLevel.Critical => "Fatal",
            _ => "Info",
        };

    private static int LevelOrdinal(LogEntryLevel level) => (int)level;

    private static bool LevelInRange(
        LogEntryLevel level,
        DiscordLogLevel min,
        DiscordLogLevel max
    )
    {
        int value = LevelOrdinal(level);
        return value >= (int)min && value <= (int)max;
    }

    private static bool LoggerMatches(DiscordLogHandlerConfig handler, string logger)
    {
        string name = logger ?? "";
        if (!string.IsNullOrWhiteSpace(handler.LoggerNames))
        {
            bool included = handler
                .LoggerNames.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Trim())
                .Any(pattern => NameMatches(pattern, name));
            if (!included)
                return false;
        }

        if (!string.IsNullOrWhiteSpace(handler.IgnoredLoggerNames))
        {
            bool ignored = handler
                .IgnoredLoggerNames.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Trim())
                .Any(pattern => NameMatches(pattern, name));
            if (ignored)
                return false;
        }

        return true;
    }

    private static bool NameMatches(string pattern, string logger)
    {
        if (string.IsNullOrEmpty(pattern))
            return false;

        return pattern.EndsWith("*", StringComparison.Ordinal)
            ? logger.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.OrdinalIgnoreCase)
            : logger.Equals(pattern, StringComparison.OrdinalIgnoreCase);
    }
}

[CommandRoot("ess", "Essentials", "Essentials server commands")]
public sealed class DiscordCommands : CommandModule
{
    [Command("admin discord", "Show the Discord log relay settings.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Overview()
    {
        PluginConfig config = Plugin.Instance?.PluginConfig;
        if (config == null)
            return "Configuration is not loaded.";

        int handlers = (config.DiscordLogHandlers ?? new System.Collections.Generic.List<DiscordLogHandlerConfig>())
            .Count(handler => handler.Enabled && !string.IsNullOrWhiteSpace(handler.ChannelId));

        return $"Discord logging is {(config.DiscordLoggingEnabled ? "on" : "off")}; "
            + $"{handlers} channel(s) ready, {DiscordLogRelay.PendingCount} entry(ies) buffered. "
            + "Quasar posts the buffered entries; there are no webhooks.";
    }

    [Command("admin discord test", "Write a test entry for the Discord relay.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Test()
    {
        Plugin.Instance?.Log.Warning(
            "Discord relay test entry from {0}",
            Plugin.Instance?.PluginConfig?.DiscordLoggingEnabled == true
                ? "the Essentials log relay"
                : "Essentials (Discord logging is off)"
        );
        return "Test entry written. Quasar posts it if a matching channel handler is configured.";
    }
}
