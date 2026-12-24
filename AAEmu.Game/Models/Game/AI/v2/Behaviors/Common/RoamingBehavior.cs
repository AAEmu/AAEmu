using System.Diagnostics;
using AAEmu.Game.Physics.Navigation;
using System.Numerics;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.AI.Utils;
using AAEmu.Game.Models.Game.Models;
using AAEmu.Game.Models.Game.Units.Movements;
using AAEmu.Game.Utils;
using Jitter2.LinearMath;

namespace AAEmu.Game.Models.Game.AI.v2.Behaviors.Common;

public class RoamingBehavior : BaseCombatBehavior
{
    private JVector _targetRoamPosition = JVector.Zero;
    private DateTime _nextRoaming;
    private bool _enter;
    private long? _lastProgress;
    private JVector _progressPosition;

    public override void Enter()
    {
        Ai.Owner.InterruptSkills();
        //Ai.Owner.BroadcastPacket(new SCUnitModelPostureChangedPacket(Ai.Owner, BaseUnitType.Npc, ModelPostureType.ActorModelState, Ai.Owner.Template.AnimActionId, false), false); // fixed animated
        //UpdateRoaming();
        Ai.Owner.CurrentGameStance = GameStanceType.Relaxed;
        Ai.Owner.CurrentAlertness = MoveTypeAlertness.Idle;
        _enter = true;
    }

    public override void Tick(TimeSpan delta)
    {
        if (!_enter)
            return; // not initialized yet Enter()

        if (!CheckAggression())
            CheckAlert();

        if (_targetRoamPosition.Equals(JVector.Zero) && DateTime.UtcNow > _nextRoaming)
        {
            UpdateRoaming();
            Ai.Owner.BroadcastPacket(new SCUnitModelPostureChangedPacket(Ai.Owner, Ai.Owner.AnimActionId, false), false);
        }

        if (_targetRoamPosition.Equals(JVector.Zero))
            return;

        var moveSpeed = Ai.GetRealMovementSpeed(Ai.Owner.BaseMoveSpeed);
        var moveFlags = Ai.GetRealMovementFlags(moveSpeed);
        moveSpeed *= delta.Milliseconds / 1000.0;
        if (NpcNavigation.TryWalk(Ai.Owner, _targetRoamPosition, (float)moveSpeed, moveFlags, out var result))
        {
            if (ObserveNavigationResult(result, Stopwatch.GetTimestamp()))
            {
                return;
            }
        }
        else
        {
            Ai.Owner.MoveTowards(_targetRoamPosition, (float)moveSpeed, moveFlags);
        }

        var dist = MathUtil.CalculateDistance(Ai.Owner.Transform.World.Position, _targetRoamPosition);
        if (dist < 1.0f)
        {
            CompleteRoaming();
        }
    }

    public override void Exit()
    {
        _enter = false;
        _lastProgress = null;
        NpcNavigation.Reset(Ai.Owner);
    }

    internal void BeginRoaming(JVector target, long now)
    {
        NpcNavigation.Reset(Ai.Owner);
        _targetRoamPosition = target;
        _progressPosition = Ai.Owner.Transform.World.Position;
        _lastProgress = now;
    }

    internal bool ObserveNavigationResult(NavigationResult result, long now)
    {
        var position = Ai.Owner.Transform.World.Position;
        if (!_lastProgress.HasValue || (position - _progressPosition).Length() > 0.05f)
        {
            _progressPosition = position;
            _lastProgress = now;
        }

        // Pending replans and failed movement steps must not extend a stalled walk.
        if (result == NavigationResult.Arrived ||
            Stopwatch.GetElapsedTime(_lastProgress.Value, now) >= TimeSpan.FromSeconds(5))
        {
            CompleteRoaming();
            return true;
        }

        return false;
    }

    private void CompleteRoaming()
    {
        NpcNavigation.Reset(Ai.Owner);
        Ai.Owner.StopMovement();
        _targetRoamPosition = JVector.Zero;
        _lastProgress = null;
        _nextRoaming = DateTime.UtcNow.AddSeconds(Random.Shared.Next(3, 6));
        Ai.Owner.BroadcastPacket(new SCUnitModelPostureChangedPacket(Ai.Owner, Ai.Owner.AnimActionId, true), false);
    }

    private void UpdateRoaming()
    {
        // TODO : Group member handling
        BeginRoaming(AiUtils.CalcNextRoamingPosition(Ai), Stopwatch.GetTimestamp());
    }
}
