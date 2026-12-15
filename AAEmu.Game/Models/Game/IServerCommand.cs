using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Models.Game;

/// <summary>
/// A GM command that can also run from the server console without an online character.
/// </summary>
public interface IServerCommand
{
    void Execute(string[] args, IMessageOutput messageOutput);
}
