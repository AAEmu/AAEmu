using System.Drawing;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Chat;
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

    [Test]
    [Arguments(30_000L, new[] { "-1" })]
    [Arguments(30_000L, new[] { "0", "0", "-1" })]
    // 214748g 36s 48c = int.MaxValue + 1 copper more than the current money
    [Arguments(0L, new[] { "214748", "36", "48" })]
    // Lowering the money by int.MaxValue + 2 copper
    [Arguments(2_147_483_649L, new[] { "0" })]
    public async Task Set_OutOfRange_IsRejectedAndLeavesMoneyUnchanged(long startMoney, string[] amount)
    {
        var character = new CharacterMock { Id = 1, Name = "Tester", Money = startMoney };
        var output = new RecordingMessageOutput();

        new GoldCmd().PreExecute(character, "gold", ["set", "self", .. amount], output);

        await Assert.That(character.Money).IsEqualTo(startMoney);
        await Assert.That(output.Messages.Any(m => m.Contains("Amount out of range"))).IsTrue();
    }

    [Test]
    // Raising the money by exactly int.MaxValue copper
    [Arguments(0L, new[] { "214748", "36", "47" }, 2_147_483_647L)]
    // Lowering the money by exactly int.MinValue copper
    [Arguments(2_147_483_648L, new[] { "0" }, 0L)]
    public async Task Set_DifferenceAtIntLimit_IsApplied(long startMoney, string[] amount, long expectedMoney)
    {
        var character = new CharacterMock { Id = 1, Name = "Tester", Money = startMoney };
        var output = new RecordingMessageOutput();

        new GoldCmd().PreExecute(character, "gold", ["set", "self", .. amount], output);

        await Assert.That(character.Money).IsEqualTo(expectedMoney);
        await Assert.That(output.Messages.Any(m => m.Contains("Amount out of range"))).IsFalse();
    }

    private sealed class RecordingMessageOutput : IMessageOutput
    {
        private readonly List<string> _messages = [];

        public IEnumerable<string> Messages => _messages;
        public IEnumerable<string> ErrorMessages => [];

        public void SendMessage(string message) => _messages.Add(message);
        public void SendMessage(ChatType chatType, string message, Color? color = null) => _messages.Add(message);
        public void SendMessage(ICharacter target, string message) => _messages.Add(message);
    }
}
