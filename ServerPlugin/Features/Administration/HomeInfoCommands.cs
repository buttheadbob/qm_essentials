using System;
using System.Collections.Generic;
using System.Linq;
using PluginSdk.Commands;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using Shared.Config;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;
using ServerPlugin.Features.Support;
using static ServerPlugin.InvariantText;

namespace ServerPlugin.Features.Administration;

[CommandRoot("ess", "Essentials", "Essentials server commands")]
public sealed class HomeInfoCommands : EssentialsCommandModule
{
    private static readonly Dictionary<ulong, DateTime> HomeCooldowns =
        new Dictionary<ulong, DateTime>();

    [Command("home add", "Save your current position as a home.")]
    [Permission(MyPromoteLevel.None)]
    public string HomeAdd(string homeName)
    {
        if (!HomesEnabled())
            return "Homes are not enabled for this server.";

        if (!TryGetCallerPlayerForHomes(out MyPlayer player, out string error))
            return error;

        int maxHomes = GetHomeLimit();
        return HomeStore.TryAdd(
            Context.Caller.SteamId,
            homeName,
            player.GetPosition(),
            maxHomes,
            out error
        )
            ? "Home successfully added."
            : error;
    }

    [Command("home del", "Delete a saved home.")]
    [Permission(MyPromoteLevel.None)]
    public string HomeDel(string homeName)
    {
        if (!HomesEnabled())
            return "Homes are not enabled for this server.";

        if (Context.Caller.IsConsole || Context.Caller.SteamId == 0)
            return "Only players can use homes.";

        return HomeStore.TryRemove(Context.Caller.SteamId, homeName)
            ? "Home successfully removed."
            : "The stated home does not exist.";
    }

    [Command("home list", "List your saved homes.")]
    [Permission(MyPromoteLevel.None)]
    public string HomeList()
    {
        if (!HomesEnabled())
            return "Homes are not enabled for this server.";

        if (Context.Caller.IsConsole || Context.Caller.SteamId == 0)
            return "Only players can use homes.";

        List<string> homes = HomeStore.List(Context.Caller.SteamId);
        return homes.Count == 0
            ? "You do not have any homes."
            : "List of homes: " + string.Join(", ", homes);
    }

    [Command("home goto", "Teleport to a saved home.")]
    [Permission(MyPromoteLevel.None)]
    public string HomeGoto(string homeName)
    {
        if (!HomesEnabled())
            return "Homes are not enabled for this server.";

        if (!TryGetCallerPlayerForHomes(out MyPlayer player, out string error))
            return error;

        if (
            player.Controller?.ControlledEntity is MyCockpit
            || player.Character?.UsingEntity is MyCockpit
        )
            return "You cannot use !ess home while in control of a grid.";

        PluginConfig config = Plugin.Instance?.PluginConfig;
        DateTime now = DateTime.UtcNow;
        if (config?.HomeCooldownSeconds > 0 && HomeCooldowns.TryGetValue(Context.Caller.SteamId, out DateTime until) && until > now)
        {
            int remaining = (int)Math.Ceiling((until - now).TotalSeconds);
            return Inv($"Home teleport is on cooldown for {remaining} seconds.");
        }

        if (config?.EnableHomeCombatBlock == true && EnemyNearby(player, config.HomeEnemyDistance))
            return "You cannot teleport home while enemies are nearby.";

        if (!HomeStore.TryGet(Context.Caller.SteamId, homeName, out Vector3D targetPosition))
            return "The stated home does not exist.";

        MyVisualScriptLogicProvider.SetPlayersPosition(Context.Caller.IdentityId, targetPosition);
        player.Character?.Physics?.ClearSpeed();

        if (config?.HomeCooldownSeconds > 0)
            HomeCooldowns[Context.Caller.SteamId] = now.AddSeconds(config.HomeCooldownSeconds);

        return $"Teleported to '{homeName}'.";
    }

    private int GetHomeLimit() => HomeLimits.ForPlayer(Context.Caller.SteamId);

    private static bool EnemyNearby(MyPlayer player, int distance)
    {
        if (distance <= 0 || player.Identity == null)
            return false;

        MyFaction playerFaction = MySession.Static.Factions.TryGetPlayerFaction(
            player.Identity.IdentityId
        ) as MyFaction;
        Vector3D position = player.Character?.PositionComp.GetPosition() ?? player.GetPosition();
        double distanceSquared = (double)distance * distance;

        foreach (MyPlayer other in MySession.Static.Players.GetOnlinePlayers())
        {
            if (other.Identity == null || other.Identity.IdentityId == player.Identity.IdentityId)
                continue;
            if (other.Character == null || other.Character.IsDead || other.Character.MarkedForClose)
                continue;
            if (Vector3D.DistanceSquared(other.Character.PositionComp.GetPosition(), position) > distanceSquared)
                continue;

            MyFaction otherFaction = MySession.Static.Factions.TryGetPlayerFaction(
                other.Identity.IdentityId
            ) as MyFaction;
            if (playerFaction != null && otherFaction != null)
            {
                if (playerFaction.FactionId == otherFaction.FactionId)
                    continue;

                Tuple<MyRelationsBetweenFactions, int> relation =
                    MySession.Static.Factions.GetRelationBetweenFactions(
                        playerFaction.FactionId,
                        otherFaction.FactionId
                    );
                if (relation.Item1 == MyRelationsBetweenFactions.Friends)
                    continue;
            }

            return true;
        }

        return false;
    }

    [Command("admin homes list", "List a player's saved homes.")]
    [Permission(MyPromoteLevel.Admin)]
    public string AdminHomesList(string playerName)
    {
        if (!TryResolvePlayer(playerName, out PlayerLookup player))
            return $"Player '{playerName}' not found.";

        List<string> homes = HomeStore.List(player.SteamId);
        if (homes.Count == 0)
            return $"Player '{player.DisplayName}' has no homes.";

        List<string> lines = new List<string>
        {
            $"Homes of {player.DisplayName} ({player.SteamId}):",
        };
        foreach (string name in homes)
        {
            lines.Add(
                HomeStore.TryGet(player.SteamId, name, out Vector3D position)
                    ? $"{name}: {CoordinateText.Vector(position)}"
                    : name
            );
        }

        return JoinWith('\n', lines);
    }

    [Command("admin homes delete", "Delete one of a player's saved homes.")]
    [Permission(MyPromoteLevel.Admin)]
    public string AdminHomesDelete(string playerName, string homeName)
    {
        if (!TryResolvePlayer(playerName, out PlayerLookup player))
            return $"Player '{playerName}' not found.";

        string refusal = RankProtection.SteamIdRefusal(
            Context.Caller,
            player.SteamId,
            "delete a home of",
            player.DisplayName
        );
        if (refusal != null)
            return refusal;

        return HomeStore.TryRemove(player.SteamId, homeName)
            ? $"Deleted home '{homeName}' of {player.DisplayName}."
            : $"Player '{player.DisplayName}' has no home named '{homeName}'.";
    }

    [Command("admin homes clear", "Delete every saved home of a player.")]
    [Permission(MyPromoteLevel.Admin)]
    public string AdminHomesClear(string playerName)
    {
        if (!TryResolvePlayer(playerName, out PlayerLookup player))
            return $"Player '{playerName}' not found.";

        string refusal = RankProtection.SteamIdRefusal(
            Context.Caller,
            player.SteamId,
            "delete the homes of",
            player.DisplayName
        );
        if (refusal != null)
            return refusal;

        IReadOnlyList<string> homes = HomeStore.List(player.SteamId);
        int removed = 0;
        foreach (string name in homes)
        {
            if (HomeStore.TryRemove(player.SteamId, name))
                removed++;
        }

        return Inv($"Deleted {removed} home(s) of {player.DisplayName}.");
    }

    [Command("info list", "List configured info commands.")]
    [Permission(MyPromoteLevel.None)]
    public string InfoList()
    {
        List<string> commands = InfoCommandHandler.ConfiguredNames(Plugin.Instance?.PluginConfig);

        return commands.Count == 0
            ? "No info commands are configured."
            : string.Join(", ", commands);
    }

    private static bool HomesEnabled() => Plugin.Instance?.PluginConfig?.HomesEnabled == true;

    private bool TryGetCallerPlayerForHomes(out MyPlayer player, out string error)
    {
        player = null;
        if (
            Context.Caller.IsConsole
            || Context.Caller.SteamId == 0
            || Context.Caller.IdentityId == 0
        )
        {
            error = "Only players can use homes.";
            return false;
        }

        player = Utilities.GetPlayerByIdentityId(Context.Caller.IdentityId);
        if (player?.Character == null)
        {
            error = "You need to spawn into a character first.";
            return false;
        }

        error = null;
        return true;
    }
}
