using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Shared.Config;
using static ServerPlugin.InvariantText;

namespace ServerPlugin.Features.Administration;

/// <summary>One command permission rule as Sens Essentials stored it.</summary>
internal readonly struct SensRule
{
    public SensRule(string command, bool allowed)
    {
        Command = command;
        Allowed = allowed;
    }

    /// <summary>The command path as typed, for example "grids setowner".</summary>
    public string Command { get; }

    public bool Allowed { get; }
}

/// <summary>What importing the rules of one player produced.</summary>
internal sealed class SensRuleMapping
{
    /// <summary>The rules written for the new config, one per Essentials command they cover.</summary>
    public List<CommandPermissionRule> Rules { get; } = new List<CommandPermissionRule>();

    /// <summary>One line per source rule that was mapped, naming the Essentials commands it became.</summary>
    public List<string> Mapped { get; } = new List<string>();

    /// <summary>Rules or commands that could not be mapped, with the reason.</summary>
    public List<string> Skipped { get; } = new List<string>();

    /// <summary>Things the admin should look at, for example an allow rule for everything.</summary>
    public List<string> Warnings { get; } = new List<string>();
}

/// <summary>
/// Maps the command paths of Sens Essentials permission rules to the command paths of this plugin.
/// A Sens rule names a Torch path such as "grids setowner" and matches that command and everything
/// below it; the same command here is "admin setgridowner". Each rule is expanded to the Sens
/// commands it covers, the most specific rule wins for each of them as it did in Sens (longer
/// rule first, Deny on a tie), and one rule is written per Essentials command, so a broad rule and
/// a narrow exception keep their meaning after the paths change. The same table maps the command
/// lines of imported auto command steps.
/// </summary>
internal static class SensCommandMap
{
    /// <summary>
    /// Every command of Sens Essentials that a rule can name, and the command that replaces it. A
    /// command with no replacement has a null path and a note. The table follows Docs/Migration.md.
    /// </summary>
    private static readonly (string Old, string New, string Note)[] Table =
    {
        ("admin stats", "admin stats", null),
        ("admin playercount", "admin playercount", null),
        ("admin playerlist", "admin playerlist", null),
        (
            "admin leavesharedconfig",
            null,
            "shared configs are replaced by named config profiles in the Quasar page"
        ),
        ("admin runauto", "admin runauto", null),
        ("admin runpreset", "admin runpreset", null),
        ("admin runcleanup", "admin runcleanup", null),
        ("admin cancelauto", "admin cancelauto", null),
        ("admin cancelautobyindex", "admin cancelautobyindex", null),
        ("admin listauto", "admin listauto", null),
        ("admin listrunningauto", "admin listauto", null),
        ("admin setrank", "admin setrank", null),
        ("admin reserve", "admin reserve", null),
        ("admin unreserve", "admin unreserve", null),
        ("admin refill", "admin refill", null),
        ("admin give", "admin give", null),
        ("admin mute", "admin mute", null),
        ("admin unmute", "admin unmute", null),
        ("admin list mute", "admin list mute", null),
        ("sutils refillSuit", "admin refillsuit", null),
        ("blocks on", "admin blocks on", null),
        ("blocks off", "admin blocks off", null),
        ("blocks remove", "admin blocks remove", null),
        ("blocks count", "admin blocks count", null),
        ("cleanup scan", "admin cleanup scan", null),
        ("cleanup list", "admin cleanup list", null),
        ("cleanup delete", "admin cleanup delete", null),
        ("cleanup delete floatingobjects", "admin cleanup delete floatingobjects", null),
        ("cleanup conditions", "admin cleanup help", null),
        ("cleanup help", "admin cleanup help", null),
        ("economy give", "admin econ give", null),
        ("economy take", "admin econ take", null),
        ("economy set", "admin econ set", null),
        ("economy reset", "admin econ reset", null),
        ("economy top", "econ top", null),
        ("economy check", "econ check", null),
        ("economy pay", "econ pay", null),
        ("entities refresh", "entities refresh", null),
        ("entities stop", "admin entities stop", null),
        ("entities delete", "admin entities delete", null),
        ("entities kill", "admin entities kill", null),
        ("entities find", "admin entities find", null),
        ("entities poweroff", "admin entities poweroff", null),
        ("entities poweron", "admin entities poweron", null),
        ("entities eject", "admin entities eject", null),
        ("grids setowner", "admin setgridowner", null),
        ("grids ejectall", "admin grids ejectall", null),
        ("grids static large", "admin grids static large", null),
        ("grids stopall", "admin grids stopall", null),
        ("grids list", "grids list", null),
        ("grids export", "admin grids export", null),
        ("grids import", "admin grids import", null),
        ("info", "info", null),
        ("info list", "info list", null),
        ("say", "admin say", null),
        ("tp", "admin tp", null),
        ("tpto", "admin tpto", null),
        ("tphere", "admin tphere", null),
        ("w", "msg", null),
        ("kick", "admin kick", null),
        ("ban", "admin ban", null),
        ("unban", "admin unban", null),
        ("motd", "motd", null),
        ("vote", "vote", null),
        ("vote cancel", "admin vote cancel", null),
        ("vote list", "vote list", null),
        ("vote debug", "admin vote debug", null),
        ("vote reset", "admin vote reset", null),
        ("yes", "vote yes", null),
        ("no", "vote no", null),
        ("voxels reset all", "admin voxels reset all", null),
        ("voxels cleanup asteroids", "admin voxels cleanup asteroids", null),
        ("voxels cleanup distant", "admin voxels cleanup distant", null),
        ("voxels reset planets", "admin voxels reset planets", null),
        ("voxels reset planet", "admin voxels reset planet", null),
        ("voxels reset area", "admin voxels reset area", null),
        ("voxels reset gps", "admin voxels reset gps", null),
        ("identity clean", "admin identity clean", null),
        ("identity purge", "admin identity purge", null),
        ("identity clear", "admin identity clear", null),
        ("rep wipe", "admin rep wipe", null),
        ("faction clean", "admin faction clean", null),
        ("faction remove", "admin faction remove", null),
        ("faction info", "admin faction info", null),
        ("sandbox clean", "admin sandbox clean", null),
    };

    private static readonly char[] Space = { ' ', '\t' };

    /// <summary>The pairs of the table, for tests that check every target is a real command.</summary>
    internal static IEnumerable<(string Old, string New)> Pairs() =>
        Table.Select(row => (row.Old, row.New));

    /// <summary>
    /// The words of a rule's command: no leading "!" and single spaces. A "*" stays a word: Sens only
    /// reads a rule of "*" alone as a wildcard, and a "*" anywhere else is text that no command ever
    /// matched there (a path already covers everything below it, so "admin *" never worked). An empty
    /// result means the rule names nothing.
    /// </summary>
    internal static string[] Words(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return Array.Empty<string>();

        return command.Trim().TrimStart('!').Split(Space, StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Maps the rules of one player. <paramref name="subject"/> is the Steam id the new rules
    /// carry and <paramref name="label"/> names the player in report lines. <paramref name="registry"/>
    /// is the table of commands this plugin has; a target that is not in it is reported and left out. Pass
    /// null to skip that check.
    /// </summary>
    internal static SensRuleMapping MapRules(
        string subject,
        string label,
        IReadOnlyList<SensRule> source,
        CommandLevelTable registry
    )
    {
        SensRuleMapping result = new SensRuleMapping();

        // Identical rules collapse into one; a Deny beats an Allow of the same path, as in Sens.
        List<string[]> words = new List<string[]>();
        List<bool> allowed = new List<bool>();
        foreach (SensRule rule in source)
        {
            string[] ruleWords = Words(rule.Command);
            if (ruleWords.Length == 0)
            {
                result.Skipped.Add($"Rule '{rule.Command}' of {label}: the command is empty, so it matched nothing");
                continue;
            }

            if (ruleWords.Length > 1 && ruleWords.Contains("*"))
            {
                result.Warnings.Add(
                    $"Rule {AccessName(rule.Allowed)} '{JoinWith(' ', ruleWords)}' of {label}: only a rule of * alone is a wildcard in Sens Essentials, "
                        + "so this rule never matched a command there and was not imported"
                );
                continue;
            }

            int index = IndexOf(words, ruleWords);
            if (index < 0)
            {
                words.Add(ruleWords);
                allowed.Add(rule.Allowed);
            }
            else if (!rule.Allowed)
            {
                allowed[index] = false;
            }
        }

        // A rule of * covers every command; it keeps its path and has the lowest rank, as in Sens.
        int wildcard = IndexOf(words, new[] { "*" });
        if (wildcard >= 0)
        {
            result.Rules.Add(NewRule(subject, "*", allowed[wildcard]));
            result.Mapped.Add(
                $"Rule {AccessName(allowed[wildcard])} '*' of {label} -> '*' (every Essentials command)"
            );
            if (allowed[wildcard])
                result.Warnings.Add(
                    $"{label}: an Allow rule of * lends every Essentials command, up to the Admin rank, to this player."
                );
        }

        // The Sens commands each rule covers, and the rule that decides each of them.
        Dictionary<int, int> winner = new Dictionary<int, int>();
        HashSet<int> covered = new HashSet<int>();
        HashSet<int> matchedAny = new HashSet<int>();
        for (int rule = 0; rule < words.Count; rule++)
        {
            if (rule == wildcard)
                continue;

            for (int leaf = 0; leaf < Table.Length; leaf++)
            {
                if (!StartsWith(LeafWords(leaf), words[rule]))
                    continue;

                matchedAny.Add(rule);
                covered.Add(leaf);
            }

            if (!matchedAny.Contains(rule))
            {
                result.Skipped.Add(
                    $"Rule {AccessName(allowed[rule])} '{JoinWith(' ', words[rule])}' of {label}: "
                        + "no Essentials command matches it (a Torch command, a command of another plugin, "
                        + "or a path longer than any command), so it was not imported"
                );
            }
        }

        foreach (int leaf in covered.OrderBy(value => value))
        {
            int best = -1;
            for (int rule = 0; rule < words.Count; rule++)
            {
                if (rule == wildcard || !StartsWith(LeafWords(leaf), words[rule]))
                    continue;

                if (
                    best < 0
                    || words[rule].Length > words[best].Length
                    || (words[rule].Length == words[best].Length && !allowed[rule])
                )
                    best = rule;
            }

            winner[leaf] = best;
        }

        // One rule per Essentials command; two Sens commands that became one must agree, or Deny wins.
        Dictionary<string, bool> emitted = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        List<string> order = new List<string>();
        Dictionary<int, List<string>> becameBy = new Dictionary<int, List<string>>();
        foreach (int leaf in covered.OrderBy(value => value))
        {
            (string old, string target, string note) = Table[leaf];
            int rule = winner[leaf];
            if (target == null)
            {
                result.Skipped.Add(
                    $"Command '{old}' of {label}: it has no Essentials equivalent ({note}), so its rule was not imported"
                );
                continue;
            }

            if (registry != null && registry.Count > 0 && !registry.Covers(Words(target)))
            {
                result.Skipped.Add(
                    $"Command '{old}' of {label}: its replacement '{target}' is not a command of this version, so its rule was not imported"
                );
                continue;
            }

            if (emitted.TryGetValue(target, out bool known))
            {
                if (known != allowed[rule])
                {
                    emitted[target] = false;
                    result.Warnings.Add(
                        $"{label}: Sens commands that are now '{target}' had both Allow and Deny rules; Deny was kept."
                    );
                }
            }
            else
            {
                emitted[target] = allowed[rule];
                order.Add(target);
            }

            if (!becameBy.TryGetValue(rule, out List<string> list))
            {
                list = new List<string>();
                becameBy[rule] = list;
            }

            if (!list.Contains(target))
                list.Add(target);
        }

        foreach (string target in order)
            result.Rules.Add(NewRule(subject, target, emitted[target]));

        for (int rule = 0; rule < words.Count; rule++)
        {
            if (rule == wildcard)
                continue;

            if (becameBy.TryGetValue(rule, out List<string> targets))
            {
                result.Mapped.Add(
                    $"Rule {AccessName(allowed[rule])} '{JoinWith(' ', words[rule])}' of {label} -> {Describe(targets)}"
                );
            }
            else if (matchedAny.Contains(rule) && !winner.ContainsValue(rule))
            {
                result.Skipped.Add(
                    $"Rule {AccessName(allowed[rule])} '{JoinWith(' ', words[rule])}' of {label}: "
                        + "a more specific rule decides every command it names, so it adds nothing"
                );
            }
        }

        return result;
    }

    /// <summary>
    /// Maps an auto command step line of Sens Essentials to a line this plugin can run. Sens ran any
    /// command of the host; a step here reaches only the "!ess" commands, so a line is carried over when
    /// its Sens command is in the table, and reported when it cannot run. A line that is already an
    /// "!ess" command is kept when its command exists. <paramref name="commandPaths"/> holds the command
    /// paths of this plugin without the root ("admin kick"); pass null to skip the check against them.
    /// </summary>
    /// <param name="line">The line of the step as Sens stored it.</param>
    /// <param name="commandPaths">The command paths of this plugin, or null.</param>
    /// <param name="mapped">The line to keep: the mapped line, or the original when it cannot run.</param>
    /// <param name="problem">Why the line cannot run, or null.</param>
    /// <returns>True when the line can run.</returns>
    internal static bool TryMapStepLine(
        string line,
        HashSet<string> commandPaths,
        out string mapped,
        out string problem
    )
    {
        mapped = line;
        problem = null;

        string body = (line ?? "").Trim().TrimStart('!').TrimStart();
        List<(int Start, string Text)> tokens = Tokenize(body);
        if (tokens.Count == 0)
            return true;

        if (string.Equals(tokens[0].Text, "ess", StringComparison.OrdinalIgnoreCase))
        {
            // The host answers "!ess" and "!ess help" itself, so they are not in the table of commands.
            List<string> after = tokens.Skip(1).Select(t => t.Text).ToList();
            if (
                commandPaths == null
                || after.Count == 0
                || string.Equals(after[0], "help", StringComparison.OrdinalIgnoreCase)
                || ResolvedLength(commandPaths, after) > 0
            )
                return true;

            problem = "it is not a command of Essentials";
            return false;
        }

        string[] spoken = tokens.Select(token => token.Text).ToArray();
        int row = -1;
        int rowLength = 0;
        for (int i = 0; i < Table.Length; i++)
        {
            string[] leaf = LeafWords(i);
            if (leaf.Length <= rowLength || leaf.Length > spoken.Length)
                continue;

            if (StartsWith(spoken, leaf))
            {
                row = i;
                rowLength = leaf.Length;
            }
        }

        if (row < 0)
        {
            problem =
                "it is not a Sens Essentials command Essentials replaces, and a step reaches only the !ess commands; "
                + "use an !ess command or a Save, Restart, Stop, Announce or Notify step";
            return false;
        }

        (string old, string target, string note) = Table[row];
        if (target == null)
        {
            problem = $"'{old}' has no Essentials equivalent ({note})";
            return false;
        }

        string rest = tokens.Count > rowLength ? body.Substring(tokens[rowLength].Start) : "";
        string candidate = "!ess " + target + (rest.Length > 0 ? " " + rest : "");
        if (commandPaths != null)
        {
            List<string> words = Tokenize(target + " " + rest).Select(t => t.Text).ToList();
            if (ResolvedLength(commandPaths, words) < Words(target).Length)
            {
                problem = $"its Essentials form '{candidate}' is not a command of Essentials";
                return false;
            }
        }

        mapped = candidate;
        return true;
    }

    /// <summary>The number of leading words of <paramref name="words"/> that form the longest known command path.</summary>
    private static int ResolvedLength(HashSet<string> commandPaths, List<string> words)
    {
        int found = 0;
        StringBuilder path = new StringBuilder();
        for (int i = 0; i < words.Count; i++)
        {
            if (i > 0)
                path.Append(' ');
            path.Append(words[i]);
            if (commandPaths.Contains(path.ToString()))
                found = i + 1;
        }

        return found;
    }

    private static List<(int Start, string Text)> Tokenize(string text)
    {
        List<(int Start, string Text)> tokens = new List<(int Start, string Text)>();
        int index = 0;
        while (index < text.Length)
        {
            if (text[index] == ' ' || text[index] == '\t')
            {
                index++;
                continue;
            }

            int start = index;
            while (index < text.Length && text[index] != ' ' && text[index] != '\t')
                index++;
            tokens.Add((start, text.Substring(start, index - start)));
        }

        return tokens;
    }

    private static string Describe(List<string> targets)
    {
        const int Shown = 4;
        if (targets.Count <= Shown)
            return "'" + JoinWith(',', targets).Replace(",", "', '") + "'";

        return "'"
            + JoinWith(',', targets.Take(Shown)).Replace(",", "', '")
            + Inv($"' and {targets.Count - Shown} more");
    }

    private static string AccessName(bool allowed) => allowed ? "Allow" : "Deny";

    private static CommandPermissionRule NewRule(string subject, string command, bool allowed) =>
        new CommandPermissionRule
        {
            Subject = subject,
            Command = command,
            Allowed = allowed,
            Scope = PermissionScope.Both,
        };

    private static string[] LeafWords(int index) =>
        Table[index].Old.Split(Space, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>True when <paramref name="whole"/> begins with the words of <paramref name="start"/>.</summary>
    private static bool StartsWith(string[] whole, string[] start)
    {
        if (start.Length > whole.Length)
            return false;

        for (int i = 0; i < start.Length; i++)
        {
            if (!string.Equals(whole[i], start[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static int IndexOf(List<string[]> list, string[] words)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Length == words.Length && StartsWith(list[i], words))
                return i;
        }

        return -1;
    }
}
