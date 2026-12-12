using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Funcs;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Models.Game.DoodadObj.Funcs;

public class DoodadFuncLootItemTests
{
    [Test]
    public async Task Use_MoneyLoot_DoubleIncrementsDueToAddMoney()
    {
        var character = new Character(new UnitCustomModelParams());
        var owner = new Doodad();
        var function = new DoodadFuncLootItem
        {
            ItemId = 500,
            CountMin = 1,
            CountMax = 2,
            Percent = 10000
        };

        function.Use(character, owner, 123, 4);

        await Assert.That(character.Money).IsEqualTo(2L);
        await Assert.That(owner.ToNextPhase).IsTrue();
    }

    [Test]
    public async Task Use_ChanceFails_SetsDoodadToNextPhaseWithoutGrantingLoot()
    {
        var character = new Character(new UnitCustomModelParams());
        var owner = new Doodad();
        var function = new DoodadFuncLootItem
        {
            ItemId = 500,
            CountMin = 1,
            CountMax = 2,
            Percent = -1
        };

        function.Use(character, owner, 123, 4);

        await Assert.That(owner.ToNextPhase).IsTrue();
        await Assert.That(character.Money).IsEqualTo(0L);
    }
}
