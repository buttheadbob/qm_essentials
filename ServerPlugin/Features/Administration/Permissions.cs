using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PluginSdk.Commands;
using Sandbox.Game.World;
using Shared.Config;
using VRage.Game.ModAPI;

namespace ServerPlugin.Features.Administration;

/// <summary>
/// Command permission rules. The master switch is off by default; when it is on, a
/// command is allowed unless a matching rule denies it. Player rules beat game-role
/// rules, a longer command path beats a shorter one, and Deny wins ties. Console
/// callers and Owners always pass, so a bad rule cannot lock the owner out.
/// </summary>
public static class CommandPermissions
{
    public const string Root = "ess";

    /// <summary>Where the live config comes from. Tests replace it; the plugin leaves the default.</summary>
    internal static Func<PluginConfig> ConfigProvider { get; set; } =
        () => Plugin.Instance?.PluginConfig;

    public static bool IsEnabled => ConfigProvider()?.EnableCommandPermissions == true;

    /// <summary>
    /// Installs the guard on the host's command dispatcher. Failure is logged and
    /// the plugin keeps running without rule enforcement, so a host update cannot
    /// make Essentials unload.
    /// </summary>
    public static bool TryInstall(Harmony harmony, Shared.Logging.IPluginLogger log)
    {
        try
        {
            MethodInfo target = AccessTools.Method(
                typeof(CommandDispatcher),
                nameof(CommandDispatcher.Handle)
            );
            MethodInfo prefix = AccessTools.Method(
                typeof(CommandPermissionPatch),
                nameof(CommandPermissionPatch.Prefix)
            );
            if (target == null || prefix == null)
                throw new MissingMethodException("CommandDispatcher.Handle or its prefix was not found.");

            harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            return true;
        }
        catch (Exception e)
        {
            log?.Warning(
                e,
                "Command permission guard could not be installed; permission rules are not enforced"
            );
            return false;
        }
    }

    /// <summary>
    /// Whether the caller may run <paramref name="commandLine"/>. Unknown or
    /// unparseable lines return true; the dispatcher reports those itself.
    /// </summary>
    public static bool IsAllowed(in CommandCaller caller, string commandLine)
    {
        if (!IsEnabled || caller.IsConsole || caller.PromoteLevel == MyPromoteLevel.Owner)
            return true;

        if (!TryGetPath(commandLine, out string[] path))
            return true;

        // The permissions commands themselves stay available to Admins, so an
        // accidental deny rule can always be inspected and removed in game.
        if (
            caller.PromoteLevel >= MyPromoteLevel.Admin
            && path.Length >= 2
            && path[0].Equals("admin", StringComparison.OrdinalIgnoreCase)
            && path[1].Equals("permissions", StringComparison.OrdinalIgnoreCase)
        )
            return true;

        PluginConfig config = ConfigProvider();
        if (config == null)
            return true;

        RuleMatch best = RuleMatch.None;
        string playerKey = caller.Name ?? "";
        string steamKey = caller.SteamId.ToString();
        foreach (CommandPermissionRule rule in config.PlayerPermissions ?? new List<CommandPermissionRule>())
        {
            if (!IsGameScope(rule))
                continue;
            if (
                !MatchesSubject(rule.Subject, playerKey)
                && !MatchesSubject(rule.Subject, steamKey)
            )
                continue;
            best = Better(best, rule, path);
        }

        string roleKey = caller.PromoteLevel.ToString();
        foreach (CommandPermissionRule rule in config.GameRolePermissions ?? new List<CommandPermissionRule>())
        {
            if (!IsGameScope(rule) || !MatchesSubject(rule.Subject, roleKey))
                continue;
            best = Better(best, rule, path);
        }

        return !best.Denied;
    }

    /// <summary>
    /// The command path without its leading <c>!</c> and without the Essentials
    /// root, so rules read like the documented <c>admin fixship</c> form.
    /// </summary>
    public static bool TryGetPath(string commandLine, out string[] path)
    {
        path = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(commandLine))
            return false;

        string line = commandLine.Trim();
        if (line[0] == '!')
            line = line.Substring(1);

        string[] tokens = line.Split(
            new[] { ' ', '\t' },
            StringSplitOptions.RemoveEmptyEntries
        );
        if (tokens.Length == 0)
            return false;

        // !help is the host's built-in listing and is never restricted.
        if (tokens[0].Equals("help", StringComparison.OrdinalIgnoreCase))
            return false;

        int start = tokens[0].Equals(Root, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (start >= tokens.Length)
        {
            path = Array.Empty<string>();
            return true;
        }

        // A bare "ess help" and "ess help <command>" are the host's help paths,
        // not feature commands.
        if (start == 1 && tokens[1].Equals("help", StringComparison.OrdinalIgnoreCase))
            return false;

        path = tokens.Skip(start).ToArray();
        return true;
    }

    /// <summary>True when a rule's command path matches the command path.</summary>
    public static bool MatchesCommand(string ruleCommand, string[] path)
    {
        if (string.IsNullOrWhiteSpace(ruleCommand))
            return false;

        string[] rule = ruleCommand
            .Trim()
            .TrimStart('!')
            .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        if (rule.Length == 0)
            return false;

        if (rule[0] == "*")
            return true;

        if (rule.Length > path.Length)
            return false;

        for (int i = 0; i < rule.Length; i++)
        {
            if (rule[i] == "*")
                return true;
            if (!rule[i].Equals(path[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    /// <summary>Number of concrete tokens in a rule, used to rank matches.</summary>
    public static int Specificity(string ruleCommand)
    {
        if (string.IsNullOrWhiteSpace(ruleCommand))
            return 0;

        return ruleCommand
            .Trim()
            .TrimStart('!')
            .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Count(token => token != "*");
    }

    private static bool IsGameScope(CommandPermissionRule rule) =>
        rule.Scope == PermissionScope.Game || rule.Scope == PermissionScope.Both;

    private static bool MatchesSubject(string subject, string candidate)
    {
        if (string.IsNullOrWhiteSpace(subject))
            return false;

        return subject.Trim().Equals(candidate ?? "", StringComparison.OrdinalIgnoreCase);
    }

    private static RuleMatch Better(RuleMatch best, CommandPermissionRule rule, string[] path)
    {
        if (!MatchesCommand(rule.Command, path))
            return best;

        int specificity = Specificity(rule.Command);
        if (specificity > best.Specificity)
            return new RuleMatch(!rule.Allowed, specificity);
        if (specificity == best.Specificity && !rule.Allowed)
            return new RuleMatch(true, specificity);

        return best;
    }

    /// <summary>Describes the effective decision for one caller and command.</summary>
    public static string Explain(in CommandCaller caller, string commandLine)
    {
        if (!TryGetPath(commandLine, out string[] path))
            return "That line is not a restrictable command.";

        string command = path.Length == 0 ? "(root)" : string.Join(" ", path);
        if (!IsEnabled)
            return $"Permissions are off; '{command}' is allowed.";

        return IsAllowed(caller, commandLine)
            ? $"'{command}' is allowed for {caller.Name}."
            : $"'{command}' is denied for {caller.Name}.";
    }

    private readonly struct RuleMatch
    {
        public static readonly RuleMatch None = new RuleMatch(false, -1);

        public RuleMatch(bool denied, int specificity)
        {
            Denied = denied;
            Specificity = specificity;
        }

        public bool Denied { get; }
        public int Specificity { get; }
    }
}

/// <summary>
/// Stops a chat command before the host dispatcher runs it when a permission rule
/// denies it. The patch only reads its arguments; it never changes them.
/// It is installed by <see cref="CommandPermissions.TryInstall"/> rather than by
/// PatchAll, so a Magnetar change that moves this method cannot stop the plugin
/// from loading; the rules then simply are not enforced and the failure is logged.
/// </summary>
internal static class CommandPermissionPatch
{
    public static bool Prefix(object[] __args, ref bool __result)
    {
        try
        {
            if (__args == null || __args.Length < 3)
                return true;
            if (!(__args[0] is string message) || !(__args[1] is CommandCaller caller))
                return true;

            if (CommandPermissions.IsAllowed(caller, message))
                return true;

            if (__args[2] is ICommandResponder responder)
            {
                responder.Send(
                    CommandReply.Error("You do not have permission to use that command.")
                        .WithAuthor("Essentials"),
                    caller
                );
            }

            __result = true;
            return false;
        }
        catch (Exception e)
        {
            Plugin.Instance?.Log.Warning(e, "Command permission check failed; allowing the command");
            return true;
        }
    }
}

[CommandRoot("ess", "Essentials", "Essentials server commands")]
public sealed class PermissionsCommands : CommandModule
{
    [Command("admin permissions", "Show whether command permissions are enabled and how many rules exist.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Overview()
    {
        PluginConfig config = Plugin.Instance?.PluginConfig;
        if (config == null)
            return "Configuration is not loaded.";

        return $"Command permissions are {(config.EnableCommandPermissions ? "on" : "off")}. "
            + $"{config.PlayerPermissions?.Count ?? 0} player rule(s), "
            + $"{config.GameRolePermissions?.Count ?? 0} game-role rule(s), "
            + $"{config.DiscordRolePermissions?.Count ?? 0} Discord-role rule(s).";
    }

    [Command("admin permissions on", "Enable command permission enforcement.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Enable()
    {
        if (Plugin.Instance?.PluginConfig is not PluginConfig config)
            return "Configuration is not loaded.";

        config.EnableCommandPermissions = true;
        return "Command permissions are now on.";
    }

    [Command("admin permissions off", "Disable command permission enforcement.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Disable()
    {
        if (Plugin.Instance?.PluginConfig is not PluginConfig config)
            return "Configuration is not loaded.";

        config.EnableCommandPermissions = false;
        return "Command permissions are now off.";
    }

    [Command("admin permissions list", "List the configured command permission rules.")]
    [Permission(MyPromoteLevel.Admin)]
    public IEnumerable<string> List()
    {
        PluginConfig config = Plugin.Instance?.PluginConfig;
        if (config == null)
            yield break;

        List<string> lines = new List<string>();
        AddRules(lines, "Player", config.PlayerPermissions);
        AddRules(lines, "Game role", config.GameRolePermissions);
        AddRules(lines, "Discord role", config.DiscordRolePermissions);

        if (lines.Count == 0)
            lines.Add("No command permission rules are configured.");

        foreach (string line in lines)
            yield return line;
    }

    [Command("admin permissions check", "Check whether a player may run a command.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Check(string playerName, string command)
    {
        MyPlayer player = Utilities.GetPlayerByNameOrId(playerName) is IMyPlayer found
            ? Utilities.GetPlayerByIdentityId(found.IdentityId)
            : null;
        if (player == null)
            return $"Player '{playerName}' is not online.";

        CommandCaller caller = new CommandCaller(
            player.Id.SteamId,
            player.Identity?.IdentityId ?? 0,
            player.DisplayName,
            MySession.Static.GetUserPromoteLevel(player.Id.SteamId)
        );

        return CommandPermissions.Explain(caller, "!" + command.TrimStart('!'));
    }

    private static void AddRules(
        List<string> lines,
        string kind,
        List<CommandPermissionRule> rules
    )
    {
        if (rules == null)
            return;

        foreach (CommandPermissionRule rule in rules)
        {
            lines.Add(
                $"{kind} '{rule.Subject}': {(rule.Allowed ? "allow" : "deny")} "
                    + $"'{rule.Command}' [{rule.Scope}]"
            );
        }
    }
}
