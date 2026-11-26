using System;
using System.Collections.Generic;
using System.Threading;
using Shared.Config;
using Shared.Core;

namespace ServerPlugin.AutoCommands;

/// <summary>
/// One configured auto command at runtime. It owns the trigger schedule and the
/// stable run generation; <see cref="StepDirector"/> owns the runs themselves.
/// The trigger decision logic is deliberately kept here, with the game facts
/// passed in, so it can be driven by a fake clock and fake facts in tests.
/// </summary>
internal sealed class AutoCommandRuntime : IStepOwner
{
    private const int MaxRuns = 8;

    private readonly object sync = new object();
    private readonly Func<DateTime> clock;
    private readonly Action<string> log;

    private AutoCommand config;
    private int generation;
    private StepDirector.RunHandle? timedRun;
    private StepDirector.RunHandle? scheduledRun;
    private DateTime nextRun = DateTime.MinValue;
    private bool onStartFired;
    private DateTime retryFor = DateTime.MaxValue;
    private DateTime retryDay;
    private DateTime simDwellSince = DateTime.MinValue;
    private DateTime lastRunUtc = DateTime.MinValue;
    private bool warnedFull;

    public AutoCommandRuntime(
        string id,
        AutoCommand config,
        Func<DateTime> clock,
        Action<string> log
    )
    {
        Id = id;
        this.config = config;
        this.clock = clock;
        this.log = log;
    }

    public string Id { get; }

    public string Name => config.Name ?? "";

    public AutoCommand Config => config;

    public int RunGeneration => Volatile.Read(ref generation);

    public int RunningCount => StepDirector.HasRuns(this) ? CountRuns() : 0;

    public DateTime? LastRunUtc =>
        lastRunUtc == DateTime.MinValue ? null : lastRunUtc;

    public DateTime? NextRunUtc =>
        nextRun == DateTime.MinValue || nextRun == DateTime.MaxValue ? null : nextRun;

    /// <summary>Why this command cannot run on its own, or null when it can.</summary>
    public string Problem
    {
        get
        {
            if (config.Steps == null || config.Steps.Count == 0)
                return "it has no steps";

            if (config.Trigger is AutoTrigger.Timed or AutoTrigger.Scheduled)
            {
                if (!TriggerMath.TryParseSpan(config.Interval, out TimeSpan interval))
                    return "interval is not a time";
                if (config.Trigger == AutoTrigger.Timed && interval < TimeSpan.FromSeconds(1))
                    return "interval must be at least 1 second";
                if (config.Trigger == AutoTrigger.Scheduled && interval >= TimeSpan.FromDays(1))
                    return "time of day must be below 24:00:00";
            }

            if (
                config.Trigger is AutoTrigger.PlayerCount or AutoTrigger.GridCount
                && !string.IsNullOrWhiteSpace(config.Interval)
                && TriggerMath.TryParseSpan(config.Interval, out TimeSpan cooldown)
                && cooldown < TimeSpan.FromSeconds(1)
            )
                return "interval must be at least 1 second";

            if (config.Trigger == AutoTrigger.SimSpeed && config.Compare == TriggerCompare.Equal)
                return "Sim speed needs LessThan or GreaterThan";

            return null;
        }
    }

    /// <summary>Called once per second while a world is loaded.</summary>
    public void Update(TriggerFacts facts)
    {
        lock (sync)
        {
            if (config.Trigger is AutoTrigger.Disabled or AutoTrigger.Vote)
                return;

            DateTime now = clock();
            if (config.Trigger != AutoTrigger.OnStart && Problem != null)
                return;

            switch (config.Trigger)
            {
                case AutoTrigger.OnStart:
                    if (!onStartFired)
                    {
                        onStartFired = true;
                        StartRun("OnStart", onlyIfIdle: false, timed: false, out _);
                    }
                    return;

                case AutoTrigger.Timed:
                    UpdateTimed(now);
                    return;

                case AutoTrigger.Scheduled:
                    UpdateScheduled(now);
                    return;

                case AutoTrigger.PlayerCount:
                    UpdateCount(now, facts.OnlinePlayers, "PlayerCount");
                    return;

                case AutoTrigger.GridCount:
                    UpdateCount(now, facts.Grids, "GridCount");
                    return;

                case AutoTrigger.SimSpeed:
                    UpdateSimSpeed(now, facts.SimSpeed);
                    return;
            }
        }
    }

    /// <summary>Starts a manual run, or a run requested by another command or a vote.</summary>
    public bool Start(string reason, bool onlyIfIdle = false)
    {
        lock (sync)
        {
            // Manual runs are allowed even when the trigger's interval is not
            // usable automatically; only a command with no steps cannot run.
            if (config.Steps == null || config.Steps.Count == 0)
                return false;

            return StartRun(reason, onlyIfIdle, timed: false, out _)
                == StepDirector.StartResult.Started;
        }
    }

    /// <summary>Stops every run of this command, including one executing now.</summary>
    public void Cancel()
    {
        lock (sync)
        {
            Interlocked.Increment(ref generation);
            timedRun = null;
            scheduledRun = null;
            nextRun = ScheduleFromNow(clock());
        }

        StepDirector.Drop(this);
    }

    /// <summary>A new world: runs were dropped by <see cref="StepDirector.Clear"/>; reset the schedule.</summary>
    public void ResetWorld()
    {
        lock (sync)
        {
            onStartFired = false;
            timedRun = null;
            scheduledRun = null;
            retryFor = DateTime.MaxValue;
            simDwellSince = DateTime.MinValue;
            nextRun = DateTime.MinValue;
        }
    }

    /// <summary>Applies an edited config. Runs already going keep their step array.</summary>
    public void UpdateConfig(AutoCommand updated)
    {
        lock (sync)
        {
            bool scheduleChanged =
                config.Trigger != updated.Trigger
                || !string.Equals(config.Interval, updated.Interval, StringComparison.Ordinal)
                || config.DayOfWeek != updated.DayOfWeek;

            config = updated;
            if (!scheduleChanged)
                return;

            StopTriggerRun(timedRun);
            StopTriggerRun(scheduledRun);
            timedRun = null;
            scheduledRun = null;
            retryFor = DateTime.MaxValue;
            simDwellSince = DateTime.MinValue;
            onStartFired = false;
            nextRun = DateTime.MinValue;
        }
    }

    private void UpdateTimed(DateTime now)
    {
        if (!TriggerMath.TryParseSpan(config.Interval, out TimeSpan interval) || interval <= TimeSpan.Zero)
            return;

        if (timedRun is { } handle)
        {
            if (StepDirector.IsGoing(handle))
                return;

            timedRun = null;
            nextRun =
                StepDirector.LastStepOf(handle) is { } lastStep
                    ? TriggerMath.SafeAdd(lastStep, interval)
                    : TriggerMath.SafeAdd(now, interval);
        }

        if (nextRun == DateTime.MinValue)
            nextRun = TriggerMath.SafeAdd(now, interval);

        if (now < nextRun)
            return;

        StepDirector.StartResult result = StartRun("Timed", false, timed: true, out var started);
        if (result == StepDirector.StartResult.Started)
        {
            timedRun = started;
            nextRun = DateTime.MaxValue;
        }
        else
        {
            nextRun =
                result == StepDirector.StartResult.NoSteps
                    ? DateTime.MaxValue
                    : TriggerMath.SafeAdd(now, TimeSpan.FromSeconds(1));
        }
    }

    private void UpdateScheduled(DateTime now)
    {
        if (!TriggerMath.TryParseSpan(config.Interval, out TimeSpan timeOfDay) || timeOfDay >= TimeSpan.FromDays(1))
            return;

        if (nextRun == DateTime.MinValue)
            nextRun = NextScheduledRun(now);

        if (scheduledRun is { } previous && StepDirector.IsGoing(previous))
        {
            nextRun = NextScheduledRun(now);
            return;
        }

        if (retryFor == nextRun && retryDay != LocalClock.FromUtc(now).Date)
        {
            nextRun = NextScheduledRun(now);
            return;
        }

        if (now < nextRun)
            return;

        DateTime due = nextRun == DateTime.MinValue ? now : nextRun;
        DateTime dueLocal = LocalClock.FromUtc(due);
        if (!TriggerMath.DayMatches(config.DayOfWeek, dueLocal.DayOfWeek))
        {
            nextRun = NextScheduledRun(now);
            return;
        }

        StepDirector.StartResult result = StartRun("Scheduled", false, timed: false, out var started);
        if (result == StepDirector.StartResult.Started)
        {
            scheduledRun = started;
            nextRun = NextScheduledRun(now);
        }
        else if (result == StepDirector.StartResult.NoSteps)
        {
            nextRun = NextScheduledRun(now);
        }
        else
        {
            if (retryFor != nextRun)
            {
                retryFor = nextRun;
                retryDay = LocalClock.FromUtc(now).Date;
            }
        }
    }

    private void UpdateCount(DateTime now, double value, string reason)
    {
        if (!TriggerMath.Compare(value, config.TriggerCount, config.Compare))
            return;
        if (now < nextRun)
            return;

        StepDirector.StartResult result = StartRun(reason, onlyIfIdle: true, timed: false, out _);
        nextRun =
            result == StepDirector.StartResult.NoSteps
                ? DateTime.MaxValue
                : TriggerMath.SafeAdd(now, TriggerMath.Cooldown(config.Interval));
    }

    private void UpdateSimSpeed(DateTime now, double ratio)
    {
        if (!TriggerMath.Compare(ratio, config.TriggerRatio, config.Compare))
        {
            simDwellSince = DateTime.MinValue;
            return;
        }

        if (simDwellSince == DateTime.MinValue)
        {
            simDwellSince = now;
            return;
        }

        if ((now - simDwellSince).TotalSeconds < config.TriggerCount)
            return;
        if (now < nextRun)
            return;

        StepDirector.StartResult result = StartRun("SimSpeed", onlyIfIdle: true, timed: false, out _);
        if (result == StepDirector.StartResult.Started)
            simDwellSince = DateTime.MinValue;

        nextRun =
            result == StepDirector.StartResult.NoSteps
                ? DateTime.MaxValue
                : TriggerMath.SafeAdd(now, TriggerMath.Cooldown(config.Interval));
    }

    private StepDirector.StartResult StartRun(
        string reason,
        bool onlyIfIdle,
        bool timed,
        out StepDirector.RunHandle handle
    )
    {
        AutoStep[] steps = BuildSteps(timed);
        StepDirector.StartResult result = StepDirector.Start(
            this,
            RunGeneration,
            string.IsNullOrWhiteSpace(Name) ? "(unnamed)" : Name,
            steps,
            onlyIfIdle,
            MaxRuns,
            out handle
        );

        if (result == StepDirector.StartResult.Started)
        {
            lastRunUtc = clock();
            warnedFull = false;
            log?.Invoke($"Auto command '{Name}' started ({reason})");
        }
        else if (result == StepDirector.StartResult.TooManyRuns && !warnedFull)
        {
            warnedFull = true;
            log?.Invoke(
                $"Auto command '{Name}' already has {MaxRuns} runs going, so another was not started."
            );
        }

        return result;
    }

    private AutoStep[] BuildSteps(bool timed)
    {
        List<CommandStep> configured = config.Steps ?? new List<CommandStep>();
        AutoStep[] steps = new AutoStep[configured.Count];
        for (int i = 0; i < configured.Count; i++)
        {
            CommandStep step = configured[i];
            TriggerMath.TryParseSpan(step.Delay, out TimeSpan delay);
            if (delay < TimeSpan.Zero)
                delay = TimeSpan.Zero;

            steps[i] = new AutoStep(
                step.Command,
                delay,
                step.ShellScript,
                step.ShellTimeoutSeconds,
                step
            );
        }

        if (timed && steps.Length > 0)
        {
            AutoStep last = steps[steps.Length - 1];
            steps[steps.Length - 1] = new AutoStep(
                last.Command,
                TimeSpan.Zero,
                last.ShellScript,
                last.ShellTimeoutSeconds,
                last.Tag
            );
        }

        return steps;
    }

    private DateTime NextScheduledRun(DateTime now)
    {
        if (!TriggerMath.TryParseSpan(config.Interval, out TimeSpan timeOfDay))
            return DateTime.MaxValue;

        DateTime localNow = LocalClock.FromUtc(now);
        DateTime candidate = localNow.Date + timeOfDay;
        if (candidate <= localNow)
            candidate = candidate.AddDays(1);
        return LocalClock.ToUtc(candidate);
    }

    private DateTime ScheduleFromNow(DateTime now)
    {
        if (config.Trigger == AutoTrigger.Timed && TriggerMath.TryParseSpan(config.Interval, out TimeSpan interval))
            return TriggerMath.SafeAdd(now, interval);
        if (config.Trigger == AutoTrigger.Scheduled)
            return NextScheduledRun(now);
        return DateTime.MinValue;
    }

    private int CountRuns()
    {
        int count = 0;
        foreach (var run in StepDirector.SnapshotDetails())
        {
            if (ReferenceEquals(run.Owner, this))
                count++;
        }
        return count;
    }

    private static void StopTriggerRun(StepDirector.RunHandle? handle)
    {
        if (handle is { } value)
            StepDirector.Stop(value);
    }
}
