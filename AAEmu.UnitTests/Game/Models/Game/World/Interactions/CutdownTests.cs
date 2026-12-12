using System.Reflection;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World.Interactions;
using AAEmu.Game.Models.StaticValues;

namespace AAEmu.UnitTests.Game.Models.Game.World.Interactions;

/// <summary>
/// Cutdown is the world interaction behind felling and thinning trees. Both must still use the doodad,
/// but only felling may send the tree-falling animation packet.
/// </summary>
[NotInParallel]
public class CutdownTests
{
    private const uint ThinningSkillId = SkillsEnum.Thinning;
    private const uint FellingSkillId = 13977; // a regular tree felling skill
    private const uint PhaseId = 2816;

    private FieldInfo _doodadInstanceField;
    private FieldInfo _skillInstanceField;
    private object _previousDoodadManager;
    private object _previousSkillManager;
    private RecordingFuncTemplate _func;

    [Before(Test)]
    public void Setup()
    {
        _func = new RecordingFuncTemplate { Id = 1 };

        var doodadManager = new DoodadManager(
            Mock.Of<IObjectIdManager>().Object,
            Mock.Of<IDoodadIdManager>().Object,
            Mock.Of<IItemManager>().Object,
            new Lazy<IHousingManager>(() => Mock.Of<IHousingManager>().Object),
            Mock.Of<ISusManager>().Object);
        // The current phase has one function for each skill, both pointing at the recording template.
        SetField(doodadManager, "_funcsByGroups", new Dictionary<uint, List<DoodadFunc>>
        {
            [PhaseId] =
            [
                new DoodadFunc { GroupId = PhaseId, FuncId = 1, FuncType = nameof(RecordingFuncTemplate), SkillId = ThinningSkillId, NextPhase = -1 },
                new DoodadFunc { GroupId = PhaseId, FuncId = 1, FuncType = nameof(RecordingFuncTemplate), SkillId = FellingSkillId, NextPhase = -1 }
            ]
        });
        SetField(doodadManager, "_funcTemplates", new Dictionary<string, Dictionary<uint, DoodadFuncTemplate>>
        {
            [nameof(RecordingFuncTemplate)] = new() { [1] = _func }
        });
        SetField(doodadManager, "_phaseFuncs", new Dictionary<uint, List<DoodadPhaseFunc>>());

        var skillManager = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
        SetField(skillManager, "_skills", new Dictionary<uint, SkillTemplate>());

        _doodadInstanceField = GetField(typeof(Singleton<DoodadManager>), "s_instance", BindingFlags.Static);
        _skillInstanceField = GetField(typeof(Singleton<SkillManager>), "s_instance", BindingFlags.Static);
        _previousDoodadManager = _doodadInstanceField.GetValue(null);
        _previousSkillManager = _skillInstanceField.GetValue(null);
        _doodadInstanceField.SetValue(null, doodadManager);
        _skillInstanceField.SetValue(null, skillManager);
    }

    [After(Test)]
    public void Teardown()
    {
        _skillInstanceField.SetValue(null, _previousSkillManager);
        _doodadInstanceField.SetValue(null, _previousDoodadManager);
    }

    [Test]
    public async Task Execute_Thinning_DoesNotSendFallingTreePacket()
    {
        var caster = new RecordingCharacter { ObjId = 10 };
        var tree = new RecordingDoodad { ObjId = 20, FuncGroupId = PhaseId };

        new Cutdown().Execute(caster, null, tree, null, ThinningSkillId, 0);

        await Assert.That(caster.Broadcasts.OfType<SCVegetationCutdowningPacket>().Count()).IsEqualTo(0);
    }

    [Test]
    public async Task Execute_Felling_SendsFallingTreePacket()
    {
        var caster = new RecordingCharacter { ObjId = 10 };
        var tree = new RecordingDoodad { ObjId = 20, FuncGroupId = PhaseId };

        new Cutdown().Execute(caster, null, tree, null, FellingSkillId, 0);

        await Assert.That(caster.Broadcasts.OfType<SCVegetationCutdowningPacket>().Count()).IsEqualTo(1);
    }

    [Test]
    [Arguments(ThinningSkillId)]
    [Arguments(FellingSkillId)]
    public async Task Execute_ThinningOrFelling_StillUsesDoodad(uint skillId)
    {
        var caster = new RecordingCharacter { ObjId = 10 };
        var tree = new RecordingDoodad { ObjId = 20, FuncGroupId = PhaseId };

        new Cutdown().Execute(caster, null, tree, null, skillId, 0);

        // Doodad.Use ran the phase function that belongs to this skill
        await Assert.That(_func.Calls.Count).IsEqualTo(1);
        await Assert.That(_func.Calls[0].SkillId).IsEqualTo(skillId);
        await Assert.That(_func.Calls[0].Owner).IsSameReferenceAs(tree);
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

    private sealed class RecordingFuncTemplate : DoodadFuncTemplate
    {
        public List<(Doodad Owner, uint SkillId)> Calls { get; } = [];

        public override void Use(BaseUnit caster, Doodad owner, uint skillId, int nextPhase = 0)
        {
            Calls.Add((owner, skillId));
        }
    }

    private sealed class RecordingCharacter : Character
    {
        public List<GamePacket> Broadcasts { get; } = [];

        public RecordingCharacter() : base(null)
        {
        }

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
            Broadcasts.Add(packet);
        }
    }

    private sealed class RecordingDoodad : Doodad
    {
        public override void BroadcastPacket(GamePacket packet, bool self)
        {
        }
    }
}
