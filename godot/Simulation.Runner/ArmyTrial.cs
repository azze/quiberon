using System.Text.Json;
using Quiberon.Simulation;

// One side changes controller. Both sides retain the previous controller in the baseline.
internal static class ArmyTrial
{
    public static int Run(string[] args)
    {
        if (args.Length!=5) throw new ArgumentException("--army-trial MAP SEED SIDE Previous|Roles|Review");
        string map=args[1];
        long seed=long.Parse(args[2]);
        int army=int.Parse(args[3]);
        if (army is not (0 or 1)) throw new ArgumentException("Army must be 0 or 1.");
        var mode=Enum.Parse<ArmyAiMode>(args[4],true);
        var campaign=CampaignSession.New(seed);
        var encounter=CampaignContent.Encounters.FirstOrDefault(e=>e.Id==map);
        ScenarioDefinition definition;
        if (encounter is null) definition=CombatScenarios.Get(map) with {Seed=seed};
        else
        {
            campaign.State.Stage=encounter.Stage;
            campaign.State.Branch=map=="danger-intercept"?"intercept":"rescue";
            definition=campaign.PrepareBattle(true);
        }
        // Keep the historical controller comparison on the original deployments.
        var b=definition.Create(useAiDeployment:false);
        b.Ai.SetMode(army,mode);
        b.Ai.SetMode(1-army,ArmyAiMode.Previous);
        var units=b.Units.Where(u=>u.Army==army && !u.NonCombatant).ToArray();
        var horse=units.Where(u=>u.Archetype.Category==UnitCategory.Cavalry).ToArray();
        var inContact=new bool[horse.Length];
        int contacts=0,unsupported=0;
        var point=definition.Mission?.Objectives.FirstOrDefault(o=>!o.Optional && o.Type is "capture" or "hold" or "delay");
        bool attacking=point!=null && (point.Type=="capture"?point.Army==army:point.Army!=army);
        double? firstEntry=null;
        double idle=0;
        double bestApproach=double.PositiveInfinity;
        int noAdvance=0;
        double limit=definition.Mission?.Timeout??900;
        while(b.Result is null && b.Time<limit)
        {
            definition.IssueScheduled(b);
            b.Step();
            for(int i=0;i<horse.Length;i++)
            {
                var h=horse[i];
                bool engaged=h.Effective && h.CavalryState is CavalryState.Charging or CavalryState.Melee or CavalryState.Pursuit;
                if(engaged && !inContact[i])
                {
                    contacts++;
                    var p=b.Unit(h.CavalryTargetId??-1)?.Position??h.Position;
                    if(!units.Any(f=>f!=h && f.Effective && (f.Position-p).Length<=180))unsupported++;
                }
                inContact[i]=engaged;
            }
            if(attacking && b.Tick%10==0)
            {
                // A diagnostic at one-second resolution. Physical occupancy is available to the observer only.
                if(firstEntry is null && units.Any(u=>u.Effective && (u.Position-point!.Position).Length<=point.Radius))
                    firstEntry=b.Time;
                bool empty=!b.Units.Any(u=>u.Effective && !u.NonCombatant && (u.Position-point!.Position).Length<=point.Radius);
                var nearest=units.Where(u=>u.Effective && u.Archetype.Category==UnitCategory.Infantry)
                    .Select(u=>(u.Position-point!.Position).Length).DefaultIfEmpty(double.PositiveInfinity).Min();
                if(!empty || nearest>point!.Radius+150)
                {
                    bestApproach=double.PositiveInfinity;
                    noAdvance=0;
                }
                else if(nearest<bestApproach-1)
                {
                    bestApproach=nearest;
                    noAdvance=0;
                }
                else if(++noAdvance>=5)idle++;
            }
        }
        var guns=units.Where(u=>u.Archetype.Category==UnitCategory.Artillery).ToArray();
        var totals=BattleReport.Capture(b).Armies;
        Console.WriteLine(JsonSerializer.Serialize(new{map,seed,army,mode=mode.ToString(),winner=b.Result?.WinnerArmy,
            seconds=b.Time,losses=totals.Single(r=>r.Army==army).Lost,opponentLosses=totals.Single(r=>r.Army!=army).Lost,
            guns=guns.Length,batteryMovement=guns.Sum(u=>u.MovingSeconds),salvos=guns.Sum(u=>u.ShotsFired),
            contacts,unsupported,firstEntry,idleObjectiveSeconds=attacking?(double?)idle:null},ScenarioJson.Options));
        return 0;
    }
}
