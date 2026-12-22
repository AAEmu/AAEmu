using System.Reflection;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public class MateManagerCleanupTests
{
    [Test]
    public async Task RemoveAndDespawnAllActiveOwnedMates_OwnerObjIdDiffersFromCharacterId_ClearsOwnEntryOnly()
    {
        var singleton = typeof(Singleton<WorldManager>).GetField("s_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
        var previousWorldManager = singleton.GetValue(null);
        var worldManager = new WorldManager(null, null, null, null, null);
        singleton.SetValue(null, worldManager);
        try
        {
            await VerifyBulkDespawn();
        }
        finally
        {
            singleton.SetValue(null, previousWorldManager);
        }
    }

    private static async Task VerifyBulkDespawn()
    {
        var objectIds = ObjectIdManager.Instance;
        var tlIds = TlIdManager.Instance;
        objectIds.Initialize();
        tlIds.Initialize();

        var world = new WorldInstance(new WorldTemplate(), 1, true, uint.MaxValue);
        GC.SuppressFinalize(world);
        var owner = new CharacterMock { Id = 11, ObjId = 512 };
        var otherOwner = new CharacterMock { Id = 512, ObjId = 513 };

        var original = new Mate
        {
            OwnerId = owner.Id,
            OwnerObjId = owner.ObjId,
            ObjId = objectIds.GetNextId(),
            TlId = (ushort)tlIds.GetNextId(),
            ParentWorld = world
        };
        var unrelated = new Mate
        {
            OwnerId = otherOwner.Id,
            OwnerObjId = otherOwner.ObjId,
            ObjId = objectIds.GetNextId(),
            TlId = (ushort)tlIds.GetNextId(),
            ParentWorld = world
        };

        var manager = new MateManager(world);
        var item = new Item(1);
        manager.AddActiveMateAndSpawn(owner, original, item);
        manager.AddActiveMateAndSpawn(otherOwner, unrelated, item);

        manager.RemoveAndDespawnAllActiveOwnedMates(owner);

        await Assert.That(world.GetUnit(original.ObjId)).IsNull();
        await Assert.That(manager.GetActiveMates(owner.Id)).IsEmpty();
        await Assert.That(manager.GetActiveMateByTlId(original.TlId)).IsNull();
        await Assert.That(manager.GetActiveMateByTlId(unrelated.TlId)).IsSameReferenceAs(unrelated);

        var reusedTlId = tlIds.GetNextId();
        try
        {
            await Assert.That(reusedTlId).IsEqualTo((uint)original.TlId);
            manager.RemoveAndDespawnAllActiveOwnedMates(owner);
            var nextTlId = tlIds.GetNextId();
            try
            {
                await Assert.That(nextTlId).IsNotEqualTo(reusedTlId);
            }
            finally
            {
                tlIds.ReleaseId(nextTlId);
            }
        }
        finally
        {
            tlIds.ReleaseId(reusedTlId);
            manager.RemoveAndDespawnAllActiveOwnedMates(otherOwner);
        }
    }
}
