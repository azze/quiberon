namespace Quiberon.Simulation;

internal sealed partial class FlexibleMarch
{
    private enum Phase { Direct, Detour, Flow, Pivot, Align }
    private Phase phase;
    private bool inFormation = true;
    private bool pivotOnArrival;
    private int pivotTicks;
    private double pivotHeading;
    private double directDistance;
    private double directProgress;

    public MarchDestinationSnapshot? PreviewAboutFace() =>
        inFormation ? Preview(unit.Position, unit.Facing + Math.PI) : null;

    private bool TryPlanDirect(Vec2[] slots)
    {
        for (int i = 0; i < soldiers.Length; i++)
            if (!Clear(soldiers[i].Position, slots[i])) return false;

        // The longest route sets a common completion time. Check swept pair spacing once
        // for the synchronized straight paths.
        for (int i = 0; i < soldiers.Length; i++)
        for (int j = 0; j < i; j++)
        {
            var start = soldiers[i].Position - soldiers[j].Position;
            var change = (slots[i] - slots[j]) - start;
            if (DistanceToSegmentSquared(Vec2.Zero, start, change) < SoldierSpacing * SoldierSpacing)
                return false;
        }

        directDistance = 0;
        directProgress = 0;
        for (int i = 0; i < soldiers.Length; i++)
        {
            var soldier = soldiers[i];
            soldier.Start = soldier.Position;
            soldier.Path = [slots[i]];
            directDistance = Math.Max(directDistance, (slots[i] - soldier.Start).Length);
        }
        phase = Phase.Direct;
        unit.Navigation.Status = "Walking to the ordered slots";
        return true;
    }

    private void StepDirect(Vec2 target, double stride, double lossPerMetre)
    {
        directProgress = Math.Min(directDistance, directProgress + stride);
        double fraction = directDistance > 0 ? directProgress / directDistance : 1;
        var before = unit.Position;
        var centre = Vec2.Zero;
        foreach (var soldier in soldiers)
        {
            var goal = soldier.Path[0];
            var remaining = (goal - soldier.Position).Length;
            var next = fraction >= 1 ? goal : soldier.Start + (goal - soldier.Start) * fraction;
            if ((next - soldier.Position).LengthSquared > 1e-16)
                FaceWhileWalking(soldier, next, remaining);
            else if (!pivotOnArrival) TurnSoldier(soldier, facing);
            soldier.Position = next;
            centre += next;
        }
        unit.Position = fraction >= 1 ? target : centre / soldiers.Length;
        var step = unit.Position - before;
        unit.Velocity = step / Rules.Dt;
        unit.Speed = unit.Velocity.Value.Length;
        if (unit.Speed > 1e-8) ApplyMarchCost(step.Length, lossPerMetre, 0);
        if (fraction >= 1) ReachFinalSlots();
    }

    private void ReachFinalSlots()
    {

        if (pivotOnArrival)
        {
            inFormation = false;
            BeginPivot();
            return;
        }

        inFormation = true;
        unit.Facing = facing;
        phase = Phase.Align;
        unit.Navigation.Status = "Settling into the ordered slots";
        StepAlign();
    }

    private void BeginPivot()
    {
        phase = Phase.Pivot;
        pivotTicks = MovementSystem.AboutTurnDuration(unit);
        unit.AboutTurnTicks = pivotTicks;
        pivotHeading = Vec2.AngleDelta(0, unit.Facing + Math.PI);
        unit.Navigation.Status = "About-face in place";
    }

    private void StepPivot()
    {
        double heading = unit.Order.Kind == OrderKind.AboutTurn ? pivotHeading : facing;
        double turn = Math.PI / MovementSystem.AboutTurnDuration(unit);
        foreach (var soldier in soldiers) TurnSoldier(soldier, heading, turn);
        unit.AboutTurnTicks = --pivotTicks;
        if (pivotTicks > 0) return;

        if (unit.Order.Kind == OrderKind.AboutTurn)
        {
            unit.Facing = pivotHeading;
            unit.Order = new(OrderKind.Hold, Facing: unit.Facing);
            unit.Autonomy = AutonomyMode.Hold;
            planned = unit.Order;
            destination = null;
            unit.Navigation.Status = "Holding after about-face";
            Destination = null;
            formed = inFormation;
            return;
        }

        unit.Facing = facing;
        inFormation = true;
        phase = Phase.Align;
        StepAlign();
    }

    private static void TurnSoldier(Soldier soldier, double heading, double turn = 3 * Rules.Dt) =>
        soldier.Facing += Math.Clamp(Vec2.AngleDelta(soldier.Facing, heading), -turn, turn);

    private void FaceWhileWalking(Soldier soldier, Vec2 next, double remaining)
    {
        double heading = Vec2.AngleTo(soldier.Position, next);
        if (!pivotOnArrival)
        {
            // Begin facing into the line as each soldier finishes their own approach.
            double blend = 1 - Math.Clamp(remaining / 3.5, 0, 1);
            heading += Vec2.AngleDelta(heading, facing) * blend;
        }
        TurnSoldier(soldier, heading);
    }

    private void StepAlign()
    {
        bool aligned = true;
        foreach (var soldier in soldiers)
        {
            double heading = unit.UsesCompanies ? DressHeading(soldier.Company, facing) : facing;
            TurnSoldier(soldier, heading);
            aligned &= Math.Abs(Vec2.AngleDelta(soldier.Facing, heading)) < 1e-8;
        }
        if (!aligned) return;
        if (unit.UsesCompanies && unit.Order.Kind == OrderKind.AboutTurn)
        {
            unit.Order = new(OrderKind.Hold, Facing: unit.Facing);
            unit.Autonomy = AutonomyMode.Hold;
            planned = unit.Order;
        }
        Destination = null;
        formed = true;
        unit.Navigation.Status = "Formation restored";
        Recover();
    }

    private void ApplyMarchCost(double travel, double lossPerMetre, double disorder, bool localLoss = false)
    {
        if (!CavalrySystem.UsesGaits(unit, rules)) unit.Fatigue = Math.Min(100, unit.Fatigue + Rules.Dt * .025);
        unit.TerrainLoss = lossPerMetre * travel / Rules.Dt + disorder * .55;
        if (!localLoss) unit.AdjustCohesion(-unit.TerrainLoss * Rules.Dt);
        if (unit.TerrainLoss < 1e-6) Recover();
    }
}
