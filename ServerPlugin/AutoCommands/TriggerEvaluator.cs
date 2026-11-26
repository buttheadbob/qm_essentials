using System;
using System.Globalization;
using Shared.Config;

namespace ServerPlugin.AutoCommands;

/// <summary>
/// A once-a-second sample of the game facts triggers need. Sampling happens on the
/// game thread; the decision logic that reads it is pure and unit-testable.
/// </summary>
public readonly struct TriggerFacts
{
    public TriggerFacts(int onlinePlayers, int grids, double simSpeed)
    {
        OnlinePlayers = onlinePlayers;
        Grids = grids;
        SimSpeed = simSpeed;
    }

    public int OnlinePlayers { get; }
    public int Grids { get; }
    public double SimSpeed { get; }
}

/// <summary>Pure comparison and time helpers shared by the trigger runtime and its tests.</summary>
public static class TriggerMath
{
    public static bool Compare(double value, double target, TriggerCompare compare) =>
        compare switch
        {
            TriggerCompare.LessThan => value < target,
            TriggerCompare.GreaterThan => value > target,
            TriggerCompare.Equal => Math.Abs(value - target) < 0.0001,
            _ => false,
        };

    public static bool TryParseSpan(string text, out TimeSpan span) =>
        TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out span);

    /// <summary>The re-check delay for a count or sim-speed trigger; 60 s when unset.</summary>
    public static TimeSpan Cooldown(string interval) =>
        TryParseSpan(interval, out TimeSpan span) && span > TimeSpan.Zero
            ? span
            : TimeSpan.FromSeconds(60);

    /// <summary>Now plus the span, saturating instead of overflowing.</summary>
    public static DateTime SafeAdd(DateTime now, TimeSpan span) =>
        span >= DateTime.MaxValue - now ? DateTime.MaxValue : now + span;

    public static bool DayMatches(AutoDayOfWeek days, DayOfWeek date) =>
        (days & (AutoDayOfWeek)(1 << (int)date)) != 0;
}
