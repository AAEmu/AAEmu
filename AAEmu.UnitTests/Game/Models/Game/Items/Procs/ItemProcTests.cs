using AAEmu.Game.Models.Game.Items.Procs;

namespace AAEmu.UnitTests.Game.Models.Game.Items.Procs;

public class ItemProcTests
{
    private static ItemProc CreateProc(uint cooldownSec = 10, uint chanceRate = 100)
    {
        return new ItemProc(1, new ItemProcTemplate { Id = 1, CooldownSec = cooldownSec, ChanceRate = chanceRate });
    }

    [Test]
    public async Task IsReady_NeverProcced_ReturnsTrue()
    {
        var proc = CreateProc();

        await Assert.That(proc.IsReady(DateTime.UtcNow)).IsTrue();
    }

    [Test]
    public async Task IsReady_InsideCooldown_ReturnsFalse()
    {
        var now = DateTime.UtcNow;
        var proc = CreateProc(cooldownSec: 10);
        proc.LastProc = now.AddSeconds(-9);

        await Assert.That(proc.IsReady(now)).IsFalse();
    }

    [Test]
    public async Task IsReady_CooldownOver_ReturnsTrue()
    {
        var now = DateTime.UtcNow;
        var proc = CreateProc(cooldownSec: 10);
        proc.LastProc = now.AddSeconds(-10);

        await Assert.That(proc.IsReady(now)).IsTrue();
    }

    [Test]
    public async Task IsReady_ZeroCooldown_ReturnsTrueRightAfterProc()
    {
        var now = DateTime.UtcNow;
        var proc = CreateProc(cooldownSec: 0);
        proc.LastProc = now;

        await Assert.That(proc.IsReady(now)).IsTrue();
    }

    [Test]
    public async Task IsReady_CastFailedLessThanOneSecondAgo_ReturnsFalse()
    {
        var now = DateTime.UtcNow;
        var proc = CreateProc(cooldownSec: 0);
        proc.LastFail = now.AddMilliseconds(-500);

        await Assert.That(proc.IsReady(now)).IsFalse();
    }

    [Test]
    public async Task IsReady_CastFailedOneSecondAgo_ReturnsTrue()
    {
        var now = DateTime.UtcNow;
        var proc = CreateProc(cooldownSec: 0);
        proc.LastFail = now.AddSeconds(-1);

        await Assert.That(proc.IsReady(now)).IsTrue();
    }

    [Test]
    [Arguments(0, 100u, true)]
    [Arguments(99, 100u, true)]
    [Arguments(9, 10u, true)]
    [Arguments(10, 10u, false)]
    [Arguments(0, 0u, false)]
    [Arguments(99, 99u, false)]
    public async Task PassesChance_RollAgainstRate_ReturnsExpected(int roll, uint chanceRate, bool expected)
    {
        await Assert.That(ItemProc.PassesChance(roll, chanceRate)).IsEqualTo(expected);
    }

    [Test]
    public async Task PassesChance_AllRolls_HitsExactlyRatePercent()
    {
        // rolls are 0..99, so a 10 % proc must pass on exactly 10 of the 100 possible rolls
        var passes = Enumerable.Range(0, 100).Count(roll => ItemProc.PassesChance(roll, 10));

        await Assert.That(passes).IsEqualTo(10);
    }

    [Test]
    public async Task TryBeginRoll_AlreadyClaimed_ReturnsFalse()
    {
        var proc = CreateProc();

        var first = proc.TryBeginRoll();
        var second = proc.TryBeginRoll();

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsFalse();
    }

    [Test]
    public async Task TryBeginRoll_AfterEndRoll_ReturnsTrue()
    {
        var proc = CreateProc();
        proc.TryBeginRoll();

        proc.EndRoll();

        await Assert.That(proc.TryBeginRoll()).IsTrue();
    }

    [Test]
    public async Task TryBeginRoll_ParallelHits_OnlyOneClaimsTheProc()
    {
        const int hits = 16;
        var proc = CreateProc();
        using var start = new Barrier(hits);
        var claimed = 0;

        var threads = Enumerable.Range(0, hits).Select(_ => new Thread(() =>
        {
            start.SignalAndWait();
            if (proc.TryBeginRoll())
                Interlocked.Increment(ref claimed);
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        await Assert.That(claimed).IsEqualTo(1);
    }
}
