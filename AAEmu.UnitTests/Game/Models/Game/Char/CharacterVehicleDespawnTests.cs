using System.Reflection;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Units;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Game.Char;

public class CharacterVehicleDespawnTests
{
    [Test]
    public async Task HandleDeferredVehicleDespawn_OfflineOwner_DropsCargoBeforeRemoval()
    {
        var character = new CharacterMock();
        var actions = new List<string>();
        var slave = new RecordingSlave(actions);

        character.HandleDeferredVehicleDespawn(slave, () => actions.Add("remove"));

        await Assert.That(slave.DropCalls).IsEqualTo(1);
        await Assert.That(string.Join(",", actions)).IsEqualTo("drop,remove");
    }

    [Test]
    public async Task HandleDeferredVehicleDespawn_OnlineOwner_KeepsCargo()
    {
        var character = new CharacterMock();
        SetIsOnline(character, true);
        var actions = new List<string>();
        var slave = new RecordingSlave(actions);

        character.HandleDeferredVehicleDespawn(slave, () => actions.Add("remove"));

        await Assert.That(slave.DropCalls).IsEqualTo(0);
        await Assert.That(string.Join(",", actions)).IsEqualTo("remove");
    }

    private static void SetIsOnline(Character character, bool value)
    {
        var property = typeof(Character).GetProperty(nameof(Character.IsOnline), BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMemberException(typeof(Character).FullName, nameof(Character.IsOnline));
        var backingField = property.DeclaringType?.GetField($"<{property.Name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? typeof(Character).GetField("<IsOnline>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(typeof(Character).FullName, "<IsOnline>k__BackingField");
        backingField.SetValue(character, value);
    }

    private sealed class RecordingSlave(List<string> actions) : Slave
    {
        public int DropCalls { get; private set; }

        public override bool DropCarriedTradePacks()
        {
            DropCalls++;
            actions.Add("drop");
            return true;
        }
    }
}
