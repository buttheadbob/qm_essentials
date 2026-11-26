using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PluginSdk;
using Sandbox.Game;
using Sandbox.Game.World;
using ServerPlugin;
using ServerPlugin.Features.Core;
using Shared.Config;
using VRage.FileSystem;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace ServerPlugin.Features.Administration;

/// <summary>
/// Message of the day: shown once per connection after the player's character exists, with a
/// separate first-join message and an optional Steam-overlay URL.
/// </summary>
internal static class MotdFeature
{
    private static readonly HashSet<ulong> KnownIds = new HashSet<ulong>();
    private static readonly HashSet<ulong> ShownThisConnection = new HashSet<ulong>();
    private static readonly Dictionary<ulong, DateTime> Waiting = new Dictionary<ulong, DateTime>();
    private static readonly TimeSpan WaitLimit = TimeSpan.FromMinutes(5);
    private static string storagePath;
    private static DateTime nextCheck;

    public static void Init()
    {
        storagePath = PluginPaths.KnownSteamIdsFile;
        KnownIds.Clear();
        try
        {
            if (File.Exists(storagePath))
            {
                foreach (string line in File.ReadAllLines(storagePath))
                {
                    if (ulong.TryParse(line.Trim(), out ulong id) && id != 0)
                        KnownIds.Add(id);
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Instance?.Log.Warning(e, "Failed to read known Steam ids from {0}", storagePath);
        }
    }

    public static void Clear()
    {
        ShownThisConnection.Clear();
        Waiting.Clear();
    }

    public static void OnClientJoined(ulong steamId)
    {
        Waiting[steamId] = DateTime.UtcNow + WaitLimit;
    }

    public static void OnClientLeft(ulong steamId)
    {
        Waiting.Remove(steamId);
        ShownThisConnection.Remove(steamId);
    }

    public static void Update()
    {
        if (Waiting.Count == 0 || DateTime.UtcNow < nextCheck)
            return;

        nextCheck = DateTime.UtcNow + TimeSpan.FromSeconds(1);
        MySession session = MySession.Static;
        if (session?.Players == null)
            return;

        foreach (KeyValuePair<ulong, DateTime> pair in new List<KeyValuePair<ulong, DateTime>>(Waiting))
        {
            MyPlayer player = session.Players
                .GetOnlinePlayers()
                .FirstOrDefault(candidate => candidate.Id.SteamId == pair.Key);
            if (player?.Character == null)
            {
                if (DateTime.UtcNow > pair.Value)
                    Waiting.Remove(pair.Key);
                continue;
            }

            Waiting.Remove(pair.Key);
            if (ShownThisConnection.Add(pair.Key))
                Send(player, onSessionChanged: true);
        }
    }

    public static void Send(MyPlayer player, bool onSessionChanged = false)
    {
        if (player?.Identity == null)
            return;

        ulong steamId = player.Id.SteamId;
        if (steamId == 0)
            return;

        long identityId = player.Identity.IdentityId;
        string playerName = player.Identity.DisplayName ?? "player";
        PluginConfig config = Plugin.Instance?.PluginConfig;
        if (config == null || !config.Enabled)
            return;

        bool isNewUser = !KnownIds.Contains(steamId);
        if (isNewUser)
            Remember(steamId);

        // A URL replaces the text, as in Sens Essentials.
        if (!string.IsNullOrWhiteSpace(config.MotdUrl) && !config.NewUserMotdUrl)
        {
            OpenUrl(identityId, config.MotdUrl);
            return;
        }

        if (!string.IsNullOrWhiteSpace(config.MotdUrl) && isNewUser && config.NewUserMotdUrl)
        {
            OpenUrl(identityId, config.MotdUrl);
            return;
        }

        string text =
            isNewUser && !string.IsNullOrWhiteSpace(config.NewUserMotd)
                ? config.NewUserMotd
                : config.Motd;

        if (string.IsNullOrWhiteSpace(text))
            return;

        text = text.Replace("%player%", playerName);
        string title = isNewUser ? "New User Message Of The Day" : "Message Of The Day";
        Show(identityId, title, text);
    }

    private static void Show(long identityId, string title, string text)
    {
        bool opened = MissionScreens.ShowToPlayer(
            identityId,
            title,
            null,
            MySession.Static?.Name ?? "Essentials",
            text,
            "Close"
        );
        if (!opened)
        {
            MyVisualScriptLogicProvider.SendChatMessage(
                text,
                "Essentials",
                identityId,
                MyFontEnum.White
            );
        }
    }

    private static void OpenUrl(long identityId, string url)
    {
        if (
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        )
        {
            MyVisualScriptLogicProvider.SendChatMessage(
                "The MOTD URL is invalid.",
                "Essentials",
                identityId,
                MyFontEnum.Red
            );
            return;
        }

        MyVisualScriptLogicProvider.SendChatMessage(
            uri.AbsoluteUri,
            "Essentials",
            identityId,
            MyFontEnum.White
        );
        MyVisualScriptLogicProvider.OpenSteamOverlay(uri.AbsoluteUri, identityId);
    }

    private static void Remember(ulong steamId)
    {
        KnownIds.Add(steamId);
        try
        {
            File.AppendAllLines(storagePath, new[] { steamId.ToString() });
        }
        catch (Exception e)
        {
            Plugin.Instance?.Log.Warning(e, "Failed to save known Steam id {0}", steamId);
        }
    }
}
