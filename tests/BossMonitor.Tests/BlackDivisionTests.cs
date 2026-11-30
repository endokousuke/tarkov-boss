using BossMonitor.Core;
using Xunit;

namespace BossMonitor.Tests;

public class BlackDivisionTests
{
    [Fact]
    public void AnyPositiveWaveDecisionRemainsPlannedUntilActivation()
    {
        using var f = new LogFixture();
        f.Start("bigmap");
        f.Append("09:00:01.000", "Init Boss wave:blackDivision ShallSpawn:False BossChance:100");
        f.Poll();
        Assert.Equal("NotPlanned", f.Reader.Current.BlackDivision.Status);
        f.Append("09:00:02.000", "Init Boss wave:BLACKDIVISION ShallSpawn:True BossChance:100");
        f.Append("09:00:03.000", "Init Boss wave:blackDivision ShallSpawn:False BossChance:100");
        f.Poll();
        Assert.Equal("Planned", f.Reader.Current.BlackDivision.Status);
        Assert.Equal(0, f.Reader.Current.BlackDivision.Count);
        Assert.Null(f.Reader.Current.BlackDivision.At);
        f.Append("09:00:04.000", "Bot activate id:65 role:blackDivision profileId:memberA pos:(1, 2, 3)");
        f.Append("09:00:05.000", "Init Boss wave:blackDivision ShallSpawn:False BossChance:100");
        f.Poll();
        Assert.Equal("Confirmed", f.Reader.Current.BlackDivision.Status);
        Assert.Equal(1, f.Reader.Current.BlackDivision.Count);
        Assert.Equal(new DateTime(2000, 1, 1, 9, 0, 4), f.Reader.Current.BlackDivision.At);
    }

    [Fact]
    public void TracksOnlyActivationsAndConfirmedDeathsAcrossWavesAndRaidEnd()
    {
        using var f = new LogFixture();
        f.Start("bigmap");
        f.Append("09:00:01.000", "Init Boss wave:blackDivision ShallSpawn:True BossChance:100");
        f.Poll();
        Assert.Equal(0, f.Reader.Current.BlackDivision.Count);
        f.Append("09:00:02.000", "Bot activate id:65 role:blackDivision profileId:memberA pos:(1, 2, 3)");
        f.Append("09:00:03.000", "Bot activate id:66 role:BLACKDIVISION profileId:memberB pos:(4, 5, 6)");
        f.Append("09:00:04.000", "bot dispose:65");
        f.Append("09:00:04.001", "BotDied pos:(7, 8, 9)");
        f.Append("09:00:05.000", "bot dispose:66");
        f.Poll();
        var state = f.Reader.Current.BlackDivision;
        Assert.Equal(2, state.Count);
        Assert.Equal("Confirmed", state.Status);
        Assert.Equal(new DateTime(2000, 1, 1, 9, 0, 2), state.At);
        Assert.Equal("DeadConfirmed", state.LifeInstances[0].LifeStatus);
        Assert.Equal("7, 8, 9", state.LifeInstances[0].DeathPosition);
        Assert.Null(state.LifeInstances[1].DiedAt);
        f.Append("09:00:06.000", "Bot activate id:67 role:blackDivision profileId:memberC pos:(1, 1, 1)");
        File.WriteAllText(Path.Combine(f.Session, "fixture backend_000.log"),
            LogFixture.Line("09:00:07.000", "backend|---> Request /client/match/local/end"));
        f.Append("09:00:08.000", "Bot activate id:68 role:blackDivision profileId:late pos:(1, 1, 1)");
        f.Poll();
        state = f.Reader.Current.BlackDivision;
        Assert.Equal(3, state.Count);
        Assert.Equal("DeadConfirmed", state.LifeInstances[0].LifeStatus);
        Assert.All(state.LifeInstances.Skip(1), i => Assert.Equal("DeathUnconfirmedAtEnd", i.LifeStatus));
        File.AppendAllText(f.Application, LogFixture.Line("09:00:09.000", "application|MatchingCompleted:0") +
            LogFixture.Line("09:00:09.001", "application|RaidId:next, Count:0, Locations:Woods -> "));
        f.Poll();
        Assert.Empty(f.Reader.Current.BlackDivision.LifeInstances);
        Assert.Equal(3, f.Reader.Raids[0].BlackDivision.Count);
    }

    [BlackDivisionPrivateLogFact]
    public void OptionalPrivateLogMatchesReviewedActivationsAndDeaths()
    {
        string? path = Environment.GetEnvironmentVariable("TARKOV_BLACK_DIVISION_TEST_LOG");
        if (string.IsNullOrEmpty(path)) return;
        using var f = new LogFixture();
        f.Start("bigmap");
        File.Copy(path, f.Ai);
        f.Poll();
        var division = f.Reader.Current.BlackDivision;
        Assert.Equal(10, division.Count);
        Assert.Equal(10, division.LifeInstances.Count(i => i.LifeStatus == "DeadConfirmed" && i.DiedAt != null));
        Assert.Equal(division.LifeInstances.Min(instance => instance.SpawnedAt), division.At);
    }
}

public sealed class BlackDivisionPrivateLogFactAttribute : FactAttribute
{
    public BlackDivisionPrivateLogFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TARKOV_BLACK_DIVISION_TEST_LOG")))
            Skip = "Optional reviewed Black Division log: set TARKOV_BLACK_DIVISION_TEST_LOG.";
    }
}