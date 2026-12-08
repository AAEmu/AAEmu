using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Tasks.Doodads;

namespace AAEmu.Game.Models.Game.DoodadObj.Funcs;

public class DoodadFuncClout : DoodadPhaseFuncTemplate
{
    // doodad_phase_funcs
    public int Duration { get; set; }
    public int Tick { get; set; }
    public SkillTargetRelation TargetRelation { get; set; }
    public uint BuffId { get; set; }
    public uint ProjectileId { get; set; }
    public bool ShowToFriendlyOnly { get; set; }
    public int NextPhase { get; set; }
    public uint AoeShapeId { get; set; }
    public uint TargetBuffTagId { get; set; }
    public uint TargetNoBuffTagId { get; set; }
    public bool UseOriginSource { get; set; }
    public List<uint> Effects { get; set; }

    public override bool Use(BaseUnit caster, Doodad owner)
    {
        if (caster is Character)
            Logger.Debug("DoodadFuncClout : Duration {0}, Tick {1}, TargetRelationId {2}, BuffId {3}, ProjectileId {4}, ShowToFriendlyOnly {5}, NextPhase {6}, AoeShapeId {7}, TargetBuffTagId {8}, TargetNoBuffTagId {9}, UseOriginSource {10}", Duration, Tick, TargetRelation, BuffId, ProjectileId, ShowToFriendlyOnly, NextPhase, AoeShapeId, TargetBuffTagId, TargetNoBuffTagId, UseOriginSource);
        else
            Logger.Trace("DoodadFuncClout : Duration {0}, Tick {1}, TargetRelationId {2}, BuffId {3}, ProjectileId {4}, ShowToFriendlyOnly {5}, NextPhase {6}, AoeShapeId {7}, TargetBuffTagId {8}, TargetNoBuffTagId {9}, UseOriginSource {10}", Duration, Tick, TargetRelation, BuffId, ProjectileId, ShowToFriendlyOnly, NextPhase, AoeShapeId, TargetBuffTagId, TargetNoBuffTagId, UseOriginSource);

        var areaTrigger = new AreaTrigger { Shape = WorldManager.Instance.GetAreaShapeById(AoeShapeId) };

        if (UseOriginSource)
        {
            // будем проверять на дистанции 4 м от персонажа
            var doodads = WorldManager.GetAround<Doodad>(caster, 4f);
            foreach (var d in doodads)
            {
                areaTrigger.Owner = d; // нам главное, чтобы рядом был doodad от которого будет искаться на кого наложить бафф
                break;
            }
            areaTrigger.Owner ??= owner;
        }
        else
        {
            areaTrigger.Owner = owner;
        }

        areaTrigger.Caster = caster is Character ? caster : owner;

        areaTrigger.InsideBuffTemplate = SkillManager.Instance.GetBuffTemplate(BuffId);
        areaTrigger.TargetRelation = TargetRelation;
        areaTrigger.TickRate = Tick;
        areaTrigger.EffectsPerBuff = new Dictionary<uint, List<EffectTemplate>> { { BuffId, Effects.Select(eid => SkillManager.Instance.GetEffectTemplate(eid)).ToList() } };

        AreaTriggerManager.Instance.AddAreaTrigger(areaTrigger);

        if (Duration > 0)
        {
            // TODO : Add a proper delay in here
            // Отменяем текущую задачу, если она существует
            // Cancel the current task if it exists
            if (owner.FuncTask != null)
            {
                try
                {
                    TaskManager.Instance.Cancel(owner.FuncTask);
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed to cancel existing FuncTask: {0}", ex.Message);
                }
            }

            // Создаем и назначаем новую задачу
            // Create and assign a new task
            // general Clout fix found while tracing gh#1269 (not the cause of that report).
            // The task must move THIS doodad (owner) to NextPhase, not areaTrigger.Owner. With UseOriginSource,
            // areaTrigger.Owner is the first doodad found near the player, so when another doodad is closer it got this
            // template's next phase (or was deleted when NextPhase == -1) and this doodad stayed in its phase.
            owner.FuncTask = new DoodadFuncCloutTask(areaTrigger.Caster, owner, 0, NextPhase, areaTrigger);
            TaskManager.Instance.Schedule(owner.FuncTask, TimeSpan.FromMilliseconds(Duration));
        }
        //owner.OverridePhase = NextPhase; // Since phases trigger all at once let the doodad know its okay to stop here if the roll succeeded

        return false;
    }
}
