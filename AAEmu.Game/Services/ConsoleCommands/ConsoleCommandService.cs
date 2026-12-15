using System.Text.RegularExpressions;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Utils.Scripts;
using Microsoft.Extensions.Hosting;
using NLog;

namespace AAEmu.Game.Services.ConsoleCommands;

public sealed class ConsoleCommandService : IHostedService
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();
    private static readonly Regex ColorCodeRegex = new(@"\|c[0-9A-Fa-f]{8}|\|r", RegexOptions.Compiled);

    private readonly ConsoleCommandProcessor _processor;
    private CancellationTokenSource _cancellationTokenSource;
    private Task _readTask;

    public ConsoleCommandService()
    {
        _processor = new ConsoleCommandProcessor(
            GetOnlineCharacterNames,
            ResolveCharacterName,
            ExecuteCommandAsCharacter,
            ExecuteServerCommand);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _readTask = Task.Run(() => ReadLoopAsync(_cancellationTokenSource.Token), CancellationToken.None);
        Logger.Info("Console command input enabled. Type @help for available console commands.");
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _cancellationTokenSource?.Cancel();
        var readTask = _readTask;
        _readTask = null;
        if (readTask != null)
        {
            try
            {
                // Wait for the input loop so a command that is already running finishes before shutdown continues.
                await readTask.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Logger.Warn("Timed out while waiting for the console command to finish.");
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Console input loop stopped with an error.");
            }
        }
        _cancellationTokenSource = null;
        Logger.Info("Console command input stopped.");
    }

    private async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            string line;
            try
            {
                line = await System.Console.In.ReadLineAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (IOException ex)
            {
                Logger.Warn(ex, "Console input is no longer available.");
                break;
            }

            if (line == null)
                break;

            try
            {
                var output = _processor.Process(line);
                if (!string.IsNullOrEmpty(output))
                {
                    System.Console.WriteLine(output);
                    await System.Console.Out.FlushAsync(cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Console command failed.");
                System.Console.WriteLine($"Console command failed: {ex.Message}");
            }
        }
    }

    private static List<string> GetOnlineCharacterNames()
    {
        return WorldManager.Instance.GetAllCharacters()
            .Select(character => character.Name)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string ResolveCharacterName(string name)
    {
        return WorldManager.Instance.GetCharacter(name)?.Name;
    }

    private static ConsoleCommandExecutionResult ExecuteCommandAsCharacter(string characterName, string commandLine)
    {
        var character = WorldManager.Instance.GetCharacter(characterName);
        if (character == null)
            return new ConsoleCommandExecutionResult(false, [$"Character '{characterName}' is no longer online."]);

        var handled = CommandManager.Instance.Handle(character, commandLine, out var messageOutput);
        return new ConsoleCommandExecutionResult(handled, CollectMessages(messageOutput));
    }

    private static ConsoleCommandExecutionResult ExecuteServerCommand(string commandLine)
    {
        var messageOutput = new ConsoleMessageOutput();
        var handled = CommandManager.Instance.HandleServer(commandLine, messageOutput);
        return new ConsoleCommandExecutionResult(handled, CollectMessages(messageOutput));
    }

    private static List<string> CollectMessages(IMessageOutput messageOutput)
    {
        return messageOutput.Messages
            .Concat(messageOutput.ErrorMessages)
            .Select(StripColorCodes)
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .ToList();
    }

    private static string StripColorCodes(string message)
    {
        return ColorCodeRegex.Replace(message, string.Empty);
    }
}
