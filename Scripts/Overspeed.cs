using Godot;

// A pure step function, like BusController.IntegrateSpeed: it takes the speed, the posted limit
// and the time step, and returns the new state. Main calls it once a physics tick with
// PostedRoadLimit, the same value the HUD badge shows, and drives the HUD warning and the trip's
// SPEEDING stat from the result.
public readonly record struct OverspeedState(float OverDuration, float Peak, int Limit)
{
    // The HUD notice shows once the excess has held for a full second. The tolerance absorbs float
    // drift: sixty 1/60 s ticks add up to 0.9999997.
    public bool Warning => OverDuration >= .9999f;
}

public static class Overspeed
{
    public const float Threshold = 3f; // km/h over the posted limit before an excursion starts

    public static (OverspeedState State, bool EventStarted) Step(OverspeedState state, float kmh, int? postedLimit, float dt)
    {
        // Off the posted road nothing new is judged, but a live excursion still closes against the last known limit.
        if (postedLimit is null && state.OverDuration == 0) return (state, false);
        int limit = postedLimit ?? state.Limit;
        float excess = kmh - limit;
        // Once warned it stays one offence until the bus is back at the limit.
        if (excess <= (state.Warning ? 0 : Threshold)) return (default, false);
        if (postedLimit is null) return (state, false);
        var next = new OverspeedState(state.OverDuration + dt, Mathf.Max(state.Peak, excess), limit);
        return (next, next.Warning && !state.Warning);
    }
}
