using System.Reflection;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Skills.Effects.Enums;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

/// <summary>
/// Skill.ApplyEffects target selection: area skills aimed at a unit or doodad collect the units around the
/// target (WorldManager.GetAround leaves out the target itself), so the aimed unit or doodad must be added
/// back, and NPC removal effects must remove the casting NPC rather than another NPC of the same template.
/// </summary>
[NotInParallel]
public class SkillApplyEffectsTests
{
    private readonly List<(FieldInfo Field, object Previous)> _swappedSingletons = [];

    [Before(Test)]
    public void Setup()
    {
        var skillManager = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
        InitializeEmptyCollections(skillManager);

        // Doodad.OnSkillHit looks up the doodad's functions
        var doodadManager = new DoodadManager(
            Mock.Of<IObjectIdManager>().Object,
            Mock.Of<IDoodadIdManager>().Object,
            Mock.Of<IItemManager>().Object,
            new Lazy<IHousingManager>(() => Mock.Of<IHousingManager>().Object),
            Mock.Of<ISusManager>().Object);
        InitializeEmptyCollections(doodadManager);

        UseSingleton(skillManager);
        UseSingleton(doodadManager);
    }

    [After(Test)]
    public void Teardown()
    {
        for (var i = _swappedSingletons.Count - 1; i >= 0; i--)
            _swappedSingletons[i].Field.SetValue(null, _swappedSingletons[i].Previous);
        _swappedSingletons.Clear();
    }

    [Test]
    public async Task ApplyEffects_AnyUnitAreaSkillAimedAtUnit_AppliesEffectToAimedUnit()
    {
        // like Flash Bomb 17059: any unit, target selection, area radius 5
        var caster = new TestUnit { ObjId = 1 };
        var aimedUnit = new TestUnit { ObjId = 2 };
        var effect = new RecordingEffect();
        var skill = CreateSkill(17059, SkillTargetType.AnyUnit, SkillTargetSelection.Target, 5, effect);

        skill.ApplyEffects(caster, new SkillCasterUnit(caster.ObjId), aimedUnit, new SkillCastUnitTarget(aimedUnit.ObjId), null);

        await Assert.That(effect.Targets.Count).IsEqualTo(1);
        await Assert.That(effect.Targets[0]).IsSameReferenceAs(aimedUnit);
    }

    [Test]
    public async Task ApplyEffects_AnyUnitAreaSkillAimedAtCaster_DoesNotAddCaster()
    {
        var caster = new TestUnit { ObjId = 1 };
        var effect = new RecordingEffect();
        var skill = CreateSkill(17059, SkillTargetType.AnyUnit, SkillTargetSelection.Target, 5, effect);

        skill.ApplyEffects(caster, new SkillCasterUnit(caster.ObjId), caster, new SkillCastUnitTarget(caster.ObjId), null);

        await Assert.That(effect.Targets).IsEmpty();
    }

    [Test]
    public async Task ApplyEffects_DoodadAreaSkillAimedAtDoodad_AppliesInteractionToDoodadOnce()
    {
        // like Set Bomb 15724: doodad target, target selection, area radius 5
        var caster = new TestUnit { ObjId = 1 };
        var doodad = new TestDoodad { ObjId = 3 };
        var interaction = new RecordingInteractionEffect();
        var skill = CreateSkill(15724, SkillTargetType.Doodad, SkillTargetSelection.Target, 5, interaction);

        skill.ApplyEffects(caster, new SkillCasterUnit(caster.ObjId), doodad, new SkillCastDoodadTarget { ObjId = doodad.ObjId }, null);

        await Assert.That(interaction.Targets.Count).IsEqualTo(1);
        await Assert.That(interaction.Targets[0]).IsSameReferenceAs(doodad);
    }

    [Test]
    public async Task ApplyEffects_DoodadAreaSkillAimedAtDoodad_AppliesOtherEffectsToDoodad()
    {
        // the targeted doodad is put back into the skill's targets, so non-interaction effects reach it too
        var caster = new TestUnit { ObjId = 1 };
        var doodad = new TestDoodad { ObjId = 3 };
        var effect = new RecordingEffect();
        var skill = CreateSkill(15724, SkillTargetType.Doodad, SkillTargetSelection.Target, 5, effect);

        skill.ApplyEffects(caster, new SkillCasterUnit(caster.ObjId), doodad, new SkillCastDoodadTarget { ObjId = doodad.ObjId }, null);

        await Assert.That(effect.Targets.Count).IsEqualTo(1);
        await Assert.That(effect.Targets[0]).IsSameReferenceAs(doodad);
    }

    [Test]
    public async Task ApplyEffects_NonDoodadAreaSkillAimedAtDoodad_GivesOnlyInteractionEffectTheDoodad()
    {
        var caster = new TestUnit { ObjId = 1 };
        var doodad = new TestDoodad { ObjId = 3 };
        var interaction = new RecordingInteractionEffect();
        var otherEffect = new RecordingEffect();
        var skill = CreateSkill(1, SkillTargetType.Self, SkillTargetSelection.Target, 5, interaction, otherEffect);

        skill.ApplyEffects(caster, new SkillCasterUnit(caster.ObjId), doodad, new SkillCastDoodadTarget { ObjId = doodad.ObjId }, null);

        await Assert.That(interaction.Targets.Count).IsEqualTo(1);
        await Assert.That(interaction.Targets[0]).IsSameReferenceAs(doodad);
        await Assert.That(otherEffect.Targets).IsEmpty();
    }

    [Test]
    public async Task ApplyEffects_KillNpcWithoutCorpseCastByThatNpc_RemovesCastingNpc()
    {
        // High Priestess 10457 casting 17134 (self, no area) while another High Priestess is in the world
        const uint priestessTemplateId = 10457;
        var otherPriestess = new TestNpc { ObjId = 2, TemplateId = priestessTemplateId, Hp = 100 };
        var castingPriestess = new TestNpc { ObjId = 5, TemplateId = priestessTemplateId, Hp = 100 };
        var world = new WorldInstance(new WorldTemplate(), 1, true, castingPriestess.Transform.InstanceId);
        // This world has no runtime services for its finalizer to shut down.
        GC.SuppressFinalize(world);
        otherPriestess.ParentWorld = world;
        castingPriestess.ParentWorld = world;
        // Only the other priestess is registered, so GetNpcByTemplateId() can only return her
        world.SetNpc(otherPriestess.ObjId, otherPriestess);
        var removeEffect = new RecordingKillNpcWithoutCorpseEffect { NpcId = priestessTemplateId };
        var skill = CreateSkill(17134, SkillTargetType.Self, SkillTargetSelection.Source, 0, removeEffect);

        skill.ApplyEffects(castingPriestess, new SkillCasterUnit(castingPriestess.ObjId), castingPriestess,
            new SkillCastUnitTarget(castingPriestess.ObjId), null);

        await Assert.That(removeEffect.Casters.Count).IsEqualTo(1);
        await Assert.That(removeEffect.Casters[0]).IsSameReferenceAs(castingPriestess);
    }

    private static Skill CreateSkill(uint id, SkillTargetType targetType, SkillTargetSelection targetSelection, int areaRadius,
        params EffectTemplate[] effects)
    {
        var template = new SkillTemplate
        {
            Id = id,
            TargetType = targetType,
            TargetSelection = targetSelection,
            TargetRelation = SkillTargetRelation.Any,
            TargetAreaRadius = areaRadius
        };
        foreach (var effect in effects)
        {
            template.Effects.Add(new SkillEffect
            {
                Template = effect,
                ApplicationMethod = SkillEffectApplicationMethod.Target,
                Chance = 100,
                StartLevel = 0,
                EndLevel = byte.MaxValue
            });
        }

        return new Skill(template);
    }

    private void UseSingleton<T>(T instance) where T : class
    {
        var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(typeof(Singleton<T>).FullName, "s_instance");
        _swappedSingletons.Add((field, field.GetValue(null)));
        field.SetValue(null, instance);
    }

    /// <summary>
    /// Gives every collection field that Load() would fill an empty collection
    /// </summary>
    private static void InitializeEmptyCollections(object target)
    {
        foreach (var field in target.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            if (field.GetValue(target) != null || !field.FieldType.IsGenericType)
                continue;
            var definition = field.FieldType.GetGenericTypeDefinition();
            if (definition == typeof(Dictionary<,>) || definition == typeof(List<>) || definition == typeof(HashSet<>))
                field.SetValue(target, Activator.CreateInstance(field.FieldType));
        }
    }

    private sealed class RecordingEffect : EffectTemplate
    {
        public List<BaseUnit> Targets { get; } = [];

        public override bool OnActionTime => false;

        public override void Apply(BaseUnit caster, SkillCaster casterObj, BaseUnit target, SkillCastTarget targetObj,
            CastAction castObj, EffectSource source, SkillObject skillObject, DateTime time,
            CompressedGamePackets packetBuilder = null)
        {
            Targets.Add(target);
        }
    }

    private sealed class RecordingInteractionEffect : InteractionEffect
    {
        public List<BaseUnit> Targets { get; } = [];

        public override void Apply(BaseUnit caster, SkillCaster casterObj, BaseUnit target, SkillCastTarget targetObj,
            CastAction castObj, EffectSource source, SkillObject skillObject, DateTime time,
            CompressedGamePackets packetBuilder = null)
        {
            Targets.Add(target);
        }
    }

    private sealed class RecordingKillNpcWithoutCorpseEffect : KillNpcWithoutCorpseEffect
    {
        public List<BaseUnit> Casters { get; } = [];

        public override void Apply(BaseUnit caster, SkillCaster casterObj, BaseUnit target, SkillCastTarget targetObj,
            CastAction castObj, EffectSource source, SkillObject skillObject, DateTime time,
            CompressedGamePackets packetBuilder = null)
        {
            Casters.Add(caster);
        }
    }

    private sealed class TestUnit : Unit
    {
        public override void BroadcastPacket(GamePacket packet, bool self)
        {
        }
    }

    private sealed class TestNpc : Npc
    {
        public override void BroadcastPacket(GamePacket packet, bool self)
        {
        }
    }

    private sealed class TestDoodad : Doodad
    {
        public override void BroadcastPacket(GamePacket packet, bool self)
        {
        }
    }
}
