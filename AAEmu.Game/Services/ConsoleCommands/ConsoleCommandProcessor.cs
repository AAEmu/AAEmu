namespace AAEmu.Game.Services.ConsoleCommands;

public sealed record ConsoleCommandExecutionResult(bool Handled, IReadOnlyList<string> Messages);

public sealed class ConsoleCommandProcessor
{
    private readonly Func<IReadOnlyList<string>> _getOnlineCharacters;
    private readonly Func<string, string> _resolveCharacterName;
    private readonly Func<string, string, ConsoleCommandExecutionResult> _executeAsCharacter;
    private readonly Func<string, ConsoleCommandExecutionResult> _executeServerCommand;
    private string _selectedCharacter = string.Empty;

    public string SelectedCharacter => _selectedCharacter;

    public ConsoleCommandProcessor(
        Func<IReadOnlyList<string>> getOnlineCharacters,
        Func<string, string> resolveCharacterName,
        Func<string, string, ConsoleCommandExecutionResult> executeAsCharacter,
        Func<string, ConsoleCommandExecutionResult> executeServerCommand)
    {
        _getOnlineCharacters = getOnlineCharacters ?? throw new ArgumentNullException(nameof(getOnlineCharacters));
        _resolveCharacterName = resolveCharacterName ?? throw new ArgumentNullException(nameof(resolveCharacterName));
        _executeAsCharacter = executeAsCharacter ?? throw new ArgumentNullException(nameof(executeAsCharacter));
        _executeServerCommand = executeServerCommand ?? throw new ArgumentNullException(nameof(executeServerCommand));
    }

    public string Process(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return string.Empty;

        var text = line.Trim();
        if (text[0] == '@')
            return ProcessConsoleCommand(text[1..].Trim());

        return RunSelectedCharacterCommand(text);
    }

    private string ProcessConsoleCommand(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "Unknown console command. Type @help for available console commands.";

        var (command, rest) = SplitFirstToken(text);
        switch (command.ToLowerInvariant())
        {
            case "help":
            case "?":
                return GetHelpText();
            case "players":
            case "online":
                return FormatOnlineCharacters();
            case "selected":
            case "who":
                return string.IsNullOrEmpty(_selectedCharacter)
                    ? "No character selected."
                    : $"Selected character: {_selectedCharacter}";
            case "use":
            case "select":
                return SelectCharacter(rest);
            case "unuse":
            case "clear":
                _selectedCharacter = string.Empty;
                return "Cleared the selected character.";
            case "run":
            case "exec":
                return RunOnce(rest);
            case "server":
            case "servercmd":
                return RunServerCommand(rest);
            default:
                return $"Unknown console command '@{command}'. Type @help for available console commands.";
        }
    }

    private string SelectCharacter(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Usage: @use <character>";

        var resolved = _resolveCharacterName(name);
        if (string.IsNullOrEmpty(resolved))
            return $"Character '{name}' is not online. Use @players to list online characters.";

        _selectedCharacter = resolved;
        return $"Using character '{resolved}' for GM commands.";
    }

    private string RunOnce(string rest)
    {
        if (string.IsNullOrWhiteSpace(rest))
            return "Usage: @run <character> <command> [args]";

        var (name, commandLine) = SplitFirstToken(rest);
        return RunCommandAs(name, commandLine, "Usage: @run <character> <command> [args]");
    }

    private string RunSelectedCharacterCommand(string text)
    {
        if (string.IsNullOrEmpty(_selectedCharacter))
        {
            var normalized = NormalizeCommandLine(text);
            if (!string.IsNullOrEmpty(normalized))
            {
                var serverResult = _executeServerCommand(normalized);
                if (serverResult != null && (serverResult.Handled || serverResult.Messages.Count > 0))
                    return FormatResult(normalized, serverResult);
            }

            return "No character selected. Use @use <character> to select one, @run <character> <command>, or @server <command> for server commands.";
        }

        return RunCommandAs(_selectedCharacter, text, "No command entered.");
    }

    private string RunCommandAs(string characterName, string commandLine, string usage)
    {
        var normalizedCommand = NormalizeCommandLine(commandLine);
        if (string.IsNullOrEmpty(normalizedCommand))
            return usage;

        var resolved = _resolveCharacterName(characterName);
        if (string.IsNullOrEmpty(resolved))
            return $"Character '{characterName}' is not online. Use @players to list online characters.";

        return FormatResult(normalizedCommand, _executeAsCharacter(resolved, normalizedCommand));
    }

    private string RunServerCommand(string rest)
    {
        var normalizedCommand = NormalizeCommandLine(rest);
        if (string.IsNullOrEmpty(normalizedCommand))
            return "Usage: @server <command> [args]";

        return FormatResult(normalizedCommand, _executeServerCommand(normalizedCommand));
    }

    private static string FormatResult(string commandLine, ConsoleCommandExecutionResult result)
    {
        if (result == null)
            return string.Empty;

        if (result.Messages.Count > 0)
            return string.Join(Environment.NewLine, result.Messages);

        if (result.Handled)
            return string.Empty;

        var command = SplitFirstToken(commandLine).Command;
        return $"Unknown command '{command}'. Type @help for available console commands.";
    }

    private static string NormalizeCommandLine(string text)
    {
        var result = text.Trim();
        if (result.StartsWith('/'))
            result = result[1..].TrimStart();
        return result;
    }

    private string FormatOnlineCharacters()
    {
        var names = _getOnlineCharacters();
        if (names == null || names.Count == 0)
            return "No characters are online.";

        return $"Online characters ({names.Count}): {string.Join(", ", names)}";
    }

    private static string GetHelpText()
    {
        return """
               Console commands:
                 @help                                  Show this help
                 @players                               List online characters
                 @selected                              Show the selected character
                 @use <character>                       Select the character used for GM commands
                 @unuse                                 Clear the selected character
                 @run <character> <command> [args]      Run a GM command once as <character>
                 @server <command> [args]               Run a server-level command without a character
                 <command> [args]                       Run as the selected character (leading / optional)
               When no character is selected, <command> is tried as a server command first.
               Character commands use the selected character's access level.
               """;
    }

    private static (string Command, string Arguments) SplitFirstToken(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
            return (string.Empty, string.Empty);

        var separatorIndex = trimmed.IndexOfAny([' ', '\t']);
        if (separatorIndex < 0)
            return (trimmed, string.Empty);

        return (trimmed[..separatorIndex], trimmed[(separatorIndex + 1)..].TrimStart());
    }
}
