using Godot;
using Quiberon.Simulation;
using System;
using System.Text.Json;
using System.Threading;
using System.Linq;
using System.Threading.Tasks;

public partial class MatchupBridge : Node
{
    private Task<MatchupResult[]>? trial;
    private int completed;

    public void Start(string blue, int blueBehaviour, string red, int redBehaviour, double distance, string terrain, int runs, bool grouped = false,string draft="")
    {
        if (trial is { IsCompleted: false }) return;
        Interlocked.Exchange(ref completed, 0);
        var library=UnitDesignerBridge.ReadLibrary().Where(a=>a.Id==blue || a.Id==red).ToArray();
        trial = Task.Run(() =>
        {
            var templates=library;
            if (draft.Length>0)
            {
                var custom=UnitTemplates.Import(draft);
                templates=library.Where(a=>a.Id!=custom.Id).Append(custom).ToArray();
            }
            return MatchupTrial.Run(new(blue, (MatchupBehaviour)blueBehaviour),
            new(red, (MatchupBehaviour)redBehaviour), distance, terrain, runs,
            count => Interlocked.Exchange(ref completed, count),
            grouped ? InfantryMeleeMode.Grouped : InfantryMeleeMode.Exchanges,templates);
        });
    }

    public int GetCompleted() => Volatile.Read(ref completed);

    public string Poll()
    {
        if (trial is not { IsCompleted: true }) return "";
        return trial.IsCompletedSuccessfully
            ? JsonSerializer.Serialize(new { results = trial.Result }, ScenarioJson.Options)
            : JsonSerializer.Serialize(new { error = trial.Exception?.GetBaseException().Message ?? "Matchup interrupted." });
    }
}
