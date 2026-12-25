using System.Diagnostics;
using System.Reflection;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.AI.v2.Behaviors.Common;
using AAEmu.Game.Models.Game.AI.v2.Framework;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills.SkillControllers;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Models;
using AAEmu.Game.Physics.Navigation;
using Jitter2.LinearMath;

namespace AAEmu.UnitTests.Game.Physics.Navigation;

[NotInParallel]
public class NpcNavigationRegressionTests
{
    private sealed class CapturingNpc : Npc
    {
        public List<GamePacket> Packets { get; } = [];
        public override int MaxHp { get; set; }
        public override int MaxMp { get; set; }

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
            Packets.Add(packet);
        }
    }

    private sealed class CombatBehavior : ReturnStateBehavior
    {
        public void SetPreviousRange(float range)
        {
            _maxWeaponRange = range;
        }
    }

    private sealed class ReturnAi : NpcAi
    {
        public bool ReturnedToIdle { get; private set; }
        public int ReturnCount { get; private set; }

        public override void GoToReturn()
        {
            ReturnCount++;
        }

        protected override void Build()
        {
        }

        public override void GoToIdle()
        {
            ReturnedToIdle = true;
        }
    }

    [Test]
    [Arguments(6f)]
    [Arguments(100f)]
    public async Task CompleteReturn_DistantOrObstructedHome_TeleportsBeforeGoingIdle(float separation)
    {
        var npc = new CapturingNpc
        {
            DisabledSetPosition = true
        };
        var ai = new ReturnAi
        {
            Owner = npc,
            IdlePosition = new JVector(0, 0, 10)
        };
        npc.Ai = ai;
        npc.Transform.Local.SetPosition(separation, 0, 10);
        npc.Navigation.Blocked(42, Stopwatch.GetTimestamp());
        var behavior = new ReturnStateBehavior
        {
            Ai = ai
        };
        behavior.CompleteReturn();
        await Assert.That(npc.Transform.Local.Position).IsEqualTo(ai.IdlePosition);
        await Assert.That(ai.ReturnedToIdle).IsTrue();
        await Assert.That(npc.Navigation.IsImmune(42)).IsFalse();
        await Assert.That(npc.Packets.OfType<SCOneUnitMovementPacket>().Any()).IsTrue();
    }

    [Test]
    [Arguments(41f)]
    [Arguments(49f)]
    public async Task TryChase_ImmuneVictimLeavesLocalRange_ClearsImmunityBeforeLegacyChase(float separation)
    {
        var configuration = AppConfiguration.Instance.NpcNavigation;
        var enabled = configuration.Enabled;
        try
        {
            configuration.Enabled = true;
            NpcNavigation.Initialize();
            var world = new WorldInstance(new WorldTemplate { Name = "regression" }, 0, true, uint.MaxValue);
            var npc = new CapturingNpc
            {
                ParentWorld = world
            };
            var victim = new CapturingNpc
            {
                ObjId = 42,
                ParentWorld = world
            };
            npc.CurrentTarget = victim;
            npc.Transform.Local.SetPosition(100, 100, 10);
            victim.Transform.Local.SetPosition(100 + separation, 100, 10);
            npc.Navigation.Blocked(victim.ObjId, Stopwatch.GetTimestamp());
            await Assert.That(NpcNavigation.Enabled).IsTrue();
            await Assert.That(npc.Navigation.IsImmune(victim.ObjId)).IsTrue();
            var handled = NpcNavigation.TryChase(npc, victim, 0.54f, 4, 3);
            await Assert.That(handled).IsFalse();
            await Assert.That(npc.Navigation.IsImmune(victim.ObjId)).IsFalse();
            await Assert.That(npc.Navigation.Blocked(victim.ObjId, Stopwatch.GetTimestamp())).IsFalse();
        }
        finally
        {
            configuration.Enabled = enabled;
        }
    }
    private sealed class RunningController : SkillController
    {
        public RunningController()
        {
            State = SCState.Running;
        }
    }

    [Test]
    [Arguments("Knockdown")]
    [Arguments("Fastened")]
    [Arguments("Root")]
    [Arguments("Stun")]
    [Arguments("Sleep")]
    [Arguments("Dead")]
    [Arguments("Displaced")]
    [Arguments("Controller")]
    [Arguments("Snare")]
    [Arguments("Shackle")]
    public async Task MoveInRange_MovementRestricted_ClearsExpiredObstructionImmunity(string restriction)
    {
        var singleton = typeof(Singleton<SkillManager>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = singleton.GetValue(null);
        try
        {
            var manager = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
            var shackle = (uint)SkillConstants.Shackle;
            var snare = (uint)SkillConstants.Snare;
            var tags = new Dictionary<uint, List<uint>>
            {
                [shackle] = restriction == "Shackle" ? [123u] : [],
                [snare] = restriction == "Snare" ? [123u] : []
            };
            typeof(SkillManager).GetField("_taggedBuffs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager, tags);
            typeof(SkillManager).GetField("_buffTags", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager,
                new Dictionary<uint, List<uint>> { [123] = [] });
            singleton.SetValue(null, manager);

            var npc = new CapturingNpc { Hp = restriction == "Dead" ? 0 : 100 };
            var victim = new CapturingNpc { ObjId = 42, Hp = 100 };
            var ai = new ReturnAi { Owner = npc };
            npc.Ai = ai;
            npc.CurrentTarget = victim;
            if (restriction == "Displaced")
            {
                npc.DisplacedUntil = DateTime.UtcNow.AddMinutes(1);
            }
            if (restriction == "Controller")
            {
                npc.ActiveSkillController = new RunningController();
            }
            var template = new BuffTemplate
            {
                Id = 123,
                Knockdown = restriction == "Knockdown",
                Fastened = restriction == "Fastened",
                Root = restriction == "Root",
                Stun = restriction == "Stun",
                Sleep = restriction == "Sleep"
            };
            var effects = (List<Buff>)typeof(Buffs).GetField("_effects", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(npc.Buffs)!;
            effects.Add(new Buff(npc, npc, null, template, null, DateTime.UtcNow));
            npc.Navigation.Blocked(victim.ObjId, Stopwatch.GetTimestamp() - 6 * Stopwatch.Frequency);
            await Assert.That(npc.Navigation.IsImmune(victim.ObjId)).IsTrue();

            new ReturnStateBehavior { Ai = ai }.MoveInRange(victim, TimeSpan.FromMilliseconds(100));

            await Assert.That(npc.Navigation.IsImmune(victim.ObjId)).IsFalse();
            await Assert.That(npc.Navigation.Blocked(victim.ObjId, Stopwatch.GetTimestamp())).IsFalse();
        }
        finally
        {
            singleton.SetValue(null, previous);
        }
    }

    [Test]
    public async Task ApplyChaseResult_RepeatedPendingSearches_ResetsAtFiveSecondDeadline()
    {
        var npc = new CapturingNpc { Hp = 50, MaxHp = 1000, Mp = 20, MaxMp = 500 };
        var ai = new ReturnAi { Owner = npc };
        npc.Ai = ai;
        var started = Stopwatch.GetTimestamp();
        npc.Navigation.Blocked(42, started);

        for (var second = 1; second <= 5; second++)
        {
            var nextTargetPosition = new JVector(second, 0, 10);
            NpcNavigation.ApplyChaseResult(npc, 42, NavigationResult.Pending,
                npc.Transform.World.Position, nextTargetPosition, 0.54f, 4,
                started + second * Stopwatch.Frequency);
            if (second < 5)
            {
                await Assert.That(npc.Navigation.IsImmune(42)).IsTrue();
                await Assert.That(ai.ReturnCount).IsEqualTo(0);
            }
        }

        await Assert.That(ai.ReturnCount).IsEqualTo(1);
        await Assert.That(npc.Navigation.IsImmune(42)).IsFalse();
        await Assert.That(npc.Hp).IsEqualTo(npc.MaxHp);
        await Assert.That(npc.Mp).IsEqualTo(npc.MaxMp);
        await Assert.That(npc.Packets.OfType<SCUnitPointsPacket>().Any()).IsTrue();
        NpcNavigation.ApplyChaseResult(npc, 42, NavigationResult.Pending,
            default, default, 0.54f, 4, started + 6 * Stopwatch.Frequency);
        await Assert.That(ai.ReturnCount).IsEqualTo(1);
    }

    [Test]
    public async Task ApplyChaseResult_PendingWithoutConfirmedObstruction_DoesNotGrantImmunity()
    {
        var npc = new CapturingNpc { Hp = 50, MaxHp = 1000 };
        var ai = new ReturnAi { Owner = npc };
        npc.Ai = ai;

        NpcNavigation.ApplyChaseResult(npc, 42, NavigationResult.Pending,
            default, default, 0.54f, 4, Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency);

        await Assert.That(npc.Navigation.IsImmune(42)).IsFalse();
        await Assert.That(ai.ReturnCount).IsEqualTo(0);
        await Assert.That(npc.Hp).IsEqualTo(50);
    }

    [Test]
    [Arguments(NavigationResult.Arrived)]
    [Arguments(NavigationResult.Unavailable)]
    public async Task ApplyChaseResult_ProtectionClearedAtDeadline_DoesNotResetCombat(NavigationResult result)
    {
        var npc = new CapturingNpc { Hp = 50, MaxHp = 1000 };
        var ai = new ReturnAi { Owner = npc };
        npc.Ai = ai;
        var started = Stopwatch.GetTimestamp();
        npc.Navigation.Blocked(42, started);

        NpcNavigation.ApplyChaseResult(npc, 42, result,
            default, default, 0.54f, 4, started + 5 * Stopwatch.Frequency);

        await Assert.That(npc.Navigation.IsImmune(42)).IsFalse();
        await Assert.That(ai.ReturnCount).IsEqualTo(0);
        await Assert.That(npc.Hp).IsEqualTo(50);
    }

    [Test]
    [Arguments(-50, 0, 3.0)]
    [Arguments(50, 0, 9.0)]
    [Arguments(0, -300, 4.2)]
    [Arguments(-50, -200, 2.4)]
    [Arguments(50, -200, 7.2)]
    [Arguments(0, 0, 6.0)]
    public async Task GetRealMovementSpeed_NavigationEnabled_AppliesFlatAndPercentModifiers(int percent, int flat, double expected)
    {
        var configuration = AppConfiguration.Instance.NpcNavigation;
        var enabled = configuration.Enabled;
        try
        {
            configuration.Enabled = true;
            NpcNavigation.Initialize();
            var npc = new CapturingNpc();
            npc.AddBonus(1, new Bonus
            {
                Template = new BonusTemplate { Attribute = UnitAttribute.MoveSpeedMul, ModifierType = UnitModifierType.Value },
                Value = flat
            });
            npc.AddBonus(2, new Bonus
            {
                Template = new BonusTemplate { Attribute = UnitAttribute.MoveSpeedMul, ModifierType = UnitModifierType.Percent },
                Value = percent
            });
            var ai = new ReturnAi { Owner = npc };
            var speed = ai.GetRealMovementSpeed(6.0);
            await Assert.That(Math.Abs(speed - expected) < 0.00001).IsTrue();
        }
        finally
        {
            configuration.Enabled = enabled;
        }
    }

    [Test]
    [Arguments(2u, 25, 0, 30f, 3f)]
    [Arguments(2u, 25, 15, 30f, 3f)]
    [Arguments(2u, 2, 0, 30f, 2f)]
    [Arguments(200u, 20, 0, 3f, 20f)]
    [Arguments(200u, 10, 0, 30f, 10f)]
    [Arguments(200u, 25, 15, 30f, 3f)]
    public async Task GetNavigationAttackRange_PreviousSkillOnCooldown_UsesFallbackAttack(uint id, int maxRange, int slot, float staleRange, float expected)
    {
        var npc = new CapturingNpc();
        npc.Cooldowns.AddCooldown(100, 30000);
        var behavior = new CombatBehavior { Ai = new ReturnAi { Owner = npc } };
        behavior.SetPreviousRange(staleRange);
        var skill = new SkillTemplate { Id = id, MaxRange = maxRange, WeaponSlotForRangeId = slot };

        await Assert.That(npc.Cooldowns.CheckCooldown(100)).IsTrue();
        await Assert.That(behavior.GetNavigationAttackRange(skill)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(NavigationResult.Blocked)]
    [Arguments(NavigationResult.Pending)]
    [Arguments(NavigationResult.Unavailable)]
    [Arguments(NavigationResult.Step)]
    public async Task ObserveNavigationResult_NoProgress_AbandonsRoamAfterFiveSeconds(NavigationResult result)
    {
        var npc = new CapturingNpc { Template = new NpcTemplate() };
        npc.Transform.Local.SetPosition(100, 100, 10);
        var behavior = new RoamingBehavior { Ai = new ReturnAi { Owner = npc } };
        var start = Stopwatch.GetTimestamp();
        behavior.BeginRoaming(new JVector(106, 100, 10), start);
        npc.Navigation.Blocked(42, start);
        var position = npc.Transform.World.Position;

        await Assert.That(behavior.ObserveNavigationResult(result, start + 4999 * Stopwatch.Frequency / 1000)).IsFalse();
        await Assert.That(behavior.ObserveNavigationResult(result, start + 5 * Stopwatch.Frequency)).IsTrue();
        await Assert.That(npc.Transform.World.Position).IsEqualTo(position);
        await Assert.That(npc.Navigation.IsImmune(42)).IsFalse();
        var target = typeof(RoamingBehavior).GetField("_targetRoamPosition", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await Assert.That((JVector)target.GetValue(behavior)!).IsEqualTo(JVector.Zero);
        var next = (DateTime)typeof(RoamingBehavior).GetField("_nextRoaming", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(behavior)!;
        await Assert.That(next > DateTime.UtcNow).IsTrue();

        behavior.BeginRoaming(new JVector(100, 106, 10), start + 6 * Stopwatch.Frequency);
        await Assert.That((JVector)target.GetValue(behavior)!).IsEqualTo(new JVector(100, 106, 10));
        await Assert.That(behavior.ObserveNavigationResult(NavigationResult.Pending, start + 7 * Stopwatch.Frequency)).IsFalse();
    }

    [Test]
    public async Task ObserveNavigationResult_RealMovement_RefreshesRoamDeadline()
    {
        var npc = new CapturingNpc { Template = new NpcTemplate() };
        npc.Transform.Local.SetPosition(100, 100, 10);
        var behavior = new RoamingBehavior { Ai = new ReturnAi { Owner = npc } };
        var start = Stopwatch.GetTimestamp();
        behavior.BeginRoaming(new JVector(106, 100, 10), start);
        npc.Transform.Local.SetPosition(100.1f, 100, 10);

        await Assert.That(behavior.ObserveNavigationResult(NavigationResult.Step, start + 4 * Stopwatch.Frequency)).IsFalse();
        await Assert.That(behavior.ObserveNavigationResult(NavigationResult.Pending, start + 8999 * Stopwatch.Frequency / 1000)).IsFalse();
        await Assert.That(behavior.ObserveNavigationResult(NavigationResult.Blocked, start + 9 * Stopwatch.Frequency)).IsTrue();
    }

    [Test]
    public async Task ObserveNavigationResult_Arrived_CompletesRoamImmediately()
    {
        var npc = new CapturingNpc { Template = new NpcTemplate() };
        var behavior = new RoamingBehavior { Ai = new ReturnAi { Owner = npc } };
        var start = Stopwatch.GetTimestamp();
        behavior.BeginRoaming(new JVector(106, 100, 10), start);

        await Assert.That(behavior.ObserveNavigationResult(NavigationResult.Arrived, start)).IsTrue();
    }

    [Test]
    public async Task TryWalk_SupportedLongGoal_ReturnsBlockedWithoutUncheckedFallback()
    {
        var configuration = AppConfiguration.Instance.NpcNavigation;
        var enabled = configuration.Enabled;
        try
        {
            configuration.Enabled = true;
            NpcNavigation.Initialize();
            var npc = new CapturingNpc
            {
                ParentWorld = new WorldInstance(new WorldTemplate { Name = "regression" }, 0, true, uint.MaxValue)
            };
            npc.Transform.Local.SetPosition(100, 100, 10);
            var position = npc.Transform.World.Position;

            await Assert.That(NpcNavigation.TryWalk(npc, new(150, 100, 10), 0.54f, 4, out var result)).IsTrue();
            await Assert.That(result).IsEqualTo(NavigationResult.Blocked);
            await Assert.That(npc.Transform.World.Position).IsEqualTo(position);
            await Assert.That(NpcNavigation.TryWalk(npc, new(150, 100, 10), 0.54f, 4)).IsFalse();
        }
        finally
        {
            configuration.Enabled = enabled;
        }
    }

    [Test]
    public async Task TryWalk_UnsupportedActor_LeavesMovementToExistingBehavior()
    {
        var npc = new CapturingNpc();
        await Assert.That(NpcNavigation.TryWalk(npc, new(1, 0, 0), 0.54f, 4, out var result)).IsFalse();
        await Assert.That(result).IsEqualTo(NavigationResult.Unavailable);
    }



    [Test]
    [Arguments(false, 0, 10f, 10f, SkillTargetType.Hostile, false, 30f, false)]
    [Arguments(true, 0, 10f, 10f, SkillTargetType.Hostile, false, 3f, false)]
    [Arguments(false, 15, 10f, 10f, SkillTargetType.Hostile, false, 3f, false)]
    [Arguments(false, 0, 35f, 35f, SkillTargetType.Hostile, false, 3f, false)]
    [Arguments(false, 0, 10f, 10f, SkillTargetType.Self, false, 3f, false)]
    [Arguments(false, 0, 10f, 10f, SkillTargetType.Hostile, true, 3f, false)]
    [Arguments(false, 5, 10f, 0f, SkillTargetType.Hostile, false, 3f, false)]
    [Arguments(false, 0, 10f, 10f, SkillTargetType.Hostile, false, 3f, true)]
    [Arguments(false, 0, 16f, 16f, SkillTargetType.Hostile, false, 20f, true)]
    public async Task GetNavigationChaseRange_TemporaryRangedAttack_RequiresReadyHostileAttackInRange(bool cooldown, int minRange,
        float distance, float horizontalDistance, SkillTargetType targetType, bool sourceDead, float expected, bool weaponRange)
    {
        var singleton = typeof(Singleton<SkillManager>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = singleton.GetValue(null);
        try
        {
            var manager = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
            var ranged = new SkillTemplate { Id = 100, MinRange = minRange, MaxRange = 30, TargetType = targetType, SourceDead = sourceDead };
            typeof(SkillManager).GetField("_skills", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(manager,
                new Dictionary<uint, SkillTemplate> { [100] = ranged });
            singleton.SetValue(null, manager);
            var npc = new CapturingNpc { Template = new NpcTemplate() };
            npc.Template.Skills[SkillUseConditionKind.InCombat] =
                [new NpcSkill { SkillId = 100 }];
            if (weaponRange)
            {
                ranged.WeaponSlotForRangeId = 16;
                npc.Equipment.Items.Add(new AAEmu.Game.Models.Game.Items.Weapon
                {
                    Slot = 16,
                    Template = new AAEmu.Game.Models.Game.Items.Templates.WeaponTemplate
                    {
                        HoldableTemplate = new AAEmu.Game.Models.Game.Items.Holdable { MinRange = 15, MaxRange = 20 }
                    }
                });
            }
            if (cooldown)
            {
                npc.Cooldowns.AddCooldown(100, 30000);
            }
            var behavior = new CombatBehavior { Ai = new ReturnAi { Owner = npc } };
            behavior.SetPreviousRange(30);
            var melee = new SkillTemplate { Id = 2, MaxRange = 25 };

            await Assert.That(behavior.GetNavigationChaseRange(melee, distance, horizontalDistance)).IsEqualTo(expected);
        }
        finally
        {
            singleton.SetValue(null, previous);
        }
    }

}
