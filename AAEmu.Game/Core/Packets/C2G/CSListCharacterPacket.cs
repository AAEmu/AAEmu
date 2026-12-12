using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSListCharacterPacket() : GamePacket(CSOffsets.CSListCharacterPacket, 1)
{
    public override void Read(PacketStream stream)
    {
        var size = stream.ReadInt32(); // TODO max size 4096
        var data = stream.ReadBytes(); // TODO or string?

        Connection.SendPacket(new SCGetSlotCountPacket(0));
        Connection.SendPacket(
            new SCAccountInfoPacket(
                (int)Connection.Payment.Method,
                Connection.Payment.Location,
                Connection.Payment.StartTime,
                Connection.Payment.EndTime
            )
        );

        // the client can ask for the list on its own logout countdown, before the server's
        // LeaveTask (same 10 s delay) has saved the character, and LoadAccount() then read the old row (Lv1 instead of Lv9).
        // Wait a short, bounded time for a pending leave to finish its save before reading the database.
        var pendingLeave = Connection.LeaveTask;
        if (pendingLeave != null)
        {
            try
            {
                pendingLeave.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
                // Leave was cancelled, nothing to wait for
            }
        }

        Connection.LoadAccount();

        var characters = Connection.Characters.Values.ToArray();

        //            foreach (var character in characters)
        //            {
        //                Connection.SendPacket(
        //                    new SCResponseUIDataPacket(character.Id, character.Name, "character_option", character.GetOption("character_option"))
        //                );
        //                Connection.SendPacket(
        //                    new SCResponseUIDataPacket(character.Id, character.Name, "key_binding", character.GetOption("key_binding"))
        //                );
        //            }

        Connection.SendPacket(new SCRaceCongestionPacket());

        if (characters.Length == 0)
            Connection.SendPacket(new SCCharacterListPacket(true, characters));
        else
            for (var i = 0; i < characters.Length; i += 2)
            {
                var last = characters.Length - i <= 2;
                var temp = new Character[last ? characters.Length - i : 2];
                Array.Copy(characters, i, temp, 0, temp.Length);
                Connection.SendPacket(new SCCharacterListPacket(last, temp));
            }

        var houses = Connection.Houses.Values.ToArray();
        foreach (var house in houses)
            Connection.SendPacket(new SCLoginCharInfoHouse(house.OwnerId, house));
    }
}
