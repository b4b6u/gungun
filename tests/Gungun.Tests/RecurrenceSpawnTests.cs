using System;
using System.Collections.Generic;
using Gungun.Services.Tasks;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// One pending future instance per rule. These walk the cycle that used to duplicate: complete,
/// untick, complete again.
/// </summary>
public sealed class RecurrenceSpawnTests
{
    [Fact]
    public void TheFirstCompletionSpawns()
    {
        Assert.True(RecurrenceSpawn.ShouldSpawn("FREQ=DAILY", spawnedStillPending: false));
    }

    [Fact]
    public void CompletingAgainWithTheNextInstanceStillOpenDoesNotSpawn()
    {
        Assert.False(RecurrenceSpawn.ShouldSpawn("FREQ=DAILY", spawnedStillPending: true));
    }

    [Fact]
    public void UntickingThenCompletingAgainStillDoesNotSpawn()
    {
        // The whole failing cycle: complete (spawn), untick (spawned instance stays open),
        // complete again (must reuse, not duplicate).
        string? rule = "FREQ=DAILY";
        Guid? spawnedId = null;
        var pending = new List<Guid>();

        for (var pass = 0; pass < 3; pass++)
        {
            var stillPending = spawnedId is { } id && pending.Contains(id);

            if (RecurrenceSpawn.ShouldSpawn(rule, stillPending))
            {
                spawnedId = Guid.NewGuid();
                pending.Add(spawnedId.Value);
            }
        }

        Assert.Single(pending);
    }

    [Fact]
    public void AFinishedOrDeletedInstanceIsReplaced()
    {
        // If the spawned copy was completed or deleted, completing the parent may spawn again.
        Assert.True(RecurrenceSpawn.ShouldSpawn("FREQ=DAILY", spawnedStillPending: false));
    }

    [Fact]
    public void AChainThatLostItsCopyRegeneratesOnceAndThenSettles()
    {
        // Deleting tomorrow's copy leaves the parent pointing at nothing. Re-completing it must
        // write one replacement, not one per completion.
        Guid? spawnedId = Guid.NewGuid();
        var open = new HashSet<Guid>();
        var written = new List<Guid>();

        for (var pass = 0; pass < 3; pass++)
        {
            var stillPending = spawnedId is { } id && open.Contains(id);

            if (RecurrenceSpawn.ShouldSpawn("FREQ=DAILY", stillPending))
            {
                spawnedId = Guid.NewGuid();
                open.Add(spawnedId.Value);
                written.Add(spawnedId.Value);
            }
        }

        Assert.Single(written);
    }

    [Fact]
    public void AOneOffTaskNeverSpawns()
    {
        Assert.False(RecurrenceSpawn.ShouldSpawn(null, spawnedStillPending: false));
        Assert.False(RecurrenceSpawn.ShouldSpawn(string.Empty, spawnedStillPending: false));
        Assert.False(RecurrenceSpawn.ShouldSpawn("   ", spawnedStillPending: false));
    }
}
