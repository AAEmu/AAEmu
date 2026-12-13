using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Items.Procs;

/// <summary>
/// Instance of ItemProcTemplate. Keeps track of cooldown, "owner" item
/// </summary>
public class ItemProc(uint templateId, ItemProcTemplate template)
{
    public ItemProc(uint templateId) : this(templateId, ItemManager.Instance.GetItemProcTemplate(templateId))
    {
    }

    public uint TemplateId { get; set; } = templateId;
    public ItemProcTemplate Template { get; set; } = template;
    public DateTime LastProc { get; set; } = DateTime.MinValue;
    public DateTime LastFail { get; set; } = DateTime.MinValue;   // skill failed: retry after 1 s

    private int _rollInProgress;   // 1 while one hit is rolling/casting this proc

    /// <summary>
    /// Claims this proc for one roll. Damage runs on several threads (plots, scheduler), so two hits could both
    /// pass the cooldown check before either sets LastProc; the second hit now skips the proc instead.
    /// Never blocks. Call EndRoll when done.
    /// </summary>
    public bool TryBeginRoll()
    {
        return Interlocked.CompareExchange(ref _rollInProgress, 1, 0) == 0;
    }

    public void EndRoll()
    {
        Volatile.Write(ref _rollInProgress, 0);
    }

    /// <summary>Off cooldown, and no failed cast in the last second.</summary>
    public bool IsReady(DateTime now)
    {
        return now >= LastProc.AddSeconds(Template.CooldownSec) && now >= LastFail.AddSeconds(1);
    }

    /// <summary>roll is 0..99; chance_rate is in percent ("roll > rate" used to give rate+1 %).</summary>
    public static bool PassesChance(int roll, uint chanceRate)
    {
        return roll < chanceRate;
    }

    public bool Apply(Unit owner, Unit target = null, bool ignoreRoll = false)   // target added
    {
        if (!IsReady(DateTime.UtcNow))
            return false;

        // ignoreRoll used to block the proc
        if (!ignoreRoll && !PassesChance(Random.Shared.Next(0, 100), Template.ChanceRate))
            return false;
        if (Template.SkillTemplate == null)
            return false;
        var unit = Template.SkillTemplate.TargetType == SkillTargetType.Hostile ? target : owner;
        if (unit == null)
            return false;

        var caster = SkillCaster.GetByType(SkillCasterType.Unit);
        caster.ObjId = owner.ObjId;

        var castTarget = SkillCastTarget.GetByType(SkillCastTargetType.Unit);   // was a Doodad target on the owner
        castTarget.ObjId = unit.ObjId;

        // a proc is not a cast: no GCD, no cast bar, keep the player's own cast task (Cast() clears SkillTask).
        var skill = new Skill(Template.SkillTemplate) { CastTimeMultiplier = 0f, IsProc = true };
        var ownTask = owner.SkillTask;
        var result = skill.Use(owner, caster, castTarget, null, true, out _);
        if (ownTask != null && owner.SkillTask == null)
            owner.SkillTask = ownTask;
        if (result != SkillResult.Success)
            LastFail = DateTime.UtcNow;
        return result == SkillResult.Success;   // cooldown is only spent when the proc really went off
    }
}
