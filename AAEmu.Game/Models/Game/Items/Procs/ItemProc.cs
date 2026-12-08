using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Items.Procs;

/// <summary>
/// Instance of ItemProcTemplate. Keeps track of cooldown, "owner" item
/// </summary>
public class ItemProc(uint templateId)
{
    public uint TemplateId { get; set; } = templateId;
    public ItemProcTemplate Template { get; set; } = ItemManager.Instance.GetItemProcTemplate(templateId);
    public DateTime LastProc { get; set; } = DateTime.MinValue;
    public DateTime LastFail { get; set; } = DateTime.MinValue;   // skill failed: retry after 1 s

    public bool Apply(Unit owner, Unit target = null, bool ignoreRoll = false)   // target added
    {
        if (DateTime.UtcNow < LastProc.AddSeconds(Template.CooldownSec) || DateTime.UtcNow < LastFail.AddSeconds(1))
            return false;

        // ignoreRoll used to block the proc, and "> rate" gave rate+1 %
        if (!ignoreRoll && Random.Shared.Next(0, 100) >= Template.ChanceRate)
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
