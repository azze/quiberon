using System.Text.Json;

namespace Quiberon.Simulation;

// A library supplies drafts. A scenario owns only its referenced, complete
// definitions. It never consults the player's files during a battle or replay.
public sealed record UnitTemplateFile(int Version, RegimentArchetype Unit);

public static class UnitTemplates
{
    public const string Prefix="custom_";
    public static string NewId() => Prefix+Guid.NewGuid().ToString("N");
    public static bool Custom(string id) => id.StartsWith(Prefix,StringComparison.Ordinal);
    public static RegimentArchetype Resolve(string id, RegimentArchetype[]? templates) =>
        Custom(id) ? templates?.FirstOrDefault(a=>a.Id==id) ??
            throw new ArgumentException($"Missing unit template {id}.") : Archetypes.Get(id);

    public static void CheckSet(RegimentArchetype[]? templates)
    {
        if (templates==null) return;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in templates)
        {
            Validate(a);
            if (!ids.Add(a.Id)) throw new ArgumentException("Duplicate unit template ID.");
        }
    }

    public static RegimentArchetype Copy(RegimentArchetype source,string id,string name)
    {
        var a=ScenarioDefinition.MovementProfile(source,true);
        return a with {Id=id,Name=name,CampaignCore=false,CampaignName="",
            VisualProfile=source.VisualProfile??source.Id,
            Tags=(a.Tags??[]).ToArray(),Formations=a.Formations.ToArray()};
    }

    public static void Validate(RegimentArchetype a)
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new ArgumentException(message);
        }
        static void Text(string value,int length,string field) =>
            Require(!string.IsNullOrWhiteSpace(value) && value.Length<=length && !value.Any(char.IsControl),
                $"{field} needs 1–{length} printable characters.");
        static void Range(double value,double min,double max,string field) =>
            Require(value>=min && value<=max,$"{field} must be between {min} and {max}.");

        if (a is null) throw new ArgumentException("Missing unit definition.");
        CheckId(a.Id);
        Text(a.Name,64,"Name"); Text(a.Faction,64,"Faction"); Text(a.Symbol,4,"Symbol");
        Require(!a.CampaignCore && a.CampaignName=="","Custom templates cannot replace campaign units.");
        Require(a.Ability is {Length:<=500} && a.Tags is {Count:<=24} && a.Tags.All(t=>t is {Length:>0 and <=40}),"Invalid description or tags.");
        Require(a.VisualProfile!=null && Archetypes.Get(a.VisualProfile).Category==a.Category,"Choose equipment for this category.");
        Require(a.Formations is {Count:>0 and <=4} && a.Formations.Distinct().Count()==a.Formations.Count &&
                a.Formations.Contains(a.DefaultFormation),"Choose a valid starting formation.");
        var allowed=a.Category switch
        {
            UnitCategory.Cavalry => new[]{Formation.Line,Formation.Column},
            UnitCategory.Artillery => [Formation.Line],
            _ when a.RifleDetachment => [Formation.Skirmish,Formation.Line,Formation.Column],
            _ when a.Skirmisher => [Formation.Skirmish],
            _ when ScenarioDefinition.IsCompanyInfantry(a) => [Formation.Line,Formation.Column,Formation.Square],
            _ => [Formation.Line,Formation.Column]
        };
        if (!a.Skirmisher)
            Require(a.Formations.Contains(Formation.Line),"Formed units require a line formation.");
        if (a.Role=="line" || a.Category==UnitCategory.Infantry && !a.Skirmisher && a.Tags!.Contains("grenadier"))
            Require(a.Formations.Contains(Formation.Column),"Company infantry requires column formation.");
        Require(a.Formations.All(allowed.Contains),"Incompatible formation for this organisation.");
        Range(a.Strength,4,400,"Strength"); Range(a.Speed,.1,20,"Speed"); Range(a.TurnRate,.05,6,"Turn rate");
        Range(a.InitialMorale,0,100,"Morale"); Range(a.MeleeSkill,1,20,"Melee skill"); Range(a.WoodlandMelee,-10,10,"Woodland skill");
        Range(a.Discipline,.1,5,"Discipline"); Range(a.FormationTime,.1,5,"Formation time"); Range(a.ChargeSpeed,.1,5,"Charge speed");
        Range(a.ForestSlow,.05,5,"Woodland speed"); Range(a.Concealment,.05,5,"Concealment");
        foreach (double value in new[]{a.ForestLoss,a.SlopeLoss,a.Recovery,a.ShockResistance,a.Pursuit,a.ImpactLossScale,
            a.MeleeShock,a.ForestFire,a.ForestVision,a.ForestAim,a.ForestAccuracy,a.ForestImpact,a.ForestMeleeShock,
            a.ProjectilePower,a.ManoeuvreLoss,a.DefensiveResolve,a.Impact}) Range(value,0,10,"Combat and movement multipliers");
        Range(a.LooseVolleyParticipation??1,.01,1,"Volley participation");
        Range(a.LimberSeconds,0,180,"Limber time"); Range(a.SetupSeconds,0,180,"Deployment time");
        Range(a.CanisterRange,0,1500,"Canister range");
        var w=a.Weapon;
        if (a.Category==UnitCategory.Artillery)
        {
            Require(a.Role=="artillery" && a.Trait is "" or "rapid","Invalid battery role or trait.");
            Require(w?.Id is "round_shot" or "rocket" or "shell","Choose a battery weapon.");
            Range(a.Guns,1,Math.Min(24,a.Strength),"Guns");
            Require((Archetypes.Get(a.VisualProfile!).Weapon?.Id=="rocket") == (w!.Id=="rocket"),"Match the mounted rocket model to its weapon.");
            Require(a.CanisterRange<=w.Range && (w.Id!="rocket" || a.CanisterRange==0),"Invalid canister range.");
        }
        else
        {
            Require(a.Guns==0 && a.CanisterRange==0,"Only batteries may have guns or canister.");
            if (a.Category==UnitCategory.Cavalry)
            {
                Require(a.Role is "cavalry" or "shock_cavalry" or "light_cavalry" && a.Trait is "" or "exploit" && w==null,
                    "Cavalry requires a mounted role and no firearm.");
            }
            else
            {
                Require(a.Role is "line" or "militia" or "assault" or "anchor" or "skirmisher" or "rifles","Unknown infantry role.");
                Require(a.Trait is "" or "drill" or "prestige" or "aimed" or "woodland","Unknown infantry trait.");
                Require(w==null ? a.MeleeOnly : w.Id is "musket" or "rifle" or "girardoni","Choose an infantry weapon or melee assault role.");
                Require(w!=null || a.Trait!="aimed","Aimed fire needs a firearm.");
            }
        }
        if (w==null) return;
        Range(w.Range,1,1500,"Range"); Range(w.ReloadSeconds,.1,300,"Reload"); Range(w.Accuracy,.01,10,"Accuracy");
        Range(w.VolleyFraction,.01,1,"Volley fraction");
        if (w.Id=="girardoni")
        {
            Require(a.Skirmisher,"Repeating rifles require a light infantry role.");
            Range(w.MagazineCapacity,1,100,"Magazine capacity"); Range(w.CycleSeconds,.1,60,"Shot interval");
        }
        else Require(w.MagazineCapacity==0 && w.CycleSeconds==0,"Only repeating rifles use magazines.");
    }

    internal static void CheckId(string id)
    {
        if (id==null || !Custom(id) || id.Length<=Prefix.Length || id.Length>64 ||
            id.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='_')) throw new ArgumentException("Invalid custom template ID.");
    }

    public static string Export(RegimentArchetype unit)
    {
        Validate(unit);
        return JsonSerializer.Serialize(new UnitTemplateFile(1,unit),ScenarioJson.Options);
    }

    public static RegimentArchetype Import(string text)
    {
        if (text.Length>65536) throw new ArgumentException("Unit file exceeds 64 KB.");
        var document=JsonSerializer.Deserialize<UnitTemplateFile>(text,ScenarioJson.Options);
        if (document?.Version!=1) throw new ArgumentException("Unsupported unit file version.");
        Validate(document.Unit);
        return document.Unit;
    }

    public static DuelOdds PreviewDuel(RegimentArchetype self,RegimentArchetype enemy,double cohesion,double fatigue,
        MoraleState morale,double enemyCohesion,double enemyFatigue,MoraleState enemyMorale) =>
        DuelRules.Compare(new Rules(),Preview(self,cohesion,fatigue,morale),Preview(enemy,enemyCohesion,enemyFatigue,enemyMorale),true);

    private static DuelSkill Preview(RegimentArchetype a,double cohesion,double fatigue,MoraleState morale) =>
        new(a.MeleeSkill,DuelRules.Cohesion(cohesion),DuelRules.Fatigue(fatigue),DuelRules.Morale(morale),0,0,0,0,0);
}

public sealed class UnitLibrary(string directory)
{
    private string FileName(string id)
    {
        UnitTemplates.CheckId(id);
        return Path.Combine(directory,id+".json");
    }

    public RegimentArchetype[] Read(Action<string>? warning=null)
    {
        if (!Directory.Exists(directory)) return [];
        var units=new List<RegimentArchetype>();
        foreach (string file in Directory.EnumerateFiles(directory,"custom_*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                if (new FileInfo(file).Length>65536) throw new ArgumentException("Unit file exceeds 64 KB.");
                var unit=UnitTemplates.Import(File.ReadAllText(file));
                if (file!=FileName(unit.Id)) throw new ArgumentException("Filename must match template ID.");
                units.Add(unit);
            }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
            { warning?.Invoke(Path.GetFileName(file)+" — "+e.Message); }
        }
        return units.ToArray();
    }

    public void Save(RegimentArchetype unit)
    {
        string json=UnitTemplates.Export(unit);
        Directory.CreateDirectory(directory);
        string target=FileName(unit.Id),temp=target+".tmp";
        File.WriteAllText(temp,json);
        File.Move(temp,target,true);
    }
    public void Delete(string id) => File.Delete(FileName(id));
}
