using AAEmu.Game.Services.ConsoleCommands;

namespace AAEmu.UnitTests.Game.Services.ConsoleCommands;

public class ConsoleCommandProcessorTests
{
    private sealed class Harness
    {
        public List<string> OnlineCharacters { get; } = ["Alice", "Bob"];
        public List<(string Character, string Command)> ExecutedCommands { get; } = [];
        public List<string> Messages { get; } = [];
        public bool Handled { get; set; } = true;
        public List<string> ExecutedServerCommands { get; } = [];
        public bool ServerHandled { get; set; }
        public List<string> ServerMessages { get; } = [];
        public ConsoleCommandProcessor Processor { get; }

        public Harness()
        {
            Processor = new ConsoleCommandProcessor(
                () => OnlineCharacters,
                name => OnlineCharacters.FirstOrDefault(character =>
                    string.Equals(character, name, StringComparison.OrdinalIgnoreCase)),
                (character, command) =>
                {
                    ExecutedCommands.Add((character, command));
                    return new ConsoleCommandExecutionResult(Handled, Messages.ToList());
                },
                command =>
                {
                    ExecutedServerCommands.Add(command);
                    return new ConsoleCommandExecutionResult(ServerHandled, ServerMessages.ToList());
                });
        }
    }

    [Test]
    public async Task Process_EmptyLine_ReturnsEmpty()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("   ");

        await Assert.That(result).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Process_Help_ReturnsConsoleCommandHelp()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("@help");

        await Assert.That(result.Contains("@players")).IsTrue();
        await Assert.That(result.Contains("@use <character>")).IsTrue();
        await Assert.That(result.Contains("@run <character> <command>")).IsTrue();
    }

    [Test]
    public async Task Process_Players_ListsOnlineCharacters()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("@players");

        await Assert.That(result.Contains("Online characters (2)")).IsTrue();
        await Assert.That(result.Contains("Alice")).IsTrue();
        await Assert.That(result.Contains("Bob")).IsTrue();
    }

    [Test]
    public async Task Process_PlayersWithNoOnlineCharacters_ReportsEmpty()
    {
        var harness = new Harness();
        harness.OnlineCharacters.Clear();

        var result = harness.Processor.Process("@players");

        await Assert.That(result).IsEqualTo("No characters are online.");
    }

    [Test]
    public async Task Process_Use_SelectsCanonicalCharacterName()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("@use alice");

        await Assert.That(harness.Processor.SelectedCharacter).IsEqualTo("Alice");
        await Assert.That(result.Contains("Using character 'Alice'")).IsTrue();
    }

    [Test]
    public async Task Process_UseOfflineCharacter_DoesNotChangeSelection()
    {
        var harness = new Harness();
        harness.Processor.Process("@use Alice");

        var result = harness.Processor.Process("@use Ghost");

        await Assert.That(harness.Processor.SelectedCharacter).IsEqualTo("Alice");
        await Assert.That(result.Contains("not online")).IsTrue();
    }

    [Test]
    public async Task Process_CommandWithoutSelectedCharacter_ReturnsHint()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("online");

        await Assert.That(result.Contains("No character selected")).IsTrue();
        await Assert.That(harness.ExecutedCommands.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Process_CommandAfterSelecting_ExecutesAsSelectedCharacter()
    {
        var harness = new Harness();
        harness.Messages.Add("2 players online.");
        harness.Processor.Process("@use Alice");

        var result = harness.Processor.Process("/online *");

        await Assert.That(harness.ExecutedCommands.Count).IsEqualTo(1);
        await Assert.That(harness.ExecutedCommands[0].Character).IsEqualTo("Alice");
        await Assert.That(harness.ExecutedCommands[0].Command).IsEqualTo("online *");
        await Assert.That(result).IsEqualTo("2 players online.");
    }

    [Test]
    public async Task Process_Run_ExecutesAsTargetWithoutChangingSelection()
    {
        var harness = new Harness();
        harness.Processor.Process("@use Alice");

        var result = harness.Processor.Process("@run Bob kick someone 1 reason");

        await Assert.That(harness.Processor.SelectedCharacter).IsEqualTo("Alice");
        await Assert.That(harness.ExecutedCommands.Count).IsEqualTo(1);
        await Assert.That(harness.ExecutedCommands[0].Character).IsEqualTo("Bob");
        await Assert.That(harness.ExecutedCommands[0].Command).IsEqualTo("kick someone 1 reason");
        await Assert.That(result).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Process_RunWithUnknownCharacter_ReturnsError()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("@run Ghost online");

        await Assert.That(result.Contains("not online")).IsTrue();
        await Assert.That(harness.ExecutedCommands.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Process_UnknownGmCommand_ReturnsUnknownCommandMessage()
    {
        var harness = new Harness();
        harness.Handled = false;
        harness.Processor.Process("@use Alice");

        var result = harness.Processor.Process("not_a_command");

        await Assert.That(result.Contains("Unknown command 'not_a_command'")).IsTrue();
    }

    [Test]
    public async Task Process_UnknownConsoleCommand_ReturnsHelpHint()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("@nope");

        await Assert.That(result.Contains("Unknown console command '@nope'")).IsTrue();
        await Assert.That(result.Contains("@help")).IsTrue();
    }

    [Test]
    public async Task Process_SelectedAndUnuse_TracksSelection()
    {
        var harness = new Harness();
        harness.Processor.Process("@use Alice");

        var selected = harness.Processor.Process("@selected");
        var cleared = harness.Processor.Process("@unuse");

        await Assert.That(selected).IsEqualTo("Selected character: Alice");
        await Assert.That(cleared.Contains("Cleared")).IsTrue();
        await Assert.That(harness.Processor.SelectedCharacter).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Process_ServerCommandWithoutSelectedCharacter_Executes()
    {
        var harness = new Harness { ServerHandled = true };
        harness.ServerMessages.Add("Configuration reloaded");

        var result = harness.Processor.Process("@server reloadconfig");

        await Assert.That(harness.ExecutedServerCommands.Count).IsEqualTo(1);
        await Assert.That(harness.ExecutedServerCommands[0]).IsEqualTo("reloadconfig");
        await Assert.That(result).IsEqualTo("Configuration reloaded");
        await Assert.That(harness.Processor.SelectedCharacter).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Process_NoSelectedCharacter_RunsServerCommandDirectly()
    {
        var harness = new Harness { ServerHandled = true };
        harness.ServerMessages.Add("Saved");

        var result = harness.Processor.Process("/scripts save");

        await Assert.That(harness.ExecutedServerCommands.Count).IsEqualTo(1);
        await Assert.That(harness.ExecutedServerCommands[0]).IsEqualTo("scripts save");
        await Assert.That(result).IsEqualTo("Saved");
    }

    [Test]
    public async Task Process_ServerCommandWithUnknownCommand_ReturnsUnknownMessage()
    {
        var harness = new Harness();

        var result = harness.Processor.Process("@server nope");

        await Assert.That(result.Contains("Unknown command 'nope'")).IsTrue();
    }
}
