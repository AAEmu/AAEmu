using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Funcs;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.World.Interactions;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Models.Game.World.Interactions;

[NotInParallel]
public sealed class RecoverItemTests
{
    private const uint FuncGroupId = 9100;
    private const uint ItemTemplateId = 31000;

    private ItemTestScope _scope;

    [Before(Test)]
    public void Setup()
    {
        _scope = new ItemTestScope();
        _scope.AddFuncTemplate(FuncGroupId, "DoodadFuncRecoverItem", new DoodadFuncRecoverItem { Id = 1 });
    }

    [After(Test)]
    public void Teardown()
    {
        _scope.Dispose();
    }

    [Test]
    public async Task Execute_ItemRecovered_RemovesDoodad()
    {
        var player = _scope.CreateCharacter(1, 100);
        var item = CreatePlacedItem(player, 5000);
        var doodad = new RecordingDoodad { ItemId = item.Id, ItemTemplateId = ItemTemplateId, FuncGroupId = FuncGroupId };

        new RecoverItem().Execute(player, null, doodad, null, 0, 0);

        await Assert.That(item.SlotType).IsEqualTo(SlotType.Inventory);
        await Assert.That(doodad.DeleteCalls).IsEqualTo(1);
    }

    [Test]
    public async Task Execute_BagFull_KeepsDoodadAndItem()
    {
        var player = _scope.CreateCharacter(1, 100);
        player.Inventory.Bag.ContainerSize = 1;
        player.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Invalid,
            _scope.CreateItem(4000, new ItemTemplate { Id = 1, Name = "Filler", BindType = ItemBindType.Normal, MaxCount = 1 }));
        var item = CreatePlacedItem(player, 5000);
        var doodad = new RecordingDoodad { ItemId = item.Id, ItemTemplateId = ItemTemplateId, FuncGroupId = FuncGroupId };

        new RecoverItem().Execute(player, null, doodad, null, 0, 0);

        // Removing the doodad here would also destroy the item that is still in the System container
        await Assert.That(doodad.DeleteCalls).IsEqualTo(0);
        await Assert.That(doodad.ItemId).IsEqualTo(item.Id);
        await Assert.That(item.SlotType).IsEqualTo(SlotType.System);
    }

    private Item CreatePlacedItem(AAEmu.Game.Models.Game.Char.Character player, ulong id)
    {
        var item = _scope.CreateItem(id, new ItemTemplate { Id = ItemTemplateId, Name = "Material", BindType = ItemBindType.Normal, MaxCount = 1 });
        player.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.Invalid, item);
        return item;
    }

    private sealed class RecordingDoodad : Doodad
    {
        public int DeleteCalls { get; private set; }

        public override void Delete()
        {
            DeleteCalls++;
        }
    }
}
