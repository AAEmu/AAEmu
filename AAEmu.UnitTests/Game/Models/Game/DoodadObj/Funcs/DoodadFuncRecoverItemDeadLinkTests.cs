using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Funcs;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Models.Game.DoodadObj.Funcs;

[NotInParallel]
public sealed class DoodadFuncRecoverItemDeadLinkTests
{
    private ItemTestScope _scope;

    [Before(Test)]
    public void Setup()
    {
        _scope = new ItemTestScope();
    }

    [After(Test)]
    public void Teardown()
    {
        _scope.Dispose();
    }

    [Test]
    public async Task Use_LinkedItemNoLongerExists_ClearsSlot()
    {
        var player = _scope.CreateCharacter(1, 100);
        var slot = new Doodad { ItemId = 5000, ItemTemplateId = 31000 };

        new DoodadFuncRecoverItem().Use(player, slot, 0);

        await Assert.That(slot.ItemId).IsEqualTo(0ul);
        await Assert.That(slot.ItemTemplateId).IsEqualTo(0u);
        await Assert.That(slot.ToNextPhase).IsTrue();
        await Assert.That(player.Inventory.Bag.Items).IsEmpty();
    }

    [Test]
    public async Task Use_ItemIdReusedByOtherTemplate_LeavesThatItemAlone()
    {
        var player = _scope.CreateCharacter(1, 100);
        var otherPlayer = _scope.CreateCharacter(2, 200);
        // The id the slot points at now belongs to a different item, placed by somebody else
        var otherItem = _scope.CreateItem(5000, new ItemTemplate { Id = 42, Name = "Other", BindType = ItemBindType.Normal, MaxCount = 1 });
        otherPlayer.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.Invalid, otherItem);
        var slot = new Doodad { ItemId = 5000, ItemTemplateId = 31000 };

        new DoodadFuncRecoverItem().Use(player, slot, 0);

        await Assert.That(otherItem.SlotType).IsEqualTo(SlotType.System);
        await Assert.That(otherItem.OwnerId).IsEqualTo(2ul);
        await Assert.That(player.Inventory.Bag.Items).IsEmpty();
        await Assert.That(slot.ItemId).IsEqualTo(0ul);
        await Assert.That(slot.ToNextPhase).IsTrue();
    }

    [Test]
    public async Task Use_LinkedItemInSystemContainer_GivesItBack()
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = _scope.CreateItem(5000, new ItemTemplate { Id = 31000, Name = "Material", BindType = ItemBindType.Normal, MaxCount = 1 });
        player.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.Invalid, item);
        var slot = new Doodad { ItemId = 5000, ItemTemplateId = 31000 };

        new DoodadFuncRecoverItem().Use(player, slot, 0);

        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
        await Assert.That(slot.ItemId).IsEqualTo(0ul);
        await Assert.That(slot.ToNextPhase).IsTrue();
    }
}
