using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PluginSdk;
using PluginSdk.Commands;
using Sandbox;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using ServerPlugin.Features.Core;
using Shared.Config;
using Shared.Core;
using Shared.Logging;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace ServerPlugin.AutoCommands;

/// <summary>
/// Reads <see cref="PluginConfig.AutoCommands"/>, keeps one
/// <see cref="AutoCommandRuntime"/> per configured command, and feeds the game
/// facts to their trigger evaluation once a second. The runs themselves and their
/// shell waits belong to <see cref="StepDirector"/>; this class only owns config,
/// triggers, votes and the step actions.
/// </summary>
public sealed class AutoCommandExecutor
{
    private readonly PluginConfig config;
    private readonly IPluginLogger log;
    private readonly CommandDispatcher dispatcher;
    private readonly AutoCommandResponder responder;
    private readonly VoteService votes;

    private readonly CommandCaller serverCaller = new CommandCaller(
        0UL,
        0L,
        "Server",
        MyPromoteLevel.Owner,
        isConsole: true
    );

    private readonly Dictionary<string, AutoCommandRuntime> runtimes = new Dictionary<
        string,
        AutoCommandRuntime
    >(StringComparer.Ordinal);

    private List<AutoCommand> runtimeSource;
    private DateTime lastEvaluation = DateTime.MinValue;
    private int worldGeneration = -1;
    private static readonly List<AutoCommand> NoCommands = new List<AutoCommand>();

    public AutoCommandExecutor(PluginConfig config, IPluginLogger log)
    {
        this.config = config;
        this.log = log;

        responder = new AutoCommandResponder(log);

        CommandRegistry registry = new CommandRegistry();
        registry.RegisterAssembly(typeof(EssentialsModule).Assembly);
        dispatcher = new CommandDispatcher(registry, (message, ex) => log.Error(ex, message));

        StepDirector.StepExecutor = ExecuteStep;
        StepDirector.ErrorHandler = (error, message) => log.Error(error, message);

        votes = new VoteService(
            () => DateTime.UtcNow,
            () => config.VoteDurationSeconds,
            ResolveVoteTarget
        );
    }

    internal IPluginLogger Log => log;

    public void Dispose()
    {
        foreach (AutoCommandRuntime runtime in runtimes.Values)
            runtime.Cancel();
        runtimes.Clear();
        StepDirector.Clear();
        StepDirector.StepExecutor = null;
    }

    public string RestartSequenceName => config.OnRestartSequence ?? "";

    public string ShutdownSequenceName => config.OnShutdownSequence ?? "";

    /// <summary>Called every simulation frame from the plugin update loop.</summary>
    public void Update()
    {
        if (config == null)
            return;

        StepDirector.Update();

        if (!config.Enabled)
            return;

        if (worldGeneration != WorldSession.Current)
        {
            worldGeneration = WorldSession.Current;
            StepDirector.Clear();
            foreach (AutoCommandRuntime runtime in runtimes.Values)
                runtime.ResetWorld();
            lastEvaluation = DateTime.MinValue;
        }

        if (!WorldSession.IsLoaded)
            return;

        DateTime now = DateTime.UtcNow;
        if ((now - lastEvaluation).TotalSeconds < 1.0)
            return;
        lastEvaluation = now;

        EnsureRuntimes();
        TriggerFacts facts = SampleFacts();
        foreach (AutoCommandRuntime runtime in runtimes.Values.ToList())
            runtime.Update(facts);

        VoteOutcome? outcome = votes.Tick(now);
        if (outcome is { } finished)
        {
            Announce(
                $"Vote '{finished.Name}' {(finished.Passed ? "passed" : "failed")} "
                    + $"({finished.Yes}/{finished.Total}).",
                null
            );
            if (finished.Passed)
                finished.Target.Start();
        }
    }

    // ----- Configuration / runtimes --------------------------------------

    private void EnsureRuntimes()
    {
        List<AutoCommand> commands = config.AutoCommands ?? NoCommands;
        bool idsChanged = AssignMissingIds(commands);
        if (idsChanged)
            config.NotifyChanged(nameof(PluginConfig.AutoCommands));

        bool sameList =
            ReferenceEquals(runtimeSource, commands) && runtimes.Count == commands.Count;
        if (sameList)
        {
            HashSet<string> currentIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (AutoCommand command in commands)
            {
                currentIds.Add(command.Id);
                if (runtimes.TryGetValue(command.Id, out AutoCommandRuntime runtime))
                    runtime.UpdateConfig(command);
            }

            List<string> removed = runtimes
                .Keys.Where(id => !currentIds.Contains(id))
                .ToList();
            foreach (string id in removed)
            {
                runtimes[id].Cancel();
                runtimes.Remove(id);
            }
            return;
        }

        Dictionary<string, AutoCommandRuntime> next = new Dictionary<
            string,
            AutoCommandRuntime
        >(StringComparer.Ordinal);

        foreach (AutoCommand command in commands)
        {
            if (runtimes.TryGetValue(command.Id, out AutoCommandRuntime existing))
            {
                existing.UpdateConfig(command);
                next[command.Id] = existing;
            }
            else
            {
                next[command.Id] = new AutoCommandRuntime(
                    command.Id,
                    command,
                    () => DateTime.UtcNow,
                    message => log.Info(message)
                );
            }
        }

        foreach (KeyValuePair<string, AutoCommandRuntime> pair in runtimes)
        {
            if (!next.ContainsKey(pair.Key))
                pair.Value.Cancel();
        }

        runtimes.Clear();
        foreach (KeyValuePair<string, AutoCommandRuntime> pair in next)
            runtimes[pair.Key] = pair.Value;

        runtimeSource = commands;
    }

    private static bool AssignMissingIds(List<AutoCommand> commands)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        bool changed = false;

        for (int i = 0; i < commands.Count; i++)
        {
            AutoCommand command = commands[i];
            if (string.IsNullOrWhiteSpace(command.Id) || !seen.Add(command.Id))
            {
                command.Id = Guid.NewGuid().ToString("N");
                seen.Add(command.Id);
                commands[i] = command;
                changed = true;
            }
        }

        return changed;
    }

    private TriggerFacts SampleFacts() =>
        new TriggerFacts(
            Utilities.GetOnlinePlayerCount(),
            MyEntities.GetEntities().OfType<MyCubeGrid>().Count(),
            Math.Min(Sync.ServerSimulationRatio, 1.0)
        );

    private AutoCommandRuntime FindRuntime(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        EnsureRuntimes();
        foreach (AutoCommandRuntime runtime in runtimes.Values)
        {
            if (string.Equals(runtime.Name, name, StringComparison.OrdinalIgnoreCase))
                return runtime;
        }

        return null;
    }

    // ----- Manual control -------------------------------------------------

    /// <summary>Whether the named command has a run going.</summary>
    public bool IsRunning(string name) => FindRuntime(name)?.RunningCount > 0;

    /// <summary>Starts the auto command with the given name, regardless of trigger.</summary>
    public bool RunByName(string name)
    {
        AutoCommandRuntime runtime = FindRuntime(name);
        if (runtime == null)
            return false;

        if (runtime.RunningCount > 0)
        {
            log.Info(
                "Auto command '{0}' is already running; skipping (runauto)",
                runtime.Name
            );
            return false;
        }

        return runtime.Start("runauto");
    }

    /// <summary>Cancels running instances of the named auto command. Returns how many were cancelled.</summary>
    public int CancelByName(string name)
    {
        AutoCommandRuntime runtime = FindRuntime(name);
        if (runtime == null)
            return 0;

        int count = runtime.RunningCount;
        runtime.Cancel();
        return count;
    }

    /// <summary>Cancels one running auto command by 1-based list index.</summary>
    public bool CancelByIndex(int index, out string name)
    {
        name = null;
        List<StepDirector.RunInfo> runs = StepDirector.SnapshotDetails();
        if (index < 1 || index > runs.Count)
            return false;

        StepDirector.RunInfo run = runs[index - 1];
        name = string.IsNullOrEmpty(run.Source) ? "(unnamed)" : run.Source;
        StepDirector.Stop(run.Handle);
        return true;
    }

    // ----- Observation ----------------------------------------------------

    /// <summary>The one snapshot every surface renders.</summary>
    public SchedulerSnapshot Snapshot()
    {
        EnsureRuntimes();
        SchedulerSnapshot snapshot = new SchedulerSnapshot();
        List<StepDirector.RunInfo> runs = StepDirector.SnapshotDetails();

        foreach (AutoCommandRuntime runtime in runtimes.Values.OrderBy(rt => rt.Name, StringComparer.OrdinalIgnoreCase))
        {
            snapshot.Commands.Add(
                new AutoCommandInfo
                {
                    Id = runtime.Id,
                    Name = string.IsNullOrEmpty(runtime.Name) ? "(unnamed)" : runtime.Name,
                    Trigger = runtime.Config.Trigger.ToString(),
                    StepCount = runtime.Config.Steps?.Count ?? 0,
                    RunningCount = runs.Count(run => ReferenceEquals(run.Owner, runtime)),
                    NextRunUtc = runtime.NextRunUtc,
                    LastRunUtc = runtime.LastRunUtc,
                    Problem = runtime.Problem,
                }
            );
        }

        foreach (StepDirector.RunInfo run in runs)
        {
            snapshot.Runs.Add(
                new AutoRunInfo
                {
                    Name = string.IsNullOrEmpty(run.Source) ? "(unnamed)" : run.Source,
                    Step = run.StepIndex,
                    StepCount = run.StepCount,
                    Waiting = run.Waiting,
                    LastStepUtc = run.LastStepUtc,
                }
            );
        }

        return snapshot;
    }

    /// <summary>Human-readable listing of configured and running auto commands.</summary>
    public IEnumerable<string> Describe()
    {
        SchedulerSnapshot snapshot = Snapshot();
        List<string> lines = new List<string>
        {
            $"Auto commands: {snapshot.Commands.Count} configured, {snapshot.Runs.Count} running",
        };

        foreach (AutoCommandInfo command in snapshot.Commands)
        {
            string details = $"- {command.Name} [{command.Trigger}] {command.StepCount} step(s)";
            if (command.RunningCount > 0)
                details += $", running {command.RunningCount}";
            if (command.NextRunUtc is { } next)
                details += $", next {next.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            if (command.LastRunUtc is { } last)
                details += $", last {last.ToLocalTime():HH:mm:ss}";
            if (!string.IsNullOrWhiteSpace(command.Problem))
                details += $", blocked: {command.Problem}";
            lines.Add(details);
        }

        if (snapshot.Runs.Count > 0)
        {
            lines.Add("Running auto commands:");
            for (int i = 0; i < snapshot.Runs.Count; i++)
            {
                AutoRunInfo run = snapshot.Runs[i];
                string state = run.Waiting ? ", waiting for shell" : "";
                lines.Add(
                    $"{i + 1}. {run.Name} (step {run.Step + 1}/{run.StepCount}{state})"
                );
            }
        }

        return lines;
    }

    // ----- Votes ----------------------------------------------------------

    public string StartVote(long voterIdentityId, string name)
    {
        string result = votes.Start(voterIdentityId, name);
        if (
            votes.CurrentName != null
            && result == $"Vote '{votes.CurrentName}' started."
        )
        {
            Announce(
                $"Vote started: {votes.CurrentName}. Type !ess vote yes or !ess vote no "
                    + $"({Math.Max(5, config.VoteDurationSeconds)}s).",
                null
            );
        }

        return result;
    }

    public string CastVote(long voterIdentityId, bool yes) =>
        votes.Cast(voterIdentityId, yes);

    public IEnumerable<string> DescribeVotes()
    {
        EnsureRuntimes();
        List<string> names = runtimes
            .Values.Where(runtime => runtime.Config.Trigger == AutoTrigger.Vote)
            .Select(runtime => $"- {runtime.Name}")
            .Where(line => line.Length > 2)
            .ToList();

        if (names.Count == 0)
            return new[] { "No vote commands are configured." };

        names.Insert(0, "Vote commands (start with !ess vote <name>):");
        return names;
    }

    public string CancelVote()
    {
        string result = votes.Cancel();
        if (result.StartsWith("Vote '", StringComparison.Ordinal))
            Announce(result, null);
        return result;
    }

    public IEnumerable<string> DescribeVoteDebug() => votes.Debug(DateTime.UtcNow);

    public string ResetVoteState() => votes.Reset();

    private VoteTarget? ResolveVoteTarget(string name)
    {
        AutoCommandRuntime runtime = FindRuntime(name);
        if (runtime == null || runtime.Config.Trigger != AutoTrigger.Vote)
            return null;

        return new VoteTarget(
            runtime.Name,
            runtime.Config.TriggerRatio,
            () => runtime.Start("vote")
        );
    }

    // ----- Step actions ---------------------------------------------------

    private void ExecuteStep(AutoStep step)
    {
        if (step.Tag is CommandStep configured)
        {
            RunStepAction(configured);
            return;
        }

        Dispatch(step.Command);
    }

    /// <summary>Runs a single step's action on the game thread.</summary>
    internal void RunStepAction(in CommandStep step)
    {
        switch (step.Action)
        {
            case StepAction.None:
                return;

            case StepAction.Command:
                Dispatch(step.Command);
                return;

            case StepAction.Announce:
                Announce(step.Command, step.Color);
                return;

            case StepAction.Notify:
                Notify(step.Command, step.NotifyDurationMs, step.NotifyFont, step.Color);
                return;

            case StepAction.Save:
                ServerControl.SaveWorld();
                return;

            case StepAction.ReloadConfig:
                ServerControl.ReloadConfig();
                return;

            case StepAction.Restart:
                ServerControl.SaveAndRestart();
                return;

            case StepAction.Stop:
                ServerControl.SaveAndQuit();
                return;

            case StepAction.RunAuto:
                if (!RunByName(step.Command))
                    log.Warning(
                        "Auto command step RunAuto: no auto command named '{0}'",
                        step.Command
                    );
                return;
        }
    }

    private void Dispatch(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;

        line = line.Trim();
        if (line[0] != '!')
            line = "!" + line;

        if (!dispatcher.Handle(line, serverCaller, responder))
            log.Warning("Auto command step: unrecognised command line '{0}'", line);
    }

    private void Announce(string text, string colorText)
    {
        if (string.IsNullOrEmpty(text))
            return;

        Color? color = ParseColor(colorText);
        if (color.HasValue)
            MyVisualScriptLogicProvider.SendChatMessageColored(
                text,
                color.Value,
                "Server",
                0L,
                MyFontEnum.White
            );
        else
            MyVisualScriptLogicProvider.SendChatMessage(text, "Server", 0L, MyFontEnum.White);
    }

    private static void Notify(
        string text,
        int durationMs,
        NotificationFont font,
        string legacyColorText
    )
    {
        if (string.IsNullOrEmpty(text))
            return;

        int duration = durationMs > 0 ? durationMs : 5000;
        MyVisualScriptLogicProvider.ShowNotificationToAll(
            text,
            duration,
            FontFor(font, legacyColorText)
        );
    }

    private static string FontFor(NotificationFont font, string legacyColorText)
    {
        switch (font)
        {
            case NotificationFont.White:
                return MyFontEnum.White;
            case NotificationFont.Red:
                return MyFontEnum.Red;
            case NotificationFont.Green:
                return MyFontEnum.Green;
            case NotificationFont.Blue:
                return MyFontEnum.Blue;
            case NotificationFont.DarkBlue:
                return MyFontEnum.DarkBlue;
            case NotificationFont.Monospace:
                return "Monospace";
        }

        if (string.IsNullOrWhiteSpace(legacyColorText))
            return MyFontEnum.White;

        switch (legacyColorText.Trim().ToLowerInvariant())
        {
            case "red":
                return MyFontEnum.Red;
            case "green":
                return MyFontEnum.Green;
            case "blue":
                return MyFontEnum.Blue;
            default:
                return MyFontEnum.White;
        }
    }

    private static Color? ParseColor(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        text = text.Trim();

        string[] parts = text.Split(
            new[] { ' ', ',', ';' },
            StringSplitOptions.RemoveEmptyEntries
        );
        if (
            parts.Length == 3
            && int.TryParse(parts[0], out int r)
            && int.TryParse(parts[1], out int g)
            && int.TryParse(parts[2], out int b)
        )
            return new Color(Clamp(r), Clamp(g), Clamp(b));

        switch (text.ToLowerInvariant())
        {
            case "white":
                return Color.White;
            case "black":
                return Color.Black;
            case "red":
                return Color.Red;
            case "green":
                return Color.Green;
            case "blue":
                return Color.Blue;
            case "yellow":
                return Color.Yellow;
            case "cyan":
                return Color.Cyan;
            case "magenta":
                return Color.Magenta;
            case "orange":
                return Color.Orange;
            case "purple":
                return Color.Purple;
            case "pink":
                return Color.Pink;
            case "gray":
            case "grey":
                return Color.Gray;
            default:
                return null;
        }
    }

    private static int Clamp(int value) => Math.Max(0, Math.Min(255, value));
}
