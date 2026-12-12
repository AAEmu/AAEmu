using AAEmu.Game.Models.Game.Items.Procs;
using AAEmu.Game.Models.Game.Skills;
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
}
