namespace Quiberon.Simulation;

/// <summary>Independent magazine and shot clocks serviced by the regiment's fixed tick.</summary>
internal sealed class RepeatingFire(WeaponProfile weapon, int strength, int tick, int cycleTicks)
{
    private struct Rifle(int rounds, int readyAt)
    {
        public int Rounds = rounds;
        public int ReadyAt = readyAt;
    }

    private readonly Rifle[] rifles = CreateRifles(weapon.MagazineCapacity, strength, tick, cycleTicks);
    private int nextRifle;
    public int RoundsFired { get; private set; }
    public int LastEffectTick { get; set; } = int.MinValue / 2;

    private static Rifle[] CreateRifles(int capacity, int strength, int tick, int cycleTicks)
    {
        var rifles = new Rifle[strength];
        for (int i = 0; i < strength; i++)
            rifles[i] = new(capacity, tick + i * cycleTicks / strength);
        return rifles;
    }

    public (int Rounds, int Reloading, int NextReady) Advance(int strength, int tick)
    {
        int rounds = 0, reloading = 0, nextReady = int.MaxValue;
        for (int i = 0; i < strength; i++)
        {
            ref var rifle = ref rifles[i];
            if (rifle.Rounds == 0 && rifle.ReadyAt <= tick) rifle.Rounds = weapon.MagazineCapacity;
            rounds += rifle.Rounds;
            if (rifle.Rounds == 0) reloading++;
            nextReady = Math.Min(nextReady, rifle.ReadyAt);
        }
        return (rounds, reloading, strength > 0 ? Math.Max(0, nextReady - tick) : 0);
    }

    public int Fire(int strength, int tick, int cycle, int reload)
    {
        // The cap preserves stagger after a pause when many rifles become ready together.
        int limit = (strength + cycle - 1) / cycle;
        int shots = 0, checkedRifles = 0;
        int index = nextRifle % strength;
        while (checkedRifles < strength && shots < limit)
        {
            ref var rifle = ref rifles[index];
            index = (index + 1) % strength;
            checkedRifles++;
            if (rifle.Rounds == 0 || rifle.ReadyAt > tick) continue;
            rifle.Rounds--;
            rifle.ReadyAt = tick + (rifle.Rounds == 0 ? reload : cycle);
            shots++;
        }
        nextRifle = index;
        RoundsFired += shots;
        return shots;
    }
}
