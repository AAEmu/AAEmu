using System.Reflection;
using System.Runtime.CompilerServices;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.UnitTests.Utils;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public sealed class SlaveManagerSummonTests
{
    private static readonly FieldInfo s_slaveGameDataInstance =
        typeof(Singleton<SlaveGameData>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;

    private ItemTestScope _scope;
    private object _previousSlaveGameData;

    [Before(Test)]
    public void Setup()
    {
        _scope = new ItemTestScope();
        _previousSlaveGameData = s_slaveGameDataInstance.GetValue(null);
        // SlaveGameData without any loaded data: the first thing summoning a vehicle does is look up its slave
        // template there, and with no template dictionary that lookup throws. So the test sees an exception
        // exactly when Create() goes on to summon a vehicle.
        s_slaveGameDataInstance.SetValue(null, RuntimeHelpers.GetUninitializedObject(typeof(SlaveGameData)));
    }

    [After(Test)]
    public void Teardown()
    {
        s_slaveGameDataInstance.SetValue(null, _previousSlaveGameData);
        _scope.Dispose();
    }

    [Test]
    public async Task Create_ActiveVehicleStillCarriesPack_DoesNotSummonAnother()
    {
        var world = new WorldInstance(new WorldTemplate(), 1, true, 0);
        // This world has no runtime services for its finalizer to shut down.
        GC.SuppressFinalize(world);
        var slaveManager = new SlaveManager(world);

        var owner = _scope.CreateCharacter(1, 100);
        var loadedVehicle = new Slave { ObjId = 500, Summoner = owner, Hp = 100 };
        loadedVehicle.AttachedDoodads.Add(new Doodad { ObjId = 501, ItemId = 900, ItemTemplateId = 31000 });
        world.AddObject(loadedVehicle);

        var summonItem = _scope.CreateItem(77, new SummonSlaveTemplate { Id = 7000, Name = "Farm Hauler", SlaveId = 999, BindType = ItemBindType.Normal, MaxCount = 1 });
        var skillData = new SkillItem { ItemId = summonItem.Id };

        // Delete() refuses to remove a vehicle that still carries a pack, so a second vehicle would load
        // the same slot doodads and packs from the database
        await Assert.That(() => slaveManager.Create(owner, skillData)).ThrowsNothing();
        await Assert.That(world.GetAllSlaves()).HasSingleItem();
        await Assert.That(slaveManager.GetActiveSlaveByOwnerObjId(owner.ObjId)).IsSameReferenceAs(loadedVehicle);
    }
}
