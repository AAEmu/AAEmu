using System.Reflection;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Core.Packets.C2G;

/// <summary>
/// Looting a func-driven loot doodad from the loot window runs Doodad.Use(caster, 0). Afterwards the doodad may only be
/// removed by the packet handler when its new phase has nothing left to run. Phase ids are taken from the 1.2 data.
/// </summary>
[NotInParallel]
public class CSLootOpenBagPacketTests
{
    private const uint LootFuncId = 1;

    // Old pine after thinning: one LootItem that leads back to the normal pine.
    private const uint OldPinePhase = 4994;
    private const uint NormalPinePhase = 2815;

    // Ship debris (doodad 1322): two LootItem rows leading to a phase that only has DoodadFuncFinal.
    private const uint DebrisLootPhase = 2130;
    private const uint DebrisFinalPhase = 2131;

    // Gem of temptation (doodad 1057): LootItem leads to a phase without funcs or phase funcs.
    private const uint GemLootPhase = 1379;
    private const uint GemEmptyPhase = 1945;

    private FieldInfo _doodadInstanceField;
    private FieldInfo _skillInstanceField;
    private object _previousDoodadManager;
    private object _previousSkillManager;
    private DoodadManager _doodadManager;

    [Before(Test)]
    public void Setup()
    {
        _doodadManager = new DoodadManager(
            Mock.Of<IObjectIdManager>().Object,
            Mock.Of<IDoodadIdManager>().Object,
            Mock.Of<IItemManager>().Object,
            new Lazy<IHousingManager>(() => Mock.Of<IHousingManager>().Object),
            Mock.Of<ISusManager>().Object);
        SetField(_doodadManager, "_funcsByGroups", new Dictionary<uint, List<DoodadFunc>>
        {
            [OldPinePhase] = [LootFunc(OldPinePhase, NormalPinePhase)],
            [NormalPinePhase] =
            [
                new DoodadFunc { GroupId = NormalPinePhase, FuncId = 270, FuncType = "DoodadFuncClimb", NextPhase = -1 },
                new DoodadFunc { GroupId = NormalPinePhase, FuncId = 844, FuncType = "DoodadFuncUse", SkillId = 13977, NextPhase = 4995 }
            ],
            [DebrisLootPhase] = [LootFunc(DebrisLootPhase, DebrisFinalPhase), LootFunc(DebrisLootPhase, DebrisFinalPhase)],
            [GemLootPhase] = [LootFunc(GemLootPhase, GemEmptyPhase)]
        });
        // Phase funcs are listed without templates, so they are present on the doodad but do nothing when run.
        SetField(_doodadManager, "_phaseFuncs", new Dictionary<uint, List<DoodadPhaseFunc>>
        {
            [OldPinePhase] = [new DoodadPhaseFunc { GroupId = OldPinePhase, FuncId = 3360, FuncType = "DoodadFuncTimer" }],
            [NormalPinePhase] = [new DoodadPhaseFunc { GroupId = NormalPinePhase, FuncId = 383, FuncType = "DoodadFuncTimer" }],
            [DebrisFinalPhase] = [new DoodadPhaseFunc { GroupId = DebrisFinalPhase, FuncId = 448, FuncType = "DoodadFuncFinal" }]
        });
        SetField(_doodadManager, "_phaseFuncTemplates", new Dictionary<string, Dictionary<uint, DoodadPhaseFuncTemplate>>());
        SetLootResult(true);

        var skillManager = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
        SetField(skillManager, "_skills", new Dictionary<uint, SkillTemplate>());

        _doodadInstanceField = GetField(typeof(Singleton<DoodadManager>), "s_instance", BindingFlags.Static);
        _skillInstanceField = GetField(typeof(Singleton<SkillManager>), "s_instance", BindingFlags.Static);
        _previousDoodadManager = _doodadInstanceField.GetValue(null);
        _previousSkillManager = _skillInstanceField.GetValue(null);
        _doodadInstanceField.SetValue(null, _doodadManager);
        _skillInstanceField.SetValue(null, skillManager);
    }

    [After(Test)]
    public void Teardown()
    {
        _skillInstanceField.SetValue(null, _previousSkillManager);
        _doodadInstanceField.SetValue(null, _previousDoodadManager);
    }

    [Test]
    public async Task ShouldRemoveAfterFuncDrivenLoot_OldPineLooted_MovesToNormalPineAndIsKept()
    {
        var pine = LootDoodad(OldPinePhase);

        await Assert.That(pine.FuncGroupId).IsEqualTo(NormalPinePhase);
        await Assert.That(CSLootOpenBagPacket.ShouldRemoveAfterFuncDrivenLoot(pine)).IsFalse();
    }

    [Test]
    public async Task ShouldRemoveAfterFuncDrivenLoot_OldPineLootNotGranted_StaysOldPineAndIsKept()
    {
        // Full bag (or a missed roll without a phase change): the loot func leaves ToNextPhase false.
        SetLootResult(false);

        var pine = LootDoodad(OldPinePhase);

        await Assert.That(pine.FuncGroupId).IsEqualTo(OldPinePhase);
        await Assert.That(CSLootOpenBagPacket.ShouldRemoveAfterFuncDrivenLoot(pine)).IsFalse();
    }

    [Test]
    public async Task ShouldRemoveAfterFuncDrivenLoot_ShipDebrisLooted_LeavesRemovalToFinalPhase()
    {
        var debris = LootDoodad(DebrisLootPhase);

        await Assert.That(debris.FuncGroupId).IsEqualTo(DebrisFinalPhase);
        await Assert.That(CSLootOpenBagPacket.ShouldRemoveAfterFuncDrivenLoot(debris)).IsFalse();
    }

    [Test]
    public async Task ShouldRemoveAfterFuncDrivenLoot_LootedIntoPhaseWithNothingToRun_ReturnsTrue()
    {
        var gem = LootDoodad(GemLootPhase);

        await Assert.That(gem.FuncGroupId).IsEqualTo(GemEmptyPhase);
        await Assert.That(CSLootOpenBagPacket.ShouldRemoveAfterFuncDrivenLoot(gem)).IsTrue();
    }

    private static DoodadFunc LootFunc(uint phase, uint nextPhase) =>
        new() { GroupId = phase, FuncId = LootFuncId, FuncType = "DoodadFuncLootItem", NextPhase = (int)nextPhase };

    private static RecordingDoodad LootDoodad(uint phase)
    {
        var doodad = new RecordingDoodad
        {
            ObjId = 20,
            OwnerType = DoodadOwnerType.System,
            Template = new DoodadTemplate { Group = new DoodadGroups() },
            FuncGroupId = phase
        };

        // Same call as CSLootOpenBagPacket makes for func-driven loot doodads.
        doodad.Use(new RecordingCharacter { ObjId = 10 }, 0);
        return doodad;
    }

    private void SetLootResult(bool granted)
    {
        // Registered under the DoodadFuncLootItem type so Doodad.Use(caster, 0) runs it like a real loot row.
        SetField(_doodadManager, "_funcTemplates", new Dictionary<string, Dictionary<uint, DoodadFuncTemplate>>
        {
            ["DoodadFuncLootItem"] = new() { [LootFuncId] = new StubLootTemplate(granted) }
        });
    }

    private static void SetField(object target, string name, object value)
    {
        GetField(target.GetType(), name, BindingFlags.Instance).SetValue(target, value);
    }

    private static FieldInfo GetField(Type type, string name, BindingFlags scope)
    {
        return type.GetField(name, scope | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(type.FullName, name);
    }

    private sealed class StubLootTemplate(bool granted) : DoodadFuncTemplate
    {
        public override void Use(BaseUnit caster, Doodad owner, uint skillId, int nextPhase = 0)
        {
            owner.ToNextPhase = granted;
        }
    }

    private sealed class RecordingCharacter : Character
    {
        public RecordingCharacter() : base(null)
        {
        }

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
        }
    }

    private sealed class RecordingDoodad : Doodad
    {
        public override void BroadcastPacket(GamePacket packet, bool self)
        {
        }
    }
}
