using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.World.Transform;

namespace AAEmu.UnitTests.Game.Models.Game.Items;

public class TreasureMapTests
{
    private static DoodadSpawner CreateChestSpawner(float x, float y)
    {
        return new DoodadSpawner { Position = new WorldSpawnPosition { X = x, Y = y } };
    }

    [Test]
    public async Task HasMapPosition_NoCoordinates_ReturnsFalse()
    {
        var map = new TreasureMap();

        await Assert.That(map.HasMapPosition).IsFalse();
    }

    [Test]
    public async Task HasMapPosition_WithCoordinates_ReturnsTrue()
    {
        var map = new TreasureMap { MapPositionX = 12000.5, MapPositionY = 15000.25 };

        await Assert.That(map.HasMapPosition).IsTrue();
    }

    [Test]
    public async Task SetRandomMapPositionIfMissing_NoCoordinates_SetsChestPosition()
    {
        var map = new TreasureMap { IsDirty = false };

        var result = map.SetRandomMapPositionIfMissing([CreateChestSpawner(12000.5f, 15000.25f)]);

        await Assert.That(result).IsTrue();
        await Assert.That(map.MapPositionX).IsEqualTo(12000.5);
        await Assert.That(map.MapPositionY).IsEqualTo(15000.25);
        await Assert.That(map.HasMapPosition).IsTrue();
        await Assert.That(map.IsDirty).IsTrue();
    }

    [Test]
    public async Task SetRandomMapPositionIfMissing_NoCoordinates_KeepsGrade()
    {
        var map = new TreasureMap { Grade = (byte)ItemGrade.Arcane };

        map.SetRandomMapPositionIfMissing([CreateChestSpawner(12000.5f, 15000.25f)]);

        await Assert.That(map.Grade).IsEqualTo((byte)ItemGrade.Arcane);
    }

    [Test]
    public async Task SetRandomMapPositionIfMissing_HasCoordinates_KeepsPosition()
    {
        var map = new TreasureMap { MapPositionX = 100, MapPositionY = 200, IsDirty = false };

        var result = map.SetRandomMapPositionIfMissing([CreateChestSpawner(12000.5f, 15000.25f)]);

        await Assert.That(result).IsFalse();
        await Assert.That(map.MapPositionX).IsEqualTo(100.0);
        await Assert.That(map.MapPositionY).IsEqualTo(200.0);
        await Assert.That(map.IsDirty).IsFalse();
    }

    [Test]
    public async Task SetRandomMapPositionIfMissing_NoChests_ReturnsFalse()
    {
        var map = new TreasureMap();

        await Assert.That(map.SetRandomMapPositionIfMissing([])).IsFalse();
        await Assert.That(map.SetRandomMapPositionIfMissing(null)).IsFalse();
        await Assert.That(map.HasMapPosition).IsFalse();
    }
}
