using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Containers;

namespace AAEmu.UnitTests.Utils;

[NotInParallel]
public sealed class ItemTestScopeTests
{
    [Test]
    public async Task Scope_GivesContainersIdsFromAFreshAllocator_AndRestoresTheOldOne()
    {
        var before = ContainerIdManager.Instance;
        ContainerIdManager scoped;
        ItemContainer container;

        using (new ItemTestScope())
        {
            scoped = ContainerIdManager.Instance;
            container = new ItemContainer(1, SlotType.Bank, true, null);
        }

        // 0x00010000 is the allocator's first id, so nothing was read from a database first
        await Assert.That(scoped).IsNotSameReferenceAs(before);
        await Assert.That(container.ContainerId).IsEqualTo(0x00010000ul);
        await Assert.That(ContainerIdManager.Instance).IsSameReferenceAs(before);
    }
}
