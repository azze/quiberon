namespace Quiberon.Simulation;

// The very same breakdown drives both the roll and the fighter inspector.
public readonly record struct DuelSkill(int Base, int Cohesion, int Fatigue, int Morale,
    double Position, double Outnumbered, int Terrain, int Commander, int Pursuit)
{
    public double Total => Math.Max(1,Base+Cohesion+Fatigue+Morale+Position+Outnumbered+Terrain+Commander+Pursuit);
}

public readonly record struct DuelOdds(DuelSkill Self,DuelSkill Opponent,double Chance,double CounterChance,bool Mutual)
{
    public DuelOdds Reverse() => new(Opponent,Self,CounterChance,Chance,Mutual);
}

internal static class DuelRules
{
    internal static double Outnumbered(int attackers) => -.5 * Math.Max(0,attackers-1);
    internal static int Cohesion(double c) => c switch { >=90=>1, >=70=>0, >=50=>-1, >=30=>-2, _=>-3 };
    internal static int Fatigue(double f) => f switch { <25=>0, <50=>-1, <75=>-2, _=>-3 };
    internal static int Morale(MoraleState state) => state switch
    {
        MoraleState.Shaken=>-1, MoraleState.Wavering=>-3, MoraleState.Routing=>-6,
        MoraleState.Rallying=>-4, _=>0
    };

    // A tired fighter cannot delay an opponent's attack.
    internal static int Interval(double draw) => 10+(int)(draw*21);

    private static int Penalty(double angle) => angle<Math.PI/3 ? 0 : angle<2.3 ? 2 : 4;
    internal static double Position(double opening,double current,int ticks) =>
        -Math.Max(Penalty(current),Penalty(opening)*Math.Clamp(1-ticks*Rules.Dt/3,0,1));

    internal static int Woodland(Regiment u,double cover) =>
        (int)Math.Round(u.Archetype.WoodlandMelee*SpecialistSystem.WoodlandSkill(cover),MidpointRounding.AwayFromZero);

    // Reuse the company's position, cohesion and prepared defence for every
    // fighter on this front. No category multiplier or head count in a duel.
    internal static DuelSkill Profile(BattleSimulation battle,Regiment u,Regiment enemy,int company)
    {
        var section=u.CompanyFronts ? u.Companies![company] : null;
        var origin=section?.Position??u.Position;
        int terrain=Woodland(u,section?.Ground.Forest??u.ForestCover);
        if (!battle.Terrain.Empty)
        {
            if (battle.Terrain.Elevation(enemy.Position)-battle.Terrain.Elevation(origin)>
                .10*Math.Max(10,(enemy.Position-origin).Length)) terrain--;
            if (battle.Terrain.Environment.Defence(u,enemy.Position,true,section)<1) terrain+=2;
        }
        int commander=HistoricalEffects.Melee(u)+ (CommanderSystem.Defence(u,enemy)<1 ? 1 : 0)
            - (CommanderSystem.FrontalPenalty(u,enemy)<1 ? 1 : 0);
        int pursuit=0;
        if (enemy.State==MoraleState.Routing && u.State!=MoraleState.Routing)
        {
            pursuit=Math.Clamp((int)Math.Round((u.Archetype.Pursuit-1)*5),-1,2);
            commander+=Math.Clamp((int)Math.Round((CommanderSystem.Pursuit(u)-1)*6),0,3);
        }
        return new(u.Archetype.MeleeSkill,Cohesion(section?.Cohesion??u.Cohesion),Fatigue(u.Fatigue),
            battle.Rules.MoraleEnabled ? Morale(u.State) : 0,0,0,terrain,Math.Clamp(commander,-1,3),pursuit);
    }

    internal static DuelOdds Compare(Rules rules,DuelSkill self,DuelSkill foe,bool mutual)
    {
        double advantage=(self.Total-foe.Total)*rules.DuelChancePerPoint;
        double Chance(double delta) => Math.Clamp(rules.DuelBaseChance+delta,rules.DuelMinimumChance,rules.DuelMaximumChance);
        return new(self,foe,Chance(advantage),mutual ? Chance(-advantage) : 0,mutual);
    }
}
