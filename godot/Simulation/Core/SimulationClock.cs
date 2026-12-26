using System.Diagnostics;
namespace Quiberon.Simulation;

/// <summary>Retains overload debt; never skips ticks or alters their duration.</summary>
public sealed class SimulationClock
{
    public BattleSimulation Battle { get; }
    public bool Playing { get; set; } = true;
    public double Speed { get; set; } = 1;
    public double Accumulator { get; private set; }
    public int MaxTicksPerAdvance { get; set; } = 16;
    public double Alpha { get; private set; }
    public int StepsLastAdvance { get; private set; }
    public int? ReplayPauseTick { get; set; }
    public double LastTickMilliseconds { get; private set; }
    public BattleSnapshot Previous { get; private set; }
    public BattleSnapshot Current { get; private set; }
    private readonly Action step;
    private readonly ReplayPlayer? replay;
    private bool Finished => Battle.Result != null || replay?.Finished == true;
    public SimulationClock(BattleSimulation battle, Action<BattleSimulation>? beforeTick = null)
    {
        Battle = battle;
        step = () => { beforeTick?.Invoke(battle); battle.Step(); };
        Previous = Current = battle.Snapshot();
    }
    // Both sessions own scheduling. Calling the ordinary Step again would skip a state.
    private SimulationClock(BattleSimulation battle, Action advanceSession, ReplayPlayer? player) : this(battle)
    { step = advanceSession; replay = player; }
    public static SimulationClock ForRecording(ReplayRecorder recorder) =>
        new(recorder.Battle, recorder.Step, null);
    public static SimulationClock ForPlayback(ReplayPlayer player) =>
        new(player.Battle, () => player.Step(), player);
    public void RefreshState() { Previous=Current=Battle.Snapshot(); }
    public int Advance(double realSeconds)
    {
        if (!double.IsFinite(realSeconds) || realSeconds < 0 || !double.IsFinite(Speed) || Speed < 0 || Speed > 10 || MaxTicksPerAdvance < 1) throw new ArgumentOutOfRangeException(nameof(realSeconds));
        StepsLastAdvance = 0;
        if (!Playing || Finished) return 0;
        Accumulator += realSeconds * Speed;
        while (Accumulator + 1e-12 >= Rules.Dt && StepsLastAdvance < MaxTicksPerAdvance)
        {
            Step(); Accumulator = Math.Max(0, Accumulator - Rules.Dt); StepsLastAdvance++;
            if (replay != null && ReplayPauseTick == Battle.Tick)
            {
                ReplayPauseTick = null;
                Playing = false;
                Accumulator = 0;
                Previous = Current;
                Alpha = 1;
                return StepsLastAdvance;
            }
            if(Finished){Playing=false;Alpha=1;return StepsLastAdvance;}
        }
        Alpha = Math.Clamp(Accumulator / Rules.Dt, 0, 1);
        return StepsLastAdvance;
    }
    private void Step()
    {
        Previous = Current; long start = Stopwatch.GetTimestamp(); step();
        LastTickMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Current = Battle.Snapshot();
    }
    public bool SingleStep()
    {
        if (Playing || Finished) return false;
        Step(); Alpha = 1; return true;
    }
}
