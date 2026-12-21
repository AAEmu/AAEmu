using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using AAEmu.Commons.Network.Core;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using ArenaGame = AAEmu.Game.Models.Game.InstantGame.InstantGame;

namespace AAEmu.UnitTests.Game.Models.Game.InstantGame;

public sealed class InstantGameTests
{
    private const uint ZoneKey = 302;
    private const uint InstanceId = 150;

    private sealed class FakeSession : ISession
    {
        public List<byte[]> Sent { get; } = [];
        public IPAddress Ip => IPAddress.Loopback;
        public uint SessionId => 1;
        public Socket Socket => null;
        public void SendPacket(byte[] packet) { lock (Sent) { Sent.Add(packet); } }
        public void AddAttribute(string name, object attribute) { }
        public object GetAttribute(string name) => null;
        public void ClearAttribute(string name) { }
        public void Close() { }
    }

    private sealed class Arena
    {
        public ArenaGame Game { get; init; }
        public Character Player1 { get; init; }
        public Character Player2 { get; init; }
        public FakeSession Session1 { get; init; }
        public InstantGameTeamResult Corps1Result { get; init; }
        public InstantGameTeamResult Corps2Result { get; init; }

        // Packets of one opcode that player 1 received, without the 2-byte size, 4-byte header and 2-byte opcode
        public List<byte[]> Received(ushort opcode)
        {
            lock (Session1.Sent)
            {
                return Session1.Sent
                    .Where(p => p.Length >= 8 && BitConverter.ToUInt16(p, 6) == opcode)
                    .Select(p => p[8..])
                    .ToList();
            }
        }
    }

    private static void SetField(object target, string name, object value)
    {
        var field = typeof(ArenaGame).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new MissingFieldException(nameof(ArenaGame), name);
        field.SetValue(target, value);
    }

    private static Character CreatePlayer(uint id, string name, FakeSession session)
    {
        return new Character(new UnitCustomModelParams())
        {
            Id = id,
            Name = name,
            Connection = new GameConnection(session),
        };
    }

    /// <summary>
    /// A 1v1 game that is already playing (both players entered), without creating a world instance.
    /// </summary>
    private static Arena CreateArena(int victoryScore, uint battlefieldId = (uint)InstantGameType.Gladiator)
    {
        var ruleSet = new GameRuleSet
        {
            Id = 28,
            BattlefieldId = battlefieldId,
            CorpsSize = 1,
            Corps1FactionId = 159,
            Corps2FactionId = 160,
            TimeEnding = 1,
            TimePlaying = 10,
            VictoryScore = victoryScore,
        };
        var battlefield = new Battlefield
        {
            Id = battlefieldId,
            ZoneKey = ZoneKey,
            RuleSet = ruleSet,
            Spawns = new BattlefieldSpawns
            {
                BattlefieldId = battlefieldId,
                Corps1Spawn = new Point(10, 10, 10),
                Corps2Spawn = new Point(20, 20, 10),
            },
        };

        var game = (ArenaGame)RuntimeHelpers.GetUninitializedObject(typeof(ArenaGame));
        var session1 = new FakeSession();
        var player1 = CreatePlayer(1, "One", session1);
        var player2 = CreatePlayer(2, "Two", new FakeSession());

        var corps1Result = new InstantGameTeamResult(VictoryState.Lose, ruleSet.Corps1FactionId);
        var corps2Result = new InstantGameTeamResult(VictoryState.Lose, ruleSet.Corps2FactionId);
        var member1 = new InstantGameTeamMember { Character = player1, Corps = corps1Result };
        var member2 = new InstantGameTeamMember { Character = player2, Corps = corps2Result };
        corps1Result.Members.Add(member1);
        corps2Result.Members.Add(member2);

        SetField(game, "_battlefield", battlefield);
        SetField(game, "_players", new List<Character> { player1, player2 });
        SetField(game, "_corps", new Dictionary<uint, List<Character>>
        {
            { ruleSet.Corps1FactionId, [player1] },
            { ruleSet.Corps2FactionId, [player2] },
        });
        SetField(game, "_characterCorps", new Dictionary<Character, InstantCorps>
        {
            { player1, InstantCorps.Corps1 },
            { player2, InstantCorps.Corps2 },
        });
        SetField(game, "_members", new Dictionary<Character, InstantGameTeamMember>
        {
            { player1, member1 },
            { player2, member2 },
        });
        SetField(game, "_corps1Result", corps1Result);
        SetField(game, "_corps2Result", corps2Result);
        SetField(game, "_zoneInstanceId", new ZoneInstanceId(ZoneKey, InstanceId));
        SetField(game, "_endGameTokenSource", new CancellationTokenSource());

        return new Arena
        {
            Game = game,
            Player1 = player1,
            Player2 = player2,
            Session1 = session1,
            Corps1Result = corps1Result,
            Corps2Result = corps2Result,
        };
    }

    private static void Kill(Arena arena, Character killer, Character victim)
    {
        arena.Game.OnKill(victim, new OnKillArgs { Killer = killer, Victim = victim });
    }

    private static async Task<bool> WaitFor(Func<bool> condition, int timeoutMs = 3000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < until)
        {
            if (condition())
                return true;
            await Task.Delay(25);
        }

        return condition();
    }

    [Test]
    public async Task OnKill_VictoryScoreZero_DoesNotEndMatch()
    {
        // Drill Camp (rule set 22) has victory_score 0
        var arena = CreateArena(victoryScore: 0, battlefieldId: (uint)InstantGameType.DrillCamp);

        Kill(arena, arena.Player1, arena.Player2);
        await Task.Delay(200);

        await Assert.That(arena.Received(SCOffsets.SCInstantGameEndPacket).Count).IsEqualTo(0);
        await Assert.That(arena.Corps1Result.State).IsEqualTo(VictoryState.Lose);
        await Assert.That(arena.Corps1Result.Score).IsEqualTo(30);
    }

    [Test]
    public async Task EndGame_TimeOutWithHigherScore_HigherCorpsWins()
    {
        var arena = CreateArena(victoryScore: 60);
        arena.Corps2Result.Members[0].Score = 30;

        // Time-out: no corps has won by score
        _ = arena.Game.EndGame();

        await Assert.That(await WaitFor(() => arena.Received(SCOffsets.SCInstantGameEndPacket).Count == 1)).IsTrue();
        var end = arena.Received(SCOffsets.SCInstantGameEndPacket)[0];
        await Assert.That((BattlefieldEndingReason)end[8]).IsEqualTo(BattlefieldEndingReason.TimeoverCompareScore);
        await Assert.That(arena.Corps2Result.State).IsEqualTo(VictoryState.Win);
        await Assert.That(arena.Corps1Result.State).IsEqualTo(VictoryState.Lose);
    }

    [Test]
    public async Task EndGame_TimeOutWithEqualScore_IsDraw()
    {
        var arena = CreateArena(victoryScore: 60);

        _ = arena.Game.EndGame();

        await Assert.That(await WaitFor(() => arena.Received(SCOffsets.SCInstantGameEndPacket).Count == 1)).IsTrue();
        var end = arena.Received(SCOffsets.SCInstantGameEndPacket)[0];
        await Assert.That((BattlefieldEndingReason)end[8]).IsEqualTo(BattlefieldEndingReason.TimeoverDraw);
        await Assert.That(arena.Corps1Result.State).IsEqualTo(VictoryState.Draw);
        await Assert.That(arena.Corps2Result.State).IsEqualTo(VictoryState.Draw);
    }
}
