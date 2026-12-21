using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Funcs;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Models.Game.DoodadObj.Funcs;

[NotInParallel]
public sealed class DoodadFuncConsumeChangerTests
{
    private const uint FuncId = 77;
    private const uint PackTemplateId = 31000;

    private ItemTestScope _scope;

    [Before(Test)]
    public void Setup()
    {
        _scope = new ItemTestScope();
        _scope.AllowConsumeChangerItem(FuncId, PackTemplateId);
    }

    [After(Test)]
    public void Teardown()
    {
        _scope.Dispose();
    }

    [Test]
    public async Task Use_EmptySlot_StoresWornPack()
    {
        var player = _scope.CreateCharacter(1, 100);
        var pack = WearPack(player, 1000);
        var slot = new Doodad();

        CreateFunc().Use(player, slot, 0);

        await Assert.That(slot.ItemId).IsEqualTo(pack.Id);
        await Assert.That(slot.ItemTemplateId).IsEqualTo(PackTemplateId);
        await Assert.That(slot.ToNextPhase).IsTrue();
        await Assert.That(pack.SlotType).IsEqualTo(SlotType.System);
    }

    [Test]
    public async Task Use_SlotAlreadyHoldsPack_KeepsOldLinkAndWornPack()
    {
        var player = _scope.CreateCharacter(1, 100);
        var stored = _scope.CreateItem(900, PackTemplate());
        player.Inventory.SystemContainer.AddOrMoveExistingItem(ItemTaskType.Invalid, stored);
        var slot = new Doodad { ItemId = stored.Id, ItemTemplateId = PackTemplateId };
        var worn = WearPack(player, 1000);

        CreateFunc().Use(player, slot, 0);

        // Overwriting the link would leave the stored pack in the System container with nothing pointing at it
        await Assert.That(slot.ItemId).IsEqualTo(stored.Id);
        await Assert.That(slot.ToNextPhase).IsFalse();
        await Assert.That(worn.SlotType).IsEqualTo(SlotType.Equipment);
    }

    [Test]
    public async Task Use_MoveToSystemContainerFails_LeavesSlotEmpty()
    {
        var player = _scope.CreateCharacter(1, 100);
        var pack = WearPack(player, 1000);
        // No room in the System container, so the pack can't be moved into it
        player.Inventory.SystemContainer.ContainerSize = 0;
        var slot = new Doodad();

        CreateFunc().Use(player, slot, 0);

        await Assert.That(slot.ItemId).IsEqualTo(0ul);
        await Assert.That(slot.ItemTemplateId).IsEqualTo(0u);
        await Assert.That(slot.ToNextPhase).IsFalse();
        await Assert.That(pack.SlotType).IsEqualTo(SlotType.Equipment);
    }

    [Test]
    public async Task Use_TwoPlayersStoreIntoSameSlotAtOnce_OnlyOnePackLeavesItsOwner()
    {
        // Skill tasks run on the thread pool, so two players can finish storing into the same slot at the same moment
        const int rounds = 300;
        var func = CreateFunc();
        for (var round = 0; round < rounds; round++)
        {
            // New character and item ids every round, containers are registered per character id
            var firstId = 1 + (uint)round * 2;
            var first = _scope.CreateCharacter(firstId, 100 + firstId);
            var second = _scope.CreateCharacter(firstId + 1, 101 + firstId);
            var firstPack = WearPack(first, 10_000 + firstId);
            var secondPack = WearPack(second, 10_001 + firstId);
            var slot = new Doodad();

            using var start = new Barrier(2);
            var a = Task.Factory.StartNew(() => { start.SignalAndWait(); func.Use(first, slot, 0); }, TaskCreationOptions.LongRunning);
            var b = Task.Factory.StartNew(() => { start.SignalAndWait(); func.Use(second, slot, 0); }, TaskCreationOptions.LongRunning);
            await Task.WhenAll(a, b);

            // The slot links exactly one pack, and only that pack was taken from its owner
            var stored = slot.ItemId == firstPack.Id ? firstPack : secondPack;
            var kept = stored == firstPack ? secondPack : firstPack;
            await Assert.That(slot.ItemId).IsEqualTo(stored.Id);
            await Assert.That(stored.SlotType).IsEqualTo(SlotType.System);
            await Assert.That(kept.SlotType).IsEqualTo(SlotType.Equipment);
        }
    }

    private static DoodadFuncConsumeChanger CreateFunc() =>
        new() { Id = FuncId, SlotId = (uint)EquipmentItemSlot.Backpack, Count = 1 };

    private static BackpackTemplate PackTemplate() =>
        new() { Id = PackTemplateId, Name = "Trade Pack", BindType = ItemBindType.Normal, MaxCount = 1 };

    private Item WearPack(AAEmu.Game.Models.Game.Char.Character player, ulong itemId)
    {
        var pack = _scope.CreateItem(itemId, PackTemplate());
        // Skip the gear bonus updates when the pack is worn or taken off, they need skill data
        player.Inventory.Equipment.ParentUnit = null;
        player.Inventory.Equipment.AddOrMoveExistingItem(ItemTaskType.Invalid, pack, (int)EquipmentItemSlot.Backpack);
        return pack;
    }
}
