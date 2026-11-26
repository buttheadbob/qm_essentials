using System;
using Shared.Core;
using Xunit;

namespace Essentials.Tests;

public class WorldSessionTests
{
    [Fact]
    public void Begin_and_end_change_the_generation()
    {
        WorldSession.End();
        int before = WorldSession.Current;

        WorldSession.Begin();
        Assert.True(WorldSession.IsLoaded);
        Assert.NotEqual(before, WorldSession.Current);

        int loaded = WorldSession.Current;
        WorldSession.End();
        Assert.False(WorldSession.IsLoaded);
        Assert.NotEqual(loaded, WorldSession.Current);
    }
}

public class LocalClockTests
{
    [Fact]
    public void A_local_time_round_trips_through_utc()
    {
        DateTime local = new DateTime(2026, 6, 15, 12, 30, 0, DateTimeKind.Unspecified);
        DateTime utc = LocalClock.ToUtc(local);
        DateTime back = LocalClock.FromUtc(utc);

        Assert.Equal(local, DateTime.SpecifyKind(back, DateTimeKind.Unspecified));
    }

    [Fact]
    public void UtcAfter_saturates_instead_of_overflowing()
    {
        DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(DateTime.MaxValue, LocalClock.UtcAfter(TimeSpan.MaxValue, now));
        Assert.Equal(now.AddMinutes(5), LocalClock.UtcAfter(TimeSpan.FromMinutes(5), now));
    }
}
