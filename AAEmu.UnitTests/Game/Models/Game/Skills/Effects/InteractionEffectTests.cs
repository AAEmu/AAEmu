using System.Reflection;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.World;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Game.Skills.Effects;

/// <summary>
/// Buff tick effects are applied with an EffectSource that has a Buff but no Skill.
/// A SummonDoodad interaction from such a tick must still create its doodad.
/// </summary>
[NotInParallel]
public class InteractionEffectTests
{
    private const uint TrashDoodadId = 1001;
    private const uint NewDoodadObjId = 5555;

    private static readonly FieldInfo s_doodadInstance = InstanceField<DoodadManager>();
    private static readonly FieldInfo s_worldInstance = InstanceField<WorldManager>();

    private object _previousDoodadManager;
    private object _previousWorldManager;
    private WorldConfig _previousWorldConfig;

    private static FieldInfo InstanceField<T>() where T : class =>
        typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;

    [Before(Test)]
    public void Setup()
    {
        var objectIds = Mock.Of<IObjectIdManager>();
        objectIds.GetNextId().Returns(NewDoodadObjId);

        var doodadManager = new DoodadManager(
            objectIds.Object,
            Mock.Of<IDoodadIdManager>().Object,
            Mock.Of<IItemManager>().Object,
            new Lazy<IHousingManager>(() => Mock.Of<IHousingManager>().Object),
            Mock.Of<ISusManager>().Object);
        typeof(DoodadManager).GetField("_templates", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(doodadManager, new Dictionary<uint, DoodadTemplate> { [TrashDoodadId] = new() { Id = TrashDoodadId } });

        var worldManager = new WorldManager(
            Mock.Of<ITickManager>().Object,
            Mock.Of<IWorldIdManager>().Object,
            new Lazy<IZoneManager>(() => Mock.Of<IZoneManager>().Object),
            new Lazy<IIndunManager>(() => Mock.Of<IIndunManager>().Object),
            new Lazy<IFamilyManager>(() => Mock.Of<IFamilyManager>().Object));

        _previousDoodadManager = s_doodadInstance.GetValue(null);
        _previousWorldManager = s_worldInstance.GetValue(null);
        s_doodadInstance.SetValue(null, doodadManager);
        s_worldInstance.SetValue(null, worldManager);

        // Doodad.InitDoodad reads the growth rate
        _previousWorldConfig = AppConfiguration.Instance.World;
        AppConfiguration.Instance.World = new WorldConfig();
    }

    [After(Test)]
    public void Teardown()
    {
        s_doodadInstance.SetValue(null, _previousDoodadManager);
        s_worldInstance.SetValue(null, _previousWorldManager);
        AppConfiguration.Instance.World = _previousWorldConfig;
    }

    private static CharacterMock CreateUnitInWorld()
    {
        var unit = new CharacterMock { ObjId = 10 };
        var world = new WorldInstance(new WorldTemplate(), 1, true, unit.Transform.InstanceId);
        // This world has no runtime services for its finalizer to shut down.
        GC.SuppressFinalize(world);
        unit.ParentWorld = world;
        return unit;
    }

    [Test]
    public async Task Apply_SummonDoodadFromBuffTick_SpawnsTheDoodad()
    {
        var owner = CreateUnitInWorld();
        var effect = new InteractionEffect { WorldInteraction = WorldInteractionType.SummonDoodad, DoodadId = TrashDoodadId };

        // Mirrors the tick call shape of BuffTemplate.TimeToTimeApply (simplified: optional arguments passed as null)
        effect.Apply(owner, null, owner, new SkillCastUnitTarget(owner.ObjId), null,
            new EffectSource(new BuffTemplate { Id = 3045 }), new SkillObject(), DateTime.UtcNow);

        var doodad = owner.ParentWorld.GetDoodad(NewDoodadObjId);
        await Assert.That(doodad).IsNotNull();
        await Assert.That(doodad.TemplateId).IsEqualTo(TrashDoodadId);
    }

    [Test]
    public async Task Apply_OtherInteractionFromBuffTick_DoesNothing()
    {
        var owner = CreateUnitInWorld();
        var effect = new InteractionEffect { WorldInteraction = WorldInteractionType.Cutdown, DoodadId = TrashDoodadId };

        effect.Apply(owner, null, owner, new SkillCastUnitTarget(owner.ObjId), null,
            new EffectSource(new BuffTemplate { Id = 3045 }), new SkillObject(), DateTime.UtcNow);

        await Assert.That(owner.ParentWorld.GetDoodad(NewDoodadObjId)).IsNull();
    }
}
