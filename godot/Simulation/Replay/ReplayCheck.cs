using System.Security.Cryptography;
using System.Text.Json;

namespace Quiberon.Simulation;

/// <summary>Version 1 state projection. No rendered frames, wall-clock timers or runtime object hashes.</summary>
public sealed record ReplayCheck(int Tick, long Draws, string Hash, Dictionary<int,string> Units)
{
    public static ReplayCheck Capture(BattleSimulation battle)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        string Finish()
        {
            string digest = Convert.ToHexString(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
            buffer.SetLength(0);
            return digest;
        }
        var units = new Dictionary<int,string>();
        // BattleSimulation stores units in ascending ID order.
        foreach (var u in battle.Units)
        {
            WriteUnit(w, u);
            w.Write(battle.Mission?.Arrived(u.Id) ?? true);
            battle.March(u.Id)?.WriteReplayModels(w, battle.Tick - 1);
            units.Add(u.Id, Finish());
        }
        w.Write(battle.Seed);
        w.Write(battle.Tick);
        w.Write(battle.Random.Draws);
        foreach (var pair in units) { w.Write(pair.Key); w.Write(pair.Value); }
        w.Write(JsonSerializer.Serialize(battle.Ai.Armies, ReplayFile.Json));
        w.Write(JsonSerializer.Serialize(battle.ArmyCommanders, ReplayFile.Json));
        w.Write(JsonSerializer.Serialize(battle.Mission?.Objectives, ReplayFile.Json));
        w.Write(JsonSerializer.Serialize(battle.Result, ReplayFile.Json));
        foreach (var p in battle.Artillery.Snapshot())
        {
            w.Write(p.Id); w.Write(p.OwnerId); w.Write(p.Army); w.Write(p.Type);
            w.Write(p.Position.X); w.Write(p.Position.Y); w.Write(p.Height);
            w.Write(p.Velocity.X); w.Write(p.Velocity.Y); w.Write(p.VerticalSpeed);
            w.Write(p.Energy); w.Write(p.Bounces); w.Write(p.Age);
        }
        return new(battle.Tick, battle.Random.Draws, Finish(), units);
    }

    private static void WriteUnit(BinaryWriter w, Regiment u)
    {
        w.Write(u.Id); w.Write(u.Army); w.Write(u.Archetype.Id);
        w.Write(u.Strength); w.Write(u.Withdrawn); w.Write((int)u.State);
        w.Write(u.Morale); w.Write(u.Cohesion); w.Write(u.Fatigue); w.Write(u.SafeTime);
        w.Write(u.Position.X); w.Write(u.Position.Y); w.Write(u.Facing); w.Write(u.Speed);
        w.Write((int)u.Formation); w.Write((int?)u.NextFormation ?? -1); w.Write(u.TransitionLeft);
        w.Write(u.AboutTurnTicks); w.Write(u.AdvanceInFormation); w.Write(u.AdvanceByFire);
        w.Write(JsonSerializer.Serialize(u.Commander, ReplayFile.Json));
        w.Write(JsonSerializer.Serialize(u.Order, ReplayFile.Json));
        w.Write((int)u.Autonomy); w.Write(u.PlayerOrder); w.Write(u.AiNextDecision);
        w.Write(u.AiTarget ?? -1); w.Write(u.TargetId ?? -1); w.Write((int)u.CombatState);
        w.Write((int)u.CavalryState); w.Write((int)u.Gait); w.Write(u.PursuitId ?? -1);
        w.Write(u.CavalryTargetId ?? -1); w.Write(u.ChargeMomentum); w.Write(u.ChargeDistance);
        w.Write(u.ChargeCooldown); w.Write(u.ChargeSequence); w.Write(u.ChargeImpactedSequence);
        w.Write(u.InfantryCharging); w.Write(u.HoldFire); w.Write((int)u.Ammunition);
        w.Write(u.Limbered); w.Write(u.LimberLeft); w.Write(u.SetupLeft); w.Write(u.AvailableGuns);
        w.Write(u.ReloadLeft); w.Write(u.MagazineRounds); w.Write(u.ShotsFired);
        w.Write(u.Companies?.Length ?? 0);
        if (u.Companies != null)
            foreach (var c in u.Companies)
            {
                w.Write(c.Strength); w.Write(c.Position.X); w.Write(c.Position.Y); w.Write(c.Facing);
                w.Write(c.Cohesion); w.Write(c.Formed); w.Write(c.ReloadLeft); w.Write(c.AimTicks);
                w.Write(c.TargetId ?? -1); w.Write(c.MeleeTargetId ?? -1);
            }
    }

    internal void Verify(BattleSimulation battle, int? lastGood)
    {
        var actual = Capture(battle);
        var changed = Units.Keys.Union(actual.Units.Keys)
            .Where(id => Units.GetValueOrDefault(id) != actual.Units.GetValueOrDefault(id)).Order().ToArray();
        if (Tick == actual.Tick && Draws == actual.Draws && Hash == actual.Hash && changed.Length == 0) return;
        throw new InvalidDataException($"Replay diverged at check {Tick}, last matching check {lastGood?.ToString() ?? "none"}. " +
            $"Changed regiments [{string.Join(", ", changed)}]. RNG draws expected {Draws}, actual {actual.Draws}.");
    }
}

internal sealed partial class FlexibleMarch
{
    internal void WriteReplayModels(BinaryWriter w, int tick)
    {
        void WriteFighters(Soldier[] models)
        {
            w.Write(models.Length);
            foreach (var s in models)
            {
                w.Write(s.Identity); w.Write(s.Company); w.Write(s.Position.X); w.Write(s.Position.Y); w.Write(s.Facing);
                w.Write(s.MeleeOpponent == null ? -1 : s.OpponentRegiment);
                w.Write(s.MeleeOpponent?.Identity ?? -1); w.Write(s.FightStarted); w.Write(s.ExchangeTick);
            }
        }
        WriteFighters(soldiers);
        if (crewIdentities != null)
        {
            // Guns march independently. Read the actual crew positions as well as any active duels.
            var crew = BatteryCrew() ?? [];
            w.Write(crew.Length);
            foreach (var s in crew)
            {
                w.Write(s.Identity); w.Write(s.Position.X); w.Write(s.Position.Y); w.Write(s.Facing);
            }
            WriteFighters(crewFront ?? []);
        }
        w.Write(Activities(tick));
    }

    internal IEnumerable<FighterActivity> ReplayActivity(int tick)
    {
        // The F4 palette is indexed by original identity, including holes left by casualties.
        if (!unit.Active) yield break;
        var states = Activities(tick);
        IEnumerable<int> survivors = crewIdentities ?? soldiers.Select(s => s.Identity);
        foreach (int id in survivors)
            yield return (uint)id < states.Length ? (FighterActivity)states[id] : FighterActivity.None;
    }

    internal IEnumerable<int> ReplayOpponents()
    {
        if (!unit.Active) yield break;
        var models = crewIdentities == null ? soldiers : crewFront;
        if (models != null)
            foreach (var s in models)
                if (s.MeleeOpponent != null && (crewIdentities == null || crewIdentities.Contains(s.Identity)))
                    yield return s.OpponentRegiment;
    }
}
