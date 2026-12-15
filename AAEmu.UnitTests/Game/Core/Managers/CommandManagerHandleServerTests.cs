using System.Drawing;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Chat;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.UnitTests.Game.Core.Managers;

public class CommandManagerHandleServerTests
{
    private sealed class TestMessageOutput : IMessageOutput
    {
        public List<string> Received { get; } = [];
        public List<string> Errors { get; } = [];
        public IEnumerable<string> Messages => Received;
        public IEnumerable<string> ErrorMessages => Errors;

        public void SendMessage(string message) => Received.Add(message);

        public void SendMessage(ChatType chatType, string message, Color? color = null) => Received.Add(message);

        public void SendMessage(ICharacter target, string message) => Received.Add($"{target.Name}: {message}");

        public void SendErrorMessage(ErrorMessageType messageType, uint type, bool isNotify) => Errors.Add(messageType.ToString());
    }

    private sealed class FakeServerCommand : ICommand, IServerCommand
    {
        public string[] CommandNames { get; set; } = [];
        public int Calls { get; private set; }
        public string[] LastArgs { get; private set; } = [];

        public void Execute(Character character, string[] args, IMessageOutput messageOutput)
            => throw new InvalidOperationException("Server command should not use the character overload.");

        public void Execute(string[] args, IMessageOutput messageOutput)
        {
            Calls++;
            LastArgs = args;
            messageOutput.SendMessage("server:" + string.Join("|", args));
        }

        public string GetCommandLineHelp() => string.Empty;
        public string GetCommandHelpText() => string.Empty;
    }

    private sealed class FakeCharacterCommand : ICommand
    {
        public string[] CommandNames { get; set; } = [];
        public int Calls { get; private set; }

        public void Execute(Character character, string[] args, IMessageOutput messageOutput)
        {
            Calls++;
        }

        public string GetCommandLineHelp() => string.Empty;
        public string GetCommandHelpText() => string.Empty;
    }

    private static CommandManager CreateManager(params ICommand[] commands)
    {
        var manager = new CommandManager();
        foreach (var command in commands)
            manager.Register(command.CommandNames, command);
        return manager;
    }

    [Test]
    public async Task HandleServer_ServerCommand_RunsServerExecuteWithParsedArgs()
    {
        var command = new FakeServerCommand { CommandNames = ["testserver"] };
        var manager = CreateManager(command);
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("testserver one \"two three\"", output);

        await Assert.That(handled).IsTrue();
        await Assert.That(command.Calls).IsEqualTo(1);
        await Assert.That(command.LastArgs.Length).IsEqualTo(2);
        await Assert.That(command.LastArgs[0]).IsEqualTo("one");
        await Assert.That(command.LastArgs[1]).IsEqualTo("two three");
        await Assert.That(output.Received.Count).IsEqualTo(1);
        await Assert.That(output.Received[0]).IsEqualTo("server:one|two three");
    }

    [Test]
    public async Task HandleServer_Alias_RunsServerCommand()
    {
        var command = new FakeServerCommand { CommandNames = ["testserver", "ts"] };
        var manager = CreateManager(command);
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("ts hello", output);

        await Assert.That(handled).IsTrue();
        await Assert.That(command.Calls).IsEqualTo(1);
        await Assert.That(command.LastArgs[0]).IsEqualTo("hello");
    }

    [Test]
    public async Task HandleServer_CharacterOnlyCommand_ReportsRequiredCharacter()
    {
        var command = new FakeCharacterCommand { CommandNames = ["needchar"] };
        var manager = CreateManager(command);
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("needchar", output);

        await Assert.That(handled).IsTrue();
        await Assert.That(command.Calls).IsEqualTo(0);
        await Assert.That(output.Received.Count).IsEqualTo(1);
        await Assert.That(output.Received[0].Contains("needs a target character")).IsTrue();
    }

    [Test]
    public async Task HandleServer_UnknownCommand_ReturnsFalse()
    {
        var manager = CreateManager(new FakeServerCommand { CommandNames = ["known"] });
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("missing", output);

        await Assert.That(handled).IsFalse();
        await Assert.That(output.Received.Count).IsEqualTo(0);
    }

    [Test]
    public async Task HandleServer_NoCommandsLoaded_ReportsCompileRecoveryHint()
    {
        var manager = CreateManager();
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("online", output);

        await Assert.That(handled).IsFalse();
        await Assert.That(output.Received.Count).IsEqualTo(1);
        await Assert.That(output.Received[0].Contains("No commands have been loaded")).IsTrue();
        await Assert.That(output.Received[0].Contains("scripts reload force")).IsTrue();
    }

    [Test]
    public async Task HandleServer_NoCommandsLoaded_ScriptsReloadWithoutForce_StaysInErrorPath()
    {
        var manager = CreateManager();
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("scripts reload", output);

        await Assert.That(handled).IsFalse();
        await Assert.That(output.Received.Count).IsEqualTo(1);
        await Assert.That(output.Received[0].Contains("scripts reload force")).IsTrue();
    }

    [Test]
    public async Task HandleServer_EmptyInput_ReturnsFalse()
    {
        var manager = CreateManager();
        var output = new TestMessageOutput();

        var handled = manager.HandleServer("   ", output);

        await Assert.That(handled).IsFalse();
    }
}
