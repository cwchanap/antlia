using Godot;

// A pure step function, like BusController.IntegrateSpeed: it takes the speed, the posted limit
// and the time step, and returns the new state. Main calls it once a physics tick with
// PostedRoadLimit, the same value the HUD badge shows, and drives the HUD warning and the trip's
// SPEEDING stat from the result.
public readonly record struct OverspeedState(float OverDuration, float Peak)
{
    // The HUD notice shows once the excess has held for a full second.
    public bool Warning => OverDuration >= 1f;
}

public static class Overspeed
{
    public const float Threshold = 3f; // km/h over the posted limit before an excursion starts

    public static (OverspeedState State, bool EventEnded) Step(OverspeedState state, float kmh, int? postedLimit, float dt)
    {
        if (postedLimit is not int limit) return (state, false); // no known posting: nothing is judged
        if (kmh - limit > Threshold)
            return (new OverspeedState(state.OverDuration + dt, Mathf.Max(state.Peak, kmh - limit)), false);
        return (default, state.Warning); // a confirmed warning ending counts as one event
    }
}
