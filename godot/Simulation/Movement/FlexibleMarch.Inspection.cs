namespace Quiberon.Simulation;

// Values are the palette indices in unit_markers.gd. Zero is an ordinary march or rest.
public enum FighterActivity : byte { None, Fighting, Closing, Searching, Blocked, Reforming, Pursuing, Turning }

// Tick is the zero-based combat step. Rank zero denotes a charge impact.
public readonly record struct FighterAttack(int Tick, string Kind, int Regiment, int Model,
    int Rank, double Chance, double Roll, string Outcome, bool Grouped, DuelOdds? Odds=null, double RollStart=0);

public readonly record struct FighterInspection(int Identity, int? Company, FighterActivity Activity,
    double Speed, string Motion, int Regiment, int Model, int Rank, FighterAttack? LastAttack, DuelOdds? Odds=null, int TicksUntilAttack=0);

public sealed partial class BattleSimulation
{
    // Requested only by the live inspector. Never rebuild a combat grid or alter a pairing.
    public byte[] MeleeActivity(int id) => March(id)?.Activities(Tick-1) ?? [];
    public FighterInspection[] InspectFighters(int id) => March(id)?.InspectFighters(Tick-1) ?? [];
}

internal sealed partial class FlexibleMarch
{
    private bool returningFromCombat;
    internal int AssignedRegimentAt(int index) => soldiers[index].MeleeOpponent==null ? -1 : soldiers[index].OpponentRegiment;

    internal byte[] Activities(int tick)
    {
        if (tick<0 || !unit.Active) return [];
        var models=crewIdentities==null ? soldiers : crewFront;
        if (models==null || models.Length==0) return [];
        var result=new byte[unit.MaximumStrength];
        foreach (var s in models)
        {
            // Identity survives casualty compaction and interpolation between snapshots.
            if ((uint)s.Identity>=result.Length) continue;
            result[s.Identity]=(byte)Activity(s,tick);
        }
        return result;
    }

    private FighterActivity Activity(Soldier s,int tick)
    {
        if (tick<0) return FighterActivity.None;
        if (s.ExchangeTick==tick) return FighterActivity.Fighting;
        if (s.BlockedFightTick==tick) return FighterActivity.Blocked;
        if (!unit.Effective) return FighterActivity.None;
        if (FollowingFugitives || unit.CombatState==CombatState.Pursuit) return FighterActivity.Pursuing;
        if (assaultEnemy!=null || unit.CombatState==CombatState.Melee && s.LastFightStep==tick)
            return s.MeleeOpponent==null ? FighterActivity.Searching : FighterActivity.Closing;
        if (returningFromCombat || s.ReturningToPost && s.RecoverMeleeFacing) return FighterActivity.Reforming;
        return FighterActivity.None;
    }

    internal FighterInspection[] InspectFighters(int tick)
    {
        if (!unit.Active) return [];
        if (crewIdentities==null)
        {
            var rows=new FighterInspection[soldiers.Length];
            for (int i=0;i<rows.Length;i++) rows[i]=Describe(soldiers[i],soldiers[i].Position,tick);
            return rows;
        }

        // The equipment is a movement anchor. Report only surviving people.
        // Read snapshots without rebuilding Fighters or the contact grid.
        var crew=BatteryCrew() ?? [];
        var result=new FighterInspection[crew.Length];
        int j=0;
        for (int i=0;i<crew.Length;i++)
        {
            var model=crew[i];
            while (crewFront!=null && j<crewFront.Length && crewFront[j].Identity<model.Identity) j++;
            result[i]=crewFront!=null && j<crewFront.Length && crewFront[j].Identity==model.Identity
                ? Describe(crewFront[j],model.Position,tick)
                : new(model.Identity,null,FighterActivity.None,0,"At gun",-1,-1,0,null);
        }
        return result;
    }

    private FighterInspection Describe(Soldier s, Vec2 position, int tick)
    {
        var activity=Activity(s,tick);
        // The v1 replay checks include the original seven activity values.
        // Refine the inspector only, keeping that state projection stable.
        if (tick>=0 && s.TurnHeldTick==tick && activity!=FighterActivity.Fighting)
            activity=FighterActivity.Turning;
        bool duel=activity==FighterActivity.Fighting;
        bool assigned=activity is FighterActivity.Closing or FighterActivity.Pursuing
            or FighterActivity.Blocked or FighterActivity.Turning;
        int regiment=duel ? s.ExchangeRegiment : assigned && s.MeleeOpponent!=null ? s.OpponentRegiment : -1;
        int model=duel ? s.ExchangeIdentity : regiment>=0 ? s.MeleeOpponent!.Identity : -1;
        double speed=tick<0 ? 0 : (position-s.SharedStart).Length/Rules.Dt;
        string motion=activity switch
        {
            FighterActivity.Fighting => "Fighting",
            FighterActivity.Blocked when s.LastObstacle!=null => "Blocked · "+s.LastObstacle,
            FighterActivity.Blocked => "Blocked",
            FighterActivity.Turning => "Turning",
            FighterActivity.Closing or FighterActivity.Searching when OnWing(s) =>
                speed<.01 ? "Holding flank" : "Rounding flank",
            FighterActivity.Closing => speed<.01 ? "Waiting for opening" : "Closing",
            FighterActivity.Searching => RunningIn(s) ? "Charge run" : "Searching",
            FighterActivity.Pursuing => "Pursuing",
            FighterActivity.Reforming => "Reforming",
            _ when unit.State==MoraleState.Routing => "Routing",
            _ when crewIdentities!=null && speed<.01 => "At gun",
            _ => State
        };
        return new(s.Identity,unit.Companies==null ? null : s.Company,activity,speed,motion,
            regiment,model,duel ? s.ExchangeRank : 0,s.LastAttack,
            duel ? s.ExchangeOdds : null,duel ? Math.Max(0,s.ExchangeDue-tick) : 0);
    }
}
