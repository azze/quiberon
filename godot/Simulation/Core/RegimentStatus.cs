namespace Quiberon.Simulation;

/// <summary>Current combat and terrain conditions presented by both battlefield views.</summary>
[Flags]
public enum RegimentStatus
{
    None=0,
    Routing=1<<0,
    Rallying=1<<1,
    Wavering=1<<2,
    Shaken=1<<3,
    Melee=1<<4,
    Charging=1<<5,
    Pursuing=1<<6,
    Reforming=1<<7,
    TerrainCover=1<<8,
    Woodland=1<<9,
    CommandSupport=1<<10,
    PreparedDefence=1<<11,
    AimedFire=1<<12,
    Fatigued=1<<13,
    Disordered=1<<14,
    Congested=1<<15,
    Fording=1<<16,
    Rain=1<<17,
    Road=1<<18,
    HoldFire=1<<19,
    SteepGround=1<<20
}

public sealed partial class BattleSimulation
{
    private RegimentStatus StatusOf(Regiment u)
    {
        if (!u.Active || !Rules.CombatEnabled) return RegimentStatus.None;
        var status = Rules.MoraleEnabled ? u.State switch
        {
            MoraleState.Routing=>RegimentStatus.Routing,
            MoraleState.Rallying=>RegimentStatus.Rallying,
            MoraleState.Wavering=>RegimentStatus.Wavering,
            MoraleState.Shaken=>RegimentStatus.Shaken,
            _=>RegimentStatus.None
        } : RegimentStatus.None;
        if (u.CombatState==CombatState.Melee) status|=RegimentStatus.Melee;
        if (u.Archetype.Category==UnitCategory.Infantry && u.PursuitId!=null) status|=RegimentStatus.Pursuing;
        if (u.InfantryCharging) status|=RegimentStatus.Charging;
        if (Rules.CavalryEnabled && u.Archetype.Category==UnitCategory.Cavalry)
            status|=u.CavalryState switch
            {
                CavalryState.Charging=>RegimentStatus.Charging,
                CavalryState.Pursuit=>RegimentStatus.Pursuing,
                CavalryState.Recoil or CavalryState.Reforming=>RegimentStatus.Reforming,
                _=>RegimentStatus.None
            };

        var environment=Terrain.Environment;
        var front=u.Position+Vec2.Direction(u.Facing)*100;
        if ((environment.WheatFields.Count>0 || environment.Hedgerows.Count>0 || environment.Defences.Count>0) &&
            environment.Defence(u,front)<.999) status|=RegimentStatus.TerrainCover;
        double forest=Tick==0 && Terrain.Forests.Count>0 ? Combat.ForestCover(u) : u.ForestCover;
        if (forest>=.12) status|=RegimentStatus.Woodland;
        if (u.MoraleSupported || u.CommandSupport.Length>0) status|=RegimentStatus.CommandSupport;
        if (CommanderSystem.Defence(u)<1) status|=RegimentStatus.PreparedDefence;
        if (SpecialistSystem.Aimed(u,u.SightTransmission)>1 || HistoricalEffects.Accuracy(u)>1)
            status|=RegimentStatus.AimedFire;
        if (u.Fatigue>=60) status|=RegimentStatus.Fatigued;
        if (u.Cohesion<45) status|=RegimentStatus.Disordered;
        if (u.CongestionSpeed<.85) status|=RegimentStatus.Congested;
        if (environment.Crossings.Count>0 && environment.Fording(u)) status|=RegimentStatus.Fording;
        if (environment.Weather.Type==WeatherType.Rain) status|=RegimentStatus.Rain;
        if (u.RoadId.Length>0 && u.Speed>.1) status|=RegimentStatus.Road;
        if (u.HoldFire && u.Archetype.Weapon is not null) status|=RegimentStatus.HoldFire;
        if (u.GroundSlope>=.16) status|=RegimentStatus.SteepGround;
        return status;
    }
}
