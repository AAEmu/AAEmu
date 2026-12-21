using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Models.Game.Char;

[NotInParallel]
public sealed class InventoryClientMoveTests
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
    [Arguments(SlotType.System)]
    [Arguments(SlotType.Mail)]
    [Arguments(SlotType.Auction)]
    public async Task SplitOrMoveItem_OutOfHandlerOnlyContainer_IsRefused(SlotType sourceType)
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = CreateItem(5000);
        GetContainer(player, sourceType).AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        var moved = player.Inventory.SplitOrMoveItem(ItemTaskType.SwapItems, item.Id, sourceType, (byte)item.Slot, 0, SlotType.Inventory, 0);

        await Assert.That(moved).IsFalse();
        await Assert.That(item.SlotType).IsEqualTo(sourceType);
    }

    [Test]
    [Arguments(SlotType.System)]
    [Arguments(SlotType.Mail)]
    [Arguments(SlotType.Auction)]
    public async Task SplitOrMoveItem_IntoHandlerOnlyContainer_IsRefused(SlotType targetType)
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = CreateItem(5000);
        player.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        var moved = player.Inventory.SplitOrMoveItem(ItemTaskType.SwapItems, item.Id, SlotType.Inventory, (byte)item.Slot, 0, targetType, 0);

        await Assert.That(moved).IsFalse();
        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
    }

    [Test]
    public async Task SplitOrMoveItem_BagToWarehouse_StillMoves()
    {
        var player = _scope.CreateCharacter(1, 100);
        player.Inventory.Warehouse.ContainerSize = 50;
        var item = CreateItem(5000);
        player.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        var moved = player.Inventory.SplitOrMoveItem(ItemTaskType.SwapItems, item.Id, SlotType.Inventory, (byte)item.Slot, 0, SlotType.Bank, 0);

        await Assert.That(moved).IsTrue();
        await Assert.That(item.SlotType).IsEqualTo(SlotType.Bank);
    }

    [Test]
    public async Task SwapCofferItems_OutOfSystemContainer_IsRefused()
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = CreateItem(5000);
        player.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        var moved = player.Inventory.SwapCofferItems(item.Id, 0, SlotType.System, (byte)item.Slot, SlotType.Inventory, 0, 0);

        await Assert.That(moved).IsFalse();
        await Assert.That(item.SlotType).IsEqualTo(SlotType.System);
    }

    [Test]
    [Arguments(SlotType.System)]
    [Arguments(SlotType.Mail)]
    [Arguments(SlotType.Auction)]
    public async Task SwapCofferItems_ItemClaimedInInventoryButHeldElsewhere_IsRefused(SlotType heldIn)
    {
        var player = _scope.CreateCharacter(1, 100);
        player.Inventory.Warehouse.ContainerSize = 50;
        var item = CreateItem(5000);
        GetContainer(player, heldIn).AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        // The client claims the item is in its bag, the guard must look at the container that really holds it
        var moved = player.Inventory.SwapCofferItems(item.Id, 0, SlotType.Inventory, (byte)item.Slot, SlotType.Bank, 0, 0);

        await Assert.That(moved).IsFalse();
        await Assert.That(item.SlotType).IsEqualTo(heldIn);
    }

    [Test]
    [Arguments(SlotType.System)]
    [Arguments(SlotType.Mail)]
    [Arguments(SlotType.Auction)]
    public async Task SplitCofferItems_ItemClaimedInInventoryButHeldElsewhere_IsRefused(SlotType heldIn)
    {
        var player = _scope.CreateCharacter(1, 100);
        player.Inventory.Warehouse.ContainerSize = 50;
        var item = CreateItem(5000);
        GetContainer(player, heldIn).AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        var moved = player.Inventory.SplitCofferItems(1, item.Id, 0, SlotType.Inventory, (byte)item.Slot, SlotType.Bank, 0, 0);

        await Assert.That(moved).IsFalse();
        await Assert.That(item.SlotType).IsEqualTo(heldIn);
    }

    [Test]
    public async Task SwapCofferItems_TargetItemHeldElsewhere_IsRefused()
    {
        var player = _scope.CreateCharacter(1, 100);
        player.Inventory.Warehouse.ContainerSize = 50;
        var item = CreateItem(5000);
        player.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Invalid, item);
        var attachment = CreateItem(5001);
        player.Inventory.MailAttachments.AddOrMoveExistingItem(ItemTaskType.Invalid, attachment);

        // The client names a mail attachment as the item to swap with
        var moved = player.Inventory.SwapCofferItems(item.Id, attachment.Id, SlotType.Inventory, (byte)item.Slot, SlotType.Bank, (byte)attachment.Slot, 0);

        await Assert.That(moved).IsFalse();
        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
        await Assert.That(attachment.SlotType).IsEqualTo(SlotType.Mail);
    }

    [Test]
    public async Task SwapCofferItems_BagToWarehouse_StillMoves()
    {
        var player = _scope.CreateCharacter(1, 100);
        player.Inventory.Warehouse.ContainerSize = 50;
        var item = CreateItem(5000);
        player.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Invalid, item);

        var moved = player.Inventory.SwapCofferItems(item.Id, 0, SlotType.Inventory, (byte)item.Slot, SlotType.Bank, 0, 0);

        await Assert.That(moved).IsTrue();
        await Assert.That(item.SlotType).IsEqualTo(SlotType.Bank);
    }

    private Item CreateItem(ulong id) =>
        _scope.CreateItem(id, new ItemTemplate { Id = 31000, Name = "Material", BindType = ItemBindType.Normal, MaxCount = 1 });

    private static ItemContainer GetContainer(Character player, SlotType slotType) => slotType switch
    {
        SlotType.System => player.Inventory.SystemContainer,
        SlotType.Mail => player.Inventory.MailAttachments,
        SlotType.Auction => player.Inventory.AuctionAttachments,
        _ => throw new ArgumentOutOfRangeException(nameof(slotType))
    };
}
