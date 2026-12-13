using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Models.Game.Skills.Effects;

public class InteractionEffect : EffectTemplate
{
    public WorldInteractionType WorldInteraction { get; set; }
    public uint DoodadId { get; set; }

    public override bool OnActionTime => false;

    public override void Apply(BaseUnit caster, SkillCaster casterObj, BaseUnit target, SkillCastTarget targetObj,
        CastAction castObj, EffectSource source, SkillObject skillObject, DateTime time,
        CompressedGamePackets packetBuilder = null)
    {
        Logger.Debug("InteractionEffect, {0}", WorldInteraction);

        var classType = Type.GetType("AAEmu.Game.Models.Game.World.Interactions." + WorldInteraction);
        if (classType == null)
        {
            Logger.Error("InteractionEffect, Unknown world interaction: {0}", WorldInteraction);
            return;
        }

        Logger.Debug("InteractionEffect, Action: {0}", classType); // TODO help to debug...

        caster.Buffs.TriggerRemoveOn(Buffs.BuffRemoveOn.Interaction);

        var action = (IWorldInteraction)Activator.CreateInstance(classType);
        if (source is { Skill: { } } && casterObj != null && target != null && targetObj != null && source.Skill.Template != null)
        {
            action?.Execute(caster, casterObj, target, targetObj, source.Skill.Template.Id, DoodadId);
        }
        else if (source is { Skill: null, Buff: not null } && WorldInteraction == WorldInteractionType.SummonDoodad && target != null)
        {
            // Buff tick effects have no Skill. SummonDoodad doesn't need a skill id, so run it for them too
            // (e.g. buff 3045 of Garbage Collector Teface (493) drops the Trash (1001) for quest 307)
            action?.Execute(caster, casterObj, target, targetObj, 0, DoodadId);
        }

        if (caster is not Character character) { return; }
        if (character.SkillCancelled) { return; }
        if (target is Doodad doodad)
        {
            //character.Quests.OnInteraction(WorldInteraction, target);
            // инициируем событие
            //Task.Run(() => QuestManager.Instance.DoInteractionEvents((Character)caster, target.TemplateId));
            QuestManager.Instance.DoDoodadInteractionEvents((Character)caster, (Character)caster, target.TemplateId);
        }
    }
}
