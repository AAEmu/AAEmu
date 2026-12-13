using AAEmu.Game.Scripts.Commands;
using AAEmu.Game.Utils.Scripts;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Utils.Scripts.SubCommands;

public class GoldSetSubCommandTests
{
    [Test]
    [Arguments(30_000L, new[] { "5" }, 50_000L)]
    [Arguments(30_000L, new[] { "1", "2", "3" }, 10_203L)]
    [Arguments(30_000L, new[] { "0" }, 0L)]
    [Arguments(0L, new[] { "7" }, 70_000L)]
    public async Task Set_ChangesMoneyToTheGivenTotal(long startMoney, string[] amount, long expectedMoney)
    {
        var character = new CharacterMock { Id = 1, Name = "Tester", Money = startMoney };
        var output = Mock.Of<IMessageOutput>();

        new GoldCmd().PreExecute(character, "gold", ["set", "self", .. amount], output.Object);

        await Assert.That(character.Money).IsEqualTo(expectedMoney);
    }

    [Test]
    public async Task Set_SameAmount_LeavesMoneyUnchanged()
    {
        var character = new CharacterMock { Id = 1, Name = "Tester", Money = 50_000 };
        var output = Mock.Of<IMessageOutput>();

        new GoldCmd().PreExecute(character, "gold", ["set", "self", "5"], output.Object);

        await Assert.That(character.Money).IsEqualTo(50_000L);
    }

    [Test]
    [Arguments("add", 130_000L)]
    [Arguments("remove", 30_000L)]
    public async Task AddAndRemove_ChangeMoneyByTheAmount(string action, long expectedMoney)
    {
        var character = new CharacterMock { Id = 1, Name = "Tester", Money = 80_000 };
        var output = Mock.Of<IMessageOutput>();

        new GoldCmd().PreExecute(character, "gold", [action, "self", "5"], output.Object);

        await Assert.That(character.Money).IsEqualTo(expectedMoney);
    }
}
