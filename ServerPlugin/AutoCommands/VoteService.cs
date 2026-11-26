using System;
using System.Collections.Generic;
using System.Globalization;

namespace ServerPlugin.AutoCommands;

/// <summary>A command a vote can start, resolved by the executor.</summary>
internal readonly struct VoteTarget
{
    public VoteTarget(string name, float requiredRatio, Action start)
    {
        Name = name;
        RequiredRatio = requiredRatio;
        Start = start;
    }

    public string Name { get; }
    public float RequiredRatio { get; }
    public Action Start { get; }
}

/// <summary>What happened when a vote ended.</summary>
internal readonly struct VoteOutcome
{
    public VoteOutcome(string name, bool passed, int yes, int total, float ratio, VoteTarget target)
    {
        Name = name;
        Passed = passed;
        Yes = yes;
        Total = total;
        Ratio = ratio;
        Target = target;
    }

    public string Name { get; }
    public bool Passed { get; }
    public int Yes { get; }
    public int Total { get; }
    public float Ratio { get; }
    public VoteTarget Target { get; }
}

/// <summary>
/// The vote state machine. It only counts votes and decides the result; starting
/// the command is the executor's callback, and time is injected, so the whole
/// state machine is unit-testable without a game.
/// </summary>
internal sealed class VoteService
{
    private readonly Func<DateTime> clock;
    private readonly Func<int> durationSeconds;
    private readonly Func<string, VoteTarget?> resolve;

    private readonly HashSet<long> yes = new HashSet<long>();
    private readonly HashSet<long> no = new HashSet<long>();
    private string voteName;
    private VoteTarget activeTarget;
    private DateTime voteEndsAt;
    private string lastVoteName;
    private string lastVoteResult = "none";
    private float lastVotePercentage;

    public VoteService(
        Func<DateTime> clock,
        Func<int> durationSeconds,
        Func<string, VoteTarget?> resolve
    )
    {
        this.clock = clock;
        this.durationSeconds = durationSeconds;
        this.resolve = resolve;
    }

    public string Start(long voterIdentityId, string name)
    {
        if (voteName != null)
            return "A vote is already in progress.";

        VoteTarget? target = resolve(name);
        if (target == null)
            return $"No vote command named '{name}'.";

        activeTarget = target.Value;
        voteName = activeTarget.Name;
        yes.Clear();
        no.Clear();
        yes.Add(voterIdentityId);
        voteEndsAt = clock() + TimeSpan.FromSeconds(Math.Max(5, durationSeconds()));
        lastVoteName = voteName;
        lastVoteResult = "in progress";
        lastVotePercentage = 0f;

        return $"Vote '{voteName}' started.";
    }

    public string Cast(long voterIdentityId, bool inFavour)
    {
        if (voteName == null)
            return "No vote is in progress.";

        if (inFavour)
        {
            no.Remove(voterIdentityId);
            yes.Add(voterIdentityId);
            return "Vote registered: yes.";
        }

        yes.Remove(voterIdentityId);
        no.Add(voterIdentityId);
        return "Vote registered: no.";
    }

    /// <summary>Ends the vote when its time is up. Null while it is still running.</summary>
    public VoteOutcome? Tick(DateTime now)
    {
        if (voteName == null || now < voteEndsAt)
            return null;

        string finished = voteName;
        voteName = null;

        int yesCount = yes.Count;
        int total = yesCount + no.Count;
        float ratio = total > 0 ? (float)yesCount / total : 0f;
        bool passed = ratio >= activeTarget.RequiredRatio;

        lastVoteName = finished;
        lastVoteResult = passed ? "passed" : "failed";
        lastVotePercentage = ratio * 100f;

        yes.Clear();
        no.Clear();

        return new VoteOutcome(finished, passed, yesCount, total, ratio, activeTarget);
    }

    public string Cancel()
    {
        if (voteName == null)
            return "No vote is in progress.";

        string cancelled = voteName;
        End("cancelled", 0f);
        return $"Vote '{cancelled}' cancelled.";
    }

    public string Reset()
    {
        End("reset", 0f);
        lastVoteName = null;
        lastVoteResult = "none";
        lastVotePercentage = 0f;
        return "Vote state reset.";
    }

    public IEnumerable<string> Debug(DateTime now)
    {
        int yesCount = yes.Count;
        int noCount = no.Count;
        int total = yesCount + noCount;
        float percentage = total > 0 ? (float)yesCount / total * 100f : 0f;

        return new[]
        {
            "Voting state:",
            $"Current vote: {voteName ?? "(none)"}",
            $"Ends at: {(voteName == null ? "(none)" : voteEndsAt.ToString("O", CultureInfo.InvariantCulture))}",
            $"Votes: {yesCount} yes, {noCount} no ({percentage:0.##}% yes)",
            $"Last vote: {lastVoteName ?? "(none)"}",
            $"Last result: {lastVoteResult}",
            $"Last yes percent: {lastVotePercentage:0.##}%",
        };
    }

    public string CurrentName => voteName;

    private void End(string result, float percentage)
    {
        if (voteName != null)
            lastVoteName = voteName;

        voteName = null;
        voteEndsAt = default;
        yes.Clear();
        no.Clear();
        lastVoteResult = result;
        lastVotePercentage = percentage;
    }
}
