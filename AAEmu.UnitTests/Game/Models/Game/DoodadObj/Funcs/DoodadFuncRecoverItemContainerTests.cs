using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Funcs;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Models.Game.DoodadObj.Funcs;

[NotInParallel]
public sealed class DoodadFuncRecoverItemContainerTests
{
    private const uint ItemTemplateId = 31000;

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
    public async Task Use_LinkedItemInSystemContainer_GivesItBack()
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = CreateItem(5000);
        player.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.Invalid, item);
        var doodad = new Doodad { ItemId = item.Id, ItemTemplateId = ItemTemplateId };

        new DoodadFuncRecoverItem().Use(player, doodad, 0);

        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
        await Assert.That(doodad.ItemId).IsEqualTo(0ul);
        await Assert.That(doodad.ToNextPhase).IsTrue();
    }

    [Test]
    public async Task Use_LinkedItemAlreadyInSomebodysBag_ClearsLinkAndLeavesItem()
    {
        var player = _scope.CreateCharacter(1, 100);
        var otherPlayer = _scope.CreateCharacter(2, 200);
        var item = CreateItem(5000);
        otherPlayer.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Invalid, item);
        var doodad = new Doodad { ItemId = item.Id, ItemTemplateId = ItemTemplateId };

        new DoodadFuncRecoverItem().Use(player, doodad, 0);

        // The doodad was only a second link to an item that is already somewhere else
        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
        await Assert.That(item.OwnerId).IsEqualTo(2ul);
        await Assert.That(player.Inventory.Bag.Items).IsEmpty();
        await Assert.That(doodad.ItemId).IsEqualTo(0ul);
        await Assert.That(doodad.ItemTemplateId).IsEqualTo(0u);
        await Assert.That(doodad.ToNextPhase).IsTrue();
    }

    [Test]
    public async Task Use_LinkedItemInMail_ClearsLinkAndLeavesItem()
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = CreateItem(5000);
        player.Inventory.MailAttachments.AddOrMoveExistingItem(ItemTaskType.Invalid, item);
        var doodad = new Doodad { ItemId = item.Id, ItemTemplateId = ItemTemplateId };

        new DoodadFuncRecoverItem().Use(player, doodad, 0);

        await Assert.That(item.SlotType).IsEqualTo(SlotType.Mail);
        await Assert.That(doodad.ItemId).IsEqualTo(0ul);
        await Assert.That(doodad.ToNextPhase).IsTrue();
    }

    [Test]
    public async Task Use_LinkedItemInNoContainer_GivesItBack()
    {
        var player = _scope.CreateCharacter(1, 100);
        // Registered, but not held by any container (e.g. its container wasn't found when loading)
        var item = CreateItem(5000);
        var doodad = new Doodad { ItemId = item.Id, ItemTemplateId = ItemTemplateId };

        new DoodadFuncRecoverItem().Use(player, doodad, 0);

        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
        await Assert.That(item.OwnerId).IsEqualTo(1ul);
        await Assert.That(doodad.ItemId).IsEqualTo(0ul);
        await Assert.That(doodad.ToNextPhase).IsTrue();
    }

    private Item CreateItem(ulong id) =>
        _scope.CreateItem(id, new ItemTemplate { Id = ItemTemplateId, Name = "Material", BindType = ItemBindType.Normal, MaxCount = 1 });
}
