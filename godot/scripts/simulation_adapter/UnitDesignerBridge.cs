using Godot;
using Quiberon.Simulation;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
using GDictionary=Godot.Collections.Dictionary;

// All filesystem access happens on explicit editor actions or catalogue open.
// Simulation jobs receive plain, validated definitions.
public partial class UnitDesignerBridge : RefCounted
{
    internal static UnitLibrary Library => new(ProjectSettings.GlobalizePath("user://units"));
    internal static RegimentArchetype[] ReadLibrary() => Library.Read(message=>GD.PushWarning(message));
    public string ErrorText { get; private set; }="";
    public string NewId() => UnitTemplates.NewId();

    private T Guard<T>(Func<T> action,T fallback)
    {
        ErrorText="";
        try { return action(); }
        catch(Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        { ErrorText=e.Message; return fallback; }
    }

    public string ListUnits() => Guard(()=>
    {
        var warnings=new List<string>();
        var units=Library.Read(warnings.Add);
        ErrorText=string.Join("\n",warnings);
        // Official units are normalized for the same company layout used in custom battles.
        var official=Archetypes.All.Select(a=>UnitTemplates.Copy(a,a.Id,a.DisplayName));
        return JsonSerializer.Serialize(official.Concat(units),ScenarioJson.Options);
    },"[]");

    public string Check(string json) => Guard(()=>UnitTemplates.Export(UnitTemplates.Import(json)),"");
    public bool Store(string json) => Guard(()=>{Library.Save(UnitTemplates.Import(json));return true;},false);
    public bool Remove(string id) => Guard(()=>{Library.Delete(id);return true;},false);

    public GDictionary Preview(string json,string formation) => Guard(()=>
    {
        var a=UnitTemplates.Import(json);
        var selected=Enum.Parse<Formation>(formation,true);
        var scenario=CombatScenarios.Get("scythemen-test:"+a.Id,[a]);
        scenario.Units[0]=scenario.Units[0] with {Formation=selected};
        var battle=scenario.Create();
        var u=battle.Snapshot().Units[0];
        static Vector3[] Models(MarchSoldierSnapshot[]? models,Vec2 origin) =>
            (models??[]).Select(m=>new Vector3((float)(m.Position.X-origin.X),(float)m.Facing,(float)(m.Position.Y-origin.Y))).ToArray();
        return new GDictionary {
            ["models"]=Models(u.MarchSoldiers,u.Position),["crew"]=Models(u.BatteryCrew,u.Position),
            ["companies"]=battle.InspectFighters(0).Select(r=>r.Company??-1).ToArray(),
            ["width"]=u.Width,["depth"]=u.Depth,["sections"]=u.Companies?.Length??0
        };
    },new GDictionary());

    public double[] Duel(string json,string against,double cohesion,double fatigue,int morale,
        double opposingCohesion,double opposingFatigue,int opposingMorale) => Guard(()=>
    {
        var odds=UnitTemplates.PreviewDuel(UnitTemplates.Import(json),UnitTemplates.Import(against),cohesion,fatigue,
            (MoraleState)morale,opposingCohesion,opposingFatigue,(MoraleState)opposingMorale);
        return new[]{odds.Self.Total,odds.Opponent.Total,odds.Chance,odds.CounterChance};
    },Array.Empty<double>());
}
