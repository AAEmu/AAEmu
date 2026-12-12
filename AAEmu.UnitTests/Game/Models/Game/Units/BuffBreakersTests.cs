using System.Reflection;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Buffs;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models.Game.Units;

/// <summary>
/// buff_breakers rows say that buff_id ends when its owner receives a buff tagged buff_tag_id
/// (for example a stun ends gliding or a bard song). Buffs.AddBuff applies these rules after the new buff.
/// </summary>
[NotInParallel]
public class BuffBreakersTests
{
    private const uint StunTag = 7;
    private const uint OtherTag = 8;
    private const uint SongBuffId = 100; // broken by StunTag
    private const uint UnrelatedBuffId = 101; // no breaker rule
    private const uint StunBuffId = 200; // tagged StunTag
    private const uint HarmlessBuffId = 201; // tagged OtherTag only

    private readonly List<(FieldInfo Field, object Previous)> _swappedSingletons = [];
    private SkillManager _skillManager;

    [Before(Test)]
    public void Setup()
    {
        _skillManager = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
        InitializeEmptyCollections(_skillManager);
        SetField(_skillManager, "_buffTags", new Dictionary<uint, List<uint>>
        {
            [StunBuffId] = [StunTag],
            [HarmlessBuffId] = [OtherTag]
        });
        SetField(_skillManager, "_buffBreakers", new Dictionary<uint, HashSet<uint>>
        {
            [SongBuffId] = [StunTag]
        });
        SetField(_skillManager, "_buffs", new Dictionary<uint, BuffTemplate>
        {
            [SongBuffId] = new() { Id = SongBuffId, StackRule = BuffStackRule.Independent },
            [UnrelatedBuffId] = new() { Id = UnrelatedBuffId, StackRule = BuffStackRule.Independent },
            [StunBuffId] = new() { Id = StunBuffId, StackRule = BuffStackRule.Refresh },
            [HarmlessBuffId] = new() { Id = HarmlessBuffId, StackRule = BuffStackRule.Independent }
        });

        var buffGameData = new BuffGameData();
        InitializeEmptyCollections(buffGameData);

        // A refreshed buff replaces its dispel task in the TaskManager
        var tickManager = Mock.Of<ITickManager>();
        tickManager.OnTick.Returns(new TickManager.TickEventHandler());
        var taskManager = new TaskManager(tickManager.Object);

        UseSingleton(_skillManager);
        UseSingleton(buffGameData);
        UseSingleton(taskManager);
        UseSingleton(new EffectTaskManager(taskManager));
    }

    [After(Test)]
    public void Teardown()
    {
        for (var i = _swappedSingletons.Count - 1; i >= 0; i--)
            _swappedSingletons[i].Field.SetValue(null, _swappedSingletons[i].Previous);
        _swappedSingletons.Clear();
    }

    [Test]
    public async Task AddBuff_NewBuffTagBreaksExistingBuff_EndsExistingBuff()
    {
        var owner = new BaseUnit();
        AddBuff(owner, SongBuffId);

        AddBuff(owner, StunBuffId);

        await Assert.That(owner.Buffs.CheckBuff(SongBuffId)).IsFalse();
        await Assert.That(owner.Buffs.CheckBuff(StunBuffId)).IsTrue();
    }

    [Test]
    public async Task AddBuff_NewBuffTagBreaksExistingBuff_KeepsUnrelatedBuffs()
    {
        var owner = new BaseUnit();
        AddBuff(owner, SongBuffId);
        AddBuff(owner, UnrelatedBuffId);

        AddBuff(owner, StunBuffId);

        await Assert.That(owner.Buffs.CheckBuff(SongBuffId)).IsFalse();
        await Assert.That(owner.Buffs.CheckBuff(UnrelatedBuffId)).IsTrue();
    }

    [Test]
    public async Task AddBuff_NewBuffTagWithoutBreakerRule_KeepsExistingBuffs()
    {
        var owner = new BaseUnit();
        AddBuff(owner, SongBuffId);

        AddBuff(owner, HarmlessBuffId);

        await Assert.That(owner.Buffs.CheckBuff(SongBuffId)).IsTrue();
        await Assert.That(owner.Buffs.CheckBuff(HarmlessBuffId)).IsTrue();
    }

    [Test]
    public async Task AddBuff_RefreshedBreakingBuff_StillEndsExistingBuff()
    {
        var owner = new BaseUnit();
        // The stun is already active when the song starts, so only the refresh can end the song
        AddBuff(owner, StunBuffId);
        AddBuff(owner, SongBuffId);
        await Assert.That(owner.Buffs.CheckBuff(SongBuffId)).IsTrue();

        // StunBuffId uses BuffStackRule.Refresh, so this overwrites the active stun instead of adding a second one
        AddBuff(owner, StunBuffId);

        await Assert.That(owner.Buffs.CheckBuff(SongBuffId)).IsFalse();
        await Assert.That(owner.Buffs.GetBuffCountById(StunBuffId)).IsEqualTo(1);
    }

    private void AddBuff(BaseUnit owner, uint buffId)
    {
        var template = _skillManager.GetBuffTemplate(buffId);
        owner.Buffs.AddBuff(new Buff(owner, owner, new SkillCasterUnit(owner.ObjId), template, null, DateTime.UtcNow));
    }

    private void UseSingleton<T>(T instance) where T : class
    {
        var field = GetField(typeof(Singleton<T>), "s_instance", BindingFlags.Static);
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

    private static void SetField(object target, string name, object value)
    {
        GetField(target.GetType(), name, BindingFlags.Instance).SetValue(target, value);
    }

    private static FieldInfo GetField(Type type, string name, BindingFlags scope)
    {
        return type.GetField(name, scope | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(type.FullName, name);
    }
}
