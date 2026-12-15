using System.Drawing;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Chat;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Services.ConsoleCommands;

/// <summary>
/// Collects command output for the server console without targeting an in-game character.
/// </summary>
public sealed class ConsoleMessageOutput : IMessageOutput
{
    private readonly List<string> _messages = [];
    private readonly List<string> _errorMessages = [];

    public IEnumerable<string> Messages => _messages;
    public IEnumerable<string> ErrorMessages => _errorMessages;

    public void SendMessage(string message)
    {
        _messages.Add(message);
    }

    public void SendMessage(ChatType chatType, string message, Color? color = null)
    {
        _messages.Add(message);
    }

    public void SendMessage(ICharacter target, string message)
    {
        _messages.Add($"Target: {target.Name} - {message}");
    }

    public void SendErrorMessage(ErrorMessageType messageType, uint type, bool isNotify)
    {
        _errorMessages.Add(messageType.ToString());
    }
}
