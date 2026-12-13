using AAEmu.Game.Models.Game.Items.Procs;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models.Game.Units;

public class UnitProcsTests
{
    [Test]
    public async Task GetChanceKinds_DealingMeleeHit_ReturnsAnyAndMelee()
    {
        var kinds = UnitProcs.GetChanceKinds(true, SkillHitType.MeleeHit);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.HitAny, ProcChanceKind.HitMelee });
    }

    [Test]
    public async Task GetChanceKinds_DealingMeleeCritical_AddsMeleeCrit()
    {
        var kinds = UnitProcs.GetChanceKinds(true, SkillHitType.MeleeCritical);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.HitAny, ProcChanceKind.HitMelee, ProcChanceKind.HitMeleeCrit });
    }

    [Test]
    public async Task GetChanceKinds_DealingSpellCritical_ReturnsSpellKinds()
    {
        var kinds = UnitProcs.GetChanceKinds(true, SkillHitType.SpellCritical);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.HitAny, ProcChanceKind.HitSpell, ProcChanceKind.HitSpellCrit });
    }

    [Test]
    public async Task GetChanceKinds_DealingRangedHit_ReturnsAnyAndRanged()
    {
        var kinds = UnitProcs.GetChanceKinds(true, SkillHitType.RangedHit);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.HitAny, ProcChanceKind.HitRanged });
    }

    [Test]
    public async Task GetChanceKinds_TakingSpellHit_ReturnsTakeDamageKinds()
    {
        var kinds = UnitProcs.GetChanceKinds(false, SkillHitType.SpellHit);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.TakeDamageAny, ProcChanceKind.TakeDamageSpell });
    }

    [Test]
    public async Task GetChanceKinds_TakingRangedCritical_ReturnsTakeDamageRangedCrit()
    {
        var kinds = UnitProcs.GetChanceKinds(false, SkillHitType.RangedCritical);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.TakeDamageAny, ProcChanceKind.TakeDamageRanged, ProcChanceKind.TakeDamageRangedCrit });
    }

    [Test]
    public async Task GetChanceKinds_TakingMeleeCritical_ReturnsTakeDamageMeleeCrit()
    {
        var kinds = UnitProcs.GetChanceKinds(false, SkillHitType.MeleeCritical);

        await Assert.That(kinds).IsEquivalentTo(new[] { ProcChanceKind.TakeDamageAny, ProcChanceKind.TakeDamageMelee, ProcChanceKind.TakeDamageMeleeCrit });
    }

    [Test]
    public async Task GetChanceKinds_InvalidHitType_ReturnsOnlyAnyKind()
    {
        await Assert.That(UnitProcs.GetChanceKinds(true, SkillHitType.Invalid)).IsEquivalentTo(new[] { ProcChanceKind.HitAny });
        await Assert.That(UnitProcs.GetChanceKinds(false, SkillHitType.Invalid)).IsEquivalentTo(new[] { ProcChanceKind.TakeDamageAny });
    }

    [Test]
    public async Task RollProcsForKind_ProcClaimedByAnotherHit_SkipsIt()
    {
        // Probe: the proc is ready, always passes its chance roll and targets the hostile unit, and UnitProcs has
        // no owner, so ItemProc.Apply would throw on the null owner. A proc that another hit is rolling must be
        // skipped before its cooldown is checked or Apply runs.
        var procs = new UnitProcs(null);
        var proc = new ItemProc(10, new ItemProcTemplate
        {
            Id = 10,
            ChanceKind = ProcChanceKind.HitAny,
            ChanceRate = 100,
            SkillTemplate = new SkillTemplate { Id = 1, TargetType = SkillTargetType.Hostile }
        });
        procs.AddProc(proc);
        proc.TryBeginRoll();   // another hit (thread) is rolling this proc right now

        procs.RollProcsForKind(ProcChanceKind.HitAny, new Unit());

        await Assert.That(proc.LastProc).IsEqualTo(DateTime.MinValue);
        await Assert.That(proc.LastFail).IsEqualTo(DateTime.MinValue);
        await Assert.That(proc.TryBeginRoll()).IsFalse();   // the other hit's claim is untouched
    }
}
