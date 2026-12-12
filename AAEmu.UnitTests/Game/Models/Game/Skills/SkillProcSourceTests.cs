using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

public class SkillProcSourceTests
{
    private static CastBuff CreateCastBuff(Skill buffSkill)
    {
        var buff = new Buff(new BaseUnit(), new BaseUnit(), new SkillCasterUnit(1), new BuffTemplate(), buffSkill, DateTime.UtcNow);
        return new CastBuff(buff);
    }

    [Test]
    public async Task IsFromProc_ProcSkill_ReturnsTrue()
    {
        var skill = new Skill { IsProc = true };

        await Assert.That(Skill.IsFromProc(skill, new CastSkill(1, 0))).IsTrue();
    }

    [Test]
    public async Task IsFromProc_NormalSkill_ReturnsFalse()
    {
        await Assert.That(Skill.IsFromProc(new Skill(), new CastSkill(1, 0))).IsFalse();
    }

    [Test]
    public async Task IsFromProc_TickOfBuffAppliedByProc_ReturnsTrue()
    {
        // a buff tick passes no skill in its EffectSource, only the buff as CastBuff
        var castObj = CreateCastBuff(new Skill { IsProc = true });

        await Assert.That(Skill.IsFromProc(null, castObj)).IsTrue();
    }

    [Test]
    public async Task IsFromProc_TickOfNormalBuff_ReturnsFalse()
    {
        var castObj = CreateCastBuff(new Skill());

        await Assert.That(Skill.IsFromProc(null, castObj)).IsFalse();
    }

    [Test]
    public async Task IsFromProc_TickOfBuffWithoutSkill_ReturnsFalse()
    {
        var castObj = CreateCastBuff(null);

        await Assert.That(Skill.IsFromProc(null, castObj)).IsFalse();
    }

    [Test]
    public async Task IsFromProc_NoSkillNoCastAction_ReturnsFalse()
    {
        await Assert.That(Skill.IsFromProc(null, null)).IsFalse();
    }
}
