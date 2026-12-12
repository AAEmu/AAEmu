using AAEmu.Game.Core.Managers; // QuestManager for the hunt credit below
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Containers; // LootingContainer.MaxLootingRange
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Skills.Effects;

public class KillNpcWithoutCorpseEffect : EffectTemplate
{
    public uint NpcId { get; set; }
    public float Radius { get; set; }
    public bool GiveExp { get; set; }
    public bool Vanish { get; set; }

    public override bool OnActionTime => false;

    public override void Apply(BaseUnit caster, SkillCaster casterObj, BaseUnit target, SkillCastTarget targetObj,
        CastAction castObj, EffectSource source, SkillObject skillObject, DateTime time,
        CompressedGamePackets packetBuilder = null)
    {
        Logger.Info($"KillNpcWithoutCorpseEffect npc={NpcId}, Radius={Radius}, Vanish={Vanish}");

        if (caster is Character) { return; } // does not apply to the character
        if (Vanish)
        {
            // Fixed: "Trainer Daru" disappears after selling a bear
            // quest 3449, buff=4112
            RemoveEffectsAndDelete((Unit)caster);
        }
        else
        {
            var npcs = WorldManager.GetAround<Npc>(target, Radius);
            if (caster is Npc thisNpc)
                npcs.Add(thisNpc);
            if (npcs == null) { return; }
            // a kill without corpse (not a vanish) still counts as a kill for quest hunt objectives.
            // Nymph Queen Lympheroda (9385) leaves this way at 50% health (skill 16308, buff 2680) and quest 2008 needs her
            // hunted (QuestActObjMonsterHunt 535), so credit the players who damaged her (the Tag Share contributor list of Npc.DoDie).
            // Only the NPC really removed here gets credit: it must be the effect's target, have the effect's template and a
            // spawner (RemoveEffectsAndDelete does nothing without one). This keeps stand-in NPCs from GetNpcByTemplateId and
            // buffs with one trigger per template (2647) from giving false or double credit.
            if (caster is Npc killedNpc && !killedNpc.IsDead && killedNpc.TemplateId == NpcId && killedNpc.Spawner != null &&
                target?.ObjId == killedNpc.ObjId)
            {
                foreach (var contributor in killedNpc.CharacterTagging.GetAllContributors(LootingContainer.MaxLootingRange))
                    QuestManager.Instance.DoOnMonsterHuntEvents(contributor, killedNpc);
            }
            foreach (var npc in npcs.Where(npc => npc.TemplateId == NpcId))
            {
                RemoveEffectsAndDelete((Unit)caster);
            }
        }
    }

    private static void RemoveEffectsAndDelete(Unit unit)
    {
        unit.Buffs.RemoveAllEffects();
        if (unit is Npc npc && npc.Spawner != null)
        {
            npc.DoDespawn(npc);
            npc.Spawner.DespawnWithRespawn(npc);
        }
    }
}
