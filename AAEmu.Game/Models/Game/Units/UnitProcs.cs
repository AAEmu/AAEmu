using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Items.Procs;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.Game.Models.Game.Units;

/// <summary>
/// Item procs of a unit. the cooldown check was inverted (no proc ever fired); now locked because gear
/// changes (packet thread) and damage rolls (scheduler/plot threads) touch it at the same time.
/// </summary>
public class UnitProcs(Unit owner)
{
    private readonly object _lock = new();
    private readonly List<ItemProc> _procs = [];
    private readonly Dictionary<ProcChanceKind, List<ItemProc>> _procsByChanceKind = [];

    public Unit Owner { get; set; } = owner;

    public void AddProc(uint procId)
    {
        var proc = new ItemProc(procId);
        if (proc.Template?.SkillTemplate == null)
            return;   // unknown proc or skill never breaks gear updates; no duplicates (locked)
        lock (_lock)
        {
            if (_procs.Any(p => p.TemplateId == procId))
                return;
            _procs.Add(proc);
            if (!_procsByChanceKind.TryGetValue(proc.Template.ChanceKind, out var list))
                _procsByChanceKind[proc.Template.ChanceKind] = list = [];
            list.Add(proc);
        }
    }

    public void RemoveProc(uint procId)
    {
        lock (_lock)
        {
            _procs.RemoveAll(p => p.TemplateId == procId);   // clear _procs + every kind list
            foreach (var list in _procsByChanceKind.Values)
                list.RemoveAll(p => p.TemplateId == procId);
        }
    }

    [ThreadStatic] private static bool _rolling;   // same-thread re-entry guard (Skill.IsProc covers delayed damage)

    public void RollProcsForKind(ProcChanceKind kind, Unit target = null)
    {
        if (_rolling)
            return;
        ItemProc[] procs;
        lock (_lock)
        {
            if (!_procsByChanceKind.TryGetValue(kind, out var list) || list.Count == 0)
                return;
            procs = list.ToArray();
        }
        _rolling = true;
        try
        {
            foreach (var proc in procs)
            {
                // upstream had this check inverted, so no proc ever fired
                if (DateTime.UtcNow < proc.LastProc.AddSeconds(proc.Template.CooldownSec))
                    continue;
                if (proc.Apply(Owner, target))
                    proc.LastProc = DateTime.UtcNow;
            }
        }
        finally
        {
            _rolling = false;
        }
    }

    /// <summary>rolls the "any" kind plus the melee/spell/ranged kind (and its crit kind) for one damage event.</summary>
    public void RollForDamage(bool dealing, SkillHitType hitType, Unit other)
    {
        RollProcsForKind(dealing ? ProcChanceKind.HitAny : ProcChanceKind.TakeDamageAny, other);
        (ProcChanceKind Hit, ProcChanceKind Crit)? kinds = hitType switch
        {
            SkillHitType.MeleeHit or SkillHitType.MeleeCritical => dealing
                ? (ProcChanceKind.HitMelee, ProcChanceKind.HitMeleeCrit) : (ProcChanceKind.TakeDamageMelee, ProcChanceKind.TakeDamageMeleeCrit),
            SkillHitType.SpellHit or SkillHitType.SpellCritical => dealing
                ? (ProcChanceKind.HitSpell, ProcChanceKind.HitSpellCrit) : (ProcChanceKind.TakeDamageSpell, ProcChanceKind.TakeDamageSpellCrit),
            SkillHitType.RangedHit or SkillHitType.RangedCritical => dealing
                ? (ProcChanceKind.HitRanged, ProcChanceKind.HitRangedCrit) : (ProcChanceKind.TakeDamageRanged, ProcChanceKind.TakeDamageRangedCrit),
            _ => null
        };
        if (kinds == null)
            return;
        RollProcsForKind(kinds.Value.Hit, other);
        if (hitType is SkillHitType.MeleeCritical or SkillHitType.SpellCritical or SkillHitType.RangedCritical)
            RollProcsForKind(kinds.Value.Crit, other);
    }
}
