using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models.Game.Units;

public class UnitGearProcsTests
{
    // item template id -> proc ids, like item_proc_bindings
    private static readonly Dictionary<uint, List<uint>> Bindings = new()
    {
        [1000] = [10],        // armor piece with its own proc
        [26855] = [72],       // lunastone (1.2: 견고한 불꽃의 달그림자 -> proc 72)
        [2000] = [20],        // lunagem
    };

    private static readonly Dictionary<uint, EquipItemSet> Sets = new()
    {
        [5] = CreateSet(5, (2, 50u), (4, 51u)),
    };

    private static EquipItemSet CreateSet(uint id, params (int Pieces, uint ProcId)[] bonuses)
    {
        var set = new EquipItemSet { Id = id };
        foreach (var (pieces, procId) in bonuses)
            set.Bonuses.Add(new EquipItemSetBonus { NumPieces = pieces, ItemProcId = procId });
        return set;
    }

    private static HashSet<uint> Collect(params Item[] items)
    {
        return Unit.CollectGearProcIds(items, id => Bindings.GetValueOrDefault(id) ?? [], id => Sets.GetValueOrDefault(id));
    }

    private static EquipItem CreateItem(uint templateId, uint setId = 0)
    {
        return new EquipItem { TemplateId = templateId, Template = new EquipItemTemplate { Id = templateId, EquipItemSetId = setId } };
    }

    private sealed class BreakableItem : EquipItem
    {
        public override byte MaxDurability => 100;
    }

    [Test]
    public async Task CollectGearProcIds_ItemWithBinding_ReturnsItsProc()
    {
        var procs = Collect(CreateItem(1000));

        await Assert.That(procs).IsEquivalentTo(new[] { 10u });
    }

    [Test]
    public async Task CollectGearProcIds_InstalledLunastone_ReturnsLunastoneProc()
    {
        var item = CreateItem(3000);
        item.RuneId = 26855;

        var procs = Collect(item);

        await Assert.That(procs).IsEquivalentTo(new[] { 72u });
    }

    [Test]
    public async Task CollectGearProcIds_SocketedGem_ReturnsGemProc()
    {
        var item = CreateItem(3000);
        item.GemIds[0] = 2000;

        var procs = Collect(item);

        await Assert.That(procs).IsEquivalentTo(new[] { 20u });
    }

    [Test]
    public async Task CollectGearProcIds_WeaponWithHoldableProc_ReturnsWeaponProc()
    {
        var weapon = new EquipItem
        {
            TemplateId = 4000,
            Template = new WeaponTemplate { Id = 4000, HoldableTemplate = new Holdable { ItemProcId = 30 } }
        };

        var procs = Collect(weapon);

        await Assert.That(procs).IsEquivalentTo(new[] { 30u });
    }

    [Test]
    public async Task CollectGearProcIds_DestroyedItem_ReturnsNoProcs()
    {
        var broken = new BreakableItem { TemplateId = 1000, Template = new EquipItemTemplate { Id = 1000 }, Durability = 0, RuneId = 26855 };

        var procs = Collect(broken);

        await Assert.That(procs).IsEmpty();
    }

    [Test]
    public async Task CollectGearProcIds_RepairedItem_ReturnsItsProcsAgain()
    {
        var item = new BreakableItem { TemplateId = 1000, Template = new EquipItemTemplate { Id = 1000 }, Durability = 1, RuneId = 26855 };

        var procs = Collect(item);

        await Assert.That(procs).IsEquivalentTo(new[] { 10u, 72u });
    }

    [Test]
    public async Task CollectGearProcIds_SetPiecesBelowAndAboveThreshold_ReturnsOnlyMetBonuses()
    {
        var three = Collect(CreateItem(6001, 5), CreateItem(6002, 5), CreateItem(6003, 5));
        var one = Collect(CreateItem(6001, 5));

        await Assert.That(three).IsEquivalentTo(new[] { 50u });
        await Assert.That(one).IsEmpty();
    }

    [Test]
    public async Task CollectGearProcIds_FullSet_ReturnsAllSetBonusProcs()
    {
        var procs = Collect(CreateItem(6001, 5), CreateItem(6002, 5), CreateItem(6003, 5), CreateItem(6004, 5));

        await Assert.That(procs).IsEquivalentTo(new[] { 50u, 51u });
    }

    [Test]
    public async Task CollectGearProcIds_DestroyedSetPiece_DoesNotCount()
    {
        var broken = new BreakableItem { TemplateId = 6002, Template = new EquipItemTemplate { Id = 6002, EquipItemSetId = 5 }, Durability = 0 };

        var procs = Collect(CreateItem(6001, 5), broken);

        await Assert.That(procs).IsEmpty();
    }

    [Test]
    public async Task CollectGearProcIds_NoItems_ReturnsEmpty()
    {
        await Assert.That(Collect()).IsEmpty();
    }
}
