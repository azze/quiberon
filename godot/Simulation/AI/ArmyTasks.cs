namespace Quiberon.Simulation;

// Modes allow a matched headless comparison against the preceding controller.
public enum ArmyAiMode { Previous, Roles, Review }

public sealed partial class TacticalAi
{
    private readonly Dictionary<int, ArmyAiMode> armyModes = new();
    public ArmyAiMode Mode(int army) => armyModes.GetValueOrDefault(army, ArmyAiMode.Review);
    private bool GeneralRoles(int army) => Mode(army)!=ArmyAiMode.Previous && battle.Mission?.Definition.CrossingAssault is null;
    public void SetMode(int army, ArmyAiMode mode)
    {
        if (battle.Tick != 0 || !Enum.IsDefined(mode)) throw new ArgumentException("Set army AI mode before the first tick.");
        armyModes[army] = mode;
        Director.Invalidate(army);
    }

    internal bool AvailableForObjective(Regiment unit, string objectiveId) => Autonomous(unit) &&
        !assignments.Values.Any(a => a.Army==unit.Army && (a.Units is null || a.Units.Contains(unit.Id)) &&
            (a.Kind!="assault" || a.ObjectiveId!=objectiveId) &&
            (a.ObjectiveId is null || battle.Mission!.Objectives.Any(o=>o.Id==a.ObjectiveId && o.Status=="active")));

    private bool BatterySupport(Regiment u, ArmyPlan plan, TacticalAssignmentDefinition? task)
    {
        if (!plan.HasLine || u.Archetype.Weapon is not { } weapon || u.NonCombatant) return false;
        Vec2 focus = task?.Position ?? plan.Focus;
        var contacts = battle.Combat.Nearby(u.Position,weapon.Range)
            .Where(e => e.Army != u.Army && e.Effective && (e.Position-u.Position).Length <= weapon.Range)
            .OrderBy(e => (e.Position-focus).Length).ThenBy(e => e.Id);
        bool sawTarget=false;
        foreach (var target in contacts)
        {
            if (!battle.Perceives(u,target)) continue;
            sawTarget=true;
            if (UnsafeShot(u,target) || battle.Combat.Sight(u,target).Reason is "ridge" or "building") continue;
            RecordTarget(u,target);
            Note(u,"Deploy on a clear firing lane",new(OrderKind.FireAt,TargetId:target.Id));
            return true;
        }

        // If a formation blocks the lane, the existing battery routine can look for a local move.
        if (sawTarget) return false;
        var direction = (focus-u.Position).Normalized;
        double distance = (focus-u.Position).Length;
        if (distance < weapon.Range*.75 || direction.LengthSquared < .1) return false;
        // Approach a supporting position within gun range, leaving room for the line to advance.
        var station = Clamp(u,focus-direction*(weapon.Range*.70));
        if (u.Order.Kind == OrderKind.Move && u.Order.Destination is { } old &&
            (old-station).Length < 35) station = old;
        u.AiArmyGoal = station;
        u.AiTarget = null;
        Note(u,"Approach supporting range of the army objective",new(OrderKind.Move,station));
        return true;
    }

    private bool ObjectiveDuty(Regiment u, ArmyPlan plan, TacticalAssignmentDefinition? task, Regiment[] enemies)
    {
        if (task is null || plan.ObjectiveDetail is not { } detail || task.ObjectiveId != detail.ObjectiveId ||
            (u.Id != detail.Lead && u.Id != detail.Support)) return false;
        bool lead = u.Id == detail.Lead;
        var objective = battle.Mission!.Definition.Objectives.First(o => o.Id==detail.ObjectiveId);
        bool mobile = objective.Type is "rescue" or "convoy";
        var goal = mobile ? task.Position : objective.Position;
        double distance = (u.Position-goal).Length;
        if (mobile && task.Kind == "attack")
        {
            var target = objective.Units?.Select(battle.Unit).Where(e => e is {Effective:true} && e.Army != u.Army &&
                battle.Perceives(u,e)).OrderBy(e => (e!.Position-u.Position).LengthSquared).FirstOrDefault();
            if (target is null) return false;
            RecordTarget(u,target);
            u.AiArmyRole = "Interception";
            Note(u,"Intercept the visible mission detachment",new(OrderKind.Attack,TargetId:target.Id));
            return true;
        }
        // An authored assault owns the approach until the regiment sees a nearby
        // opening. A group already fighting a blocker keeps its engagement.
        if (task.Kind=="assault" && (distance > objective.Radius+100 ||
            !battle.Terrain.Environment.InVisibility(u.Position,goal) ||
            !battle.Visibility.Query(u.Position,goal).Visible ||
            enemies.Any(e=>e.Effective && (e.Position-goal).Length<=objective.Radius+80)))
            return false;
        bool defend = task.Kind is "defend" or "support";
        u.AiArmyRole = mobile ? "Escort" : defend ? "Objective guard" : "Objective advance";
        if (!lead) goal = Clamp(u,goal-plan.Forward*Math.Min(32,objective.Radius*.35));
        if (distance <= objective.Radius*.72)
        {
            if (mobile) return false;
            u.AiArmyGoal = goal;
            var target = enemies.FirstOrDefault(e => (e.Position-u.Position).Length <= (u.Archetype.Weapon?.Range ?? 0)
                && battle.Combat.Sight(u,e).Visible && battle.Combat.FiringBlocker(u,e) is null);
            if (target is not null) RecordTarget(u,target);
            ChooseFormation(u,Formation.Line);
            Note(u,"Maintain control inside the objective",target is null ? new() : new(OrderKind.FireAt,TargetId:target.Id));
            return true;
        }
        if (!defend && !detail.Urgent && enemies.Any(e => e.Effective &&
            (e.Position-goal).Length <= objective.Radius && (e.Position-u.Position).Length < 200)) return false;
        if (enemies.Any(e => e.Effective && (e.Position-u.Position).Length < 60)) return false;
        PrepareApproach(u,goal,enemies);
        u.AiArmyGoal = goal;
        Note(u,detail.Urgent ? "Objective progress review: commit before the deadline" :
            mobile ? "Keep contact with the allied detachment" : "Move into the objective area",new(OrderKind.Move,goal));
        return true;
    }
}

public sealed record ObjectiveDetail(string ObjectiveId,int Lead,int? Support,double BestDistance,double LastProgress,bool Urgent);

public sealed partial class ArmyDirector
{
    private ObjectiveDetail? ReviewDuty(int army, Regiment[] line, ObjectiveDetail? prior)
    {
        var mission = battle.Mission;
        if (mission is null || mission.Definition.CrossingAssault is not null || battle.Ai.Mode(army)==ArmyAiMode.Previous) return null;
        var objective = mission.Definition.Objectives.FirstOrDefault(o => !o.Optional && o.Type != "defeat" &&
            mission.Objectives.Any(s => s.Id==o.Id && s.Status=="active"));
        if (objective is null) return null;
        // Count guards who are holding their authored or player-selected position.
        bool defending = objective.Type=="capture" ? objective.Army!=army :
            objective.Type is "hold" or "delay" && objective.Army==army;
        if (defending && line.Any(f=>f.Autonomy==AutonomyMode.Hold &&
            (f.Position-objective.Position).Length<=objective.Radius)) return null;
        var eligible = line.Where(u => battle.Ai.AvailableForObjective(u,objective.Id) && objective.Units?.Contains(u.Id)!=true).ToArray();
        if (eligible.Length==0) return null;
        Vec2 goal = objective.Position;
        if (objective.Type is "rescue" or "convoy")
        {
            var tracked = (objective.Units ?? []).Select(battle.Unit).Where(u => u is {Effective:true} &&
                (u.Army==army || eligible.Any(f => battle.Perceives(f,u)))).ToArray();
            if (tracked.Length==0) return null;
            goal = new(tracked.Average(u=>u!.Position.X),tracked.Average(u=>u!.Position.Y));
        }
        if (prior?.ObjectiveId != objective.Id) prior = null;
        var candidates = eligible.OrderBy(u => (u.Position-goal).LengthSquared).ThenBy(u=>u.Id).ToArray();
        var lead = candidates.FirstOrDefault(u=>u.Id==prior?.Lead) ?? candidates[0];
        double distance = (lead.Position-goal).Length;
        bool progress = prior is null || prior.Lead != lead.Id || distance < prior.BestDistance-12 || distance < objective.Radius*.75;
        double last = progress ? battle.Time : prior!.LastProgress;
        double deadline = objective.Type=="delay" ? objective.Duration : mission.Definition.Timeout;
        bool review = battle.Ai.Mode(army)==ArmyAiMode.Review;
        bool urgent = review && deadline-battle.Time < distance/lead.Archetype.Speed+45;
        var next = candidates.FirstOrDefault(u=>u!=lead);
        double supportTravel = next is null ? double.PositiveInfinity :
            Math.Max(0,(next.Position-goal).Length-objective.Radius)/next.Archetype.Speed;
        bool needsSupport = review && (battle.Time-last>=30 || urgent) &&
            distance>objective.Radius*.75 && supportTravel<deadline-battle.Time;
        return new(objective.Id,lead.Id,needsSupport ? next?.Id : null,progress ? distance : prior!.BestDistance,last,urgent);
    }
}
