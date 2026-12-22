using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.DoodadObj.Funcs;

public class DoodadFuncConsumeChanger : DoodadFuncTemplate
{
    // doodad_funcs
    public uint SlotId { get; set; }
    public int Count { get; set; }

    public override void Use(BaseUnit caster, Doodad owner, uint skillId, int nextPhase = 0)
    {
        Logger.Trace("DoodadFuncConsumeChanger");
        // Store trade-pack into a trade-pack storage
        if (caster is not Character player)
            return;
        var sourceItem = player.Equipment.GetItemBySlot((int)SlotId);
        if (sourceItem == null)
        {
            player.SendErrorMessage(ErrorMessageType.UnknownItem);
            return;
        }

        // doodad_func_consume_changer_items
        var itemCheck = DoodadManager.Instance.GetDoodadFuncConsumeChangerItemList(Id);
        if (!itemCheck.Contains(sourceItem.TemplateId))
        {
            player.SendErrorMessage(ErrorMessageType.StoreInvalidItem);
            return;
        }

        // Skill tasks run on the thread pool, so two players can store into the same slot at once. Hold the slot doodad
        // from the empty check until the link is written, so only one of them gets the slot
        lock (owner)
        {
            // Don't overwrite a slot that still holds a pack, that would lose the only link to it
            if (owner.ItemId != 0 || owner.ItemTemplateId != 0)
            {
                Logger.Warn($"DoodadFuncConsumeChanger, doodad {owner.ObjId} (DbId {owner.DbId}) already holds item {owner.ItemId} (template {owner.ItemTemplateId}), not storing item {sourceItem.Id} from player {player.Name}");
                player.SendErrorMessage(ErrorMessageType.FailedToUseItem);
                return;
            }

            // TODO: If this item count would be different from 1, this would cause issues
            // Just toss a warning in the logs for now, all entries should be 1 anyway
            if (Count > 1)
                Logger.Warn($"DoodadFuncConsumeChanger, expected source count is higher than one ({Count}) for slot {SlotId} on doodad type {owner.TemplateId} ({owner.OwnerId}) from player {player.Name}");

            // Move the actual item to the owner's SystemContainer
            // Only link the item to the slot once it has really been moved
            if (!player.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.DoodadItemChanger, sourceItem))
            {
                Logger.Warn($"DoodadFuncConsumeChanger, failed to move item {sourceItem.Id} from player {player.Name} into the system container, slot on doodad {owner.ObjId} stays empty");
                player.SendErrorMessage(ErrorMessageType.FailedToUseItem);
                return;
            }

            owner.ItemId = sourceItem.Id;
            owner.ItemTemplateId = sourceItem.TemplateId;
            owner.ToNextPhase = true;
        }
    }
}
