using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.World.Interactions;

public class Cutdown : IWorldInteraction
{
    // "Thinning" (skill 15874) uses this same interaction (interaction_effects 1764, wi_id 1), but in
    // compact.sqlite3 every doodad func with that skill leads back to a standing phase (old pine 398: 2816 -> 4994 loot -> 2815).
    private const uint ThinningSkillId = 15874;

    public void Execute(BaseUnit caster, SkillCaster casterType, BaseUnit target, SkillCastTarget targetType,
        uint skillId, uint doodadId, DoodadFuncTemplate objectFunc = null)
    {
        if (target is Doodad doodad)
        {
            doodad.Use(caster, skillId);
            // the falling-tree packet made thinned trees/bamboo look chopped down; only send it when felling.
            if (skillId != ThinningSkillId)
                caster.BroadcastPacket(new SCVegetationCutdowningPacket(caster.ObjId, doodad.ObjId), true);
        }
    }
}
