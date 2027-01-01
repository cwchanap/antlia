using Godot;
using System;
using System.Collections.Generic;

// One drivable service line: joined centreline points, the bus lane offset and source street per point.
public sealed class RoutePath
{
    public readonly List<Vector3> Points = new();
    public readonly List<float> Along = new(), Lanes = new();
    public readonly List<string> Streets = new();
    public readonly List<(float Distance, int Direction, string Street)> Turns = new();
    public float Length => Along.Count == 0 ? 0 : Along[^1];

    // Service routes pass their plan distance, so stops sit where Tools/import_bus_routes.py measured them.
    public void Add(Vector3 point, float lane, string street, float? along = null)
    {
        if (Points.Count > 0 && point.DistanceTo(Points[^1]) < .01f) return;
        Along.Add(along ?? (Points.Count == 0 ? 0 : Along[^1] + point.DistanceTo(Points[^1])));
        Points.Add(point); Lanes.Add(lane); Streets.Add(street);
    }

    private int Segment(float distance)
    {
        int index = Along.BinarySearch(Mathf.Clamp(distance, 0, Length));
        if (index < 0) index = ~index - 1;
        return Math.Clamp(index, 0, Points.Count - 2);
    }

    private static Vector3 Right(Vector3 a, Vector3 b) => new Vector3(b.X - a.X, 0, b.Z - a.Z).Normalized().Cross(Vector3.Up);

    private Vector3 Raw(float distance)
    {
        int i = Segment(distance);
        float t = Mathf.Clamp((distance - Along[i]) / Mathf.Max(Along[i + 1] - Along[i], .001f), 0, 1);
        return Points[i].Lerp(Points[i + 1], t);
    }

    // Government centrelines jog a few metres sideways through junctions. Service routes run on a
    // reference line averaged over ±8 m, with its normal from a 20 m chord, so a 15 m lane offset stays smooth.
    private readonly List<(Vector3 Centre, Vector3 Right)> _smooth = new();
    private const float SmoothStep = 2.5f;

    public void Smooth(List<(float At, float Limit)> kerbTurns)
    {
        _smooth.Clear();
        var centres = new List<Vector3>();
        for (float d = 0; d <= Length + SmoothStep; d += SmoothStep)
            centres.Add((Raw(d - 8) + Raw(d - 4) + Raw(d) + Raw(d + 4) + Raw(d + 8)) / 5);
        Ease(centres, kerbTurns);
        for (int i = 0; i < centres.Count; i++)
        {
            var chord = centres[Math.Min(i + 4, centres.Count - 1)] - centres[Math.Max(i - 4, 0)];
            _smooth.Add((centres[i], new Vector3(chord.X, 0, chord.Z).Normalized().Cross(Vector3.Up)));
        }
    }

    // Averaging still leaves junction corners tighter than a bus can turn: ease them out to a 12 m radius.
    private static void Ease(List<Vector3> centres, List<(float At, float Limit)> kerbTurns)
    {
        const float radius = 12;
        var averaged = centres.ToArray();
        for (int pass = 0, moved = 1; moved > 0 && pass < 500; pass++)
        {
            moved = 0;
            for (int i = 1; i < centres.Count - 1; i++)
            {
                Vector3 before = centres[i] - centres[i - 1], after = centres[i + 1] - centres[i];
                float turn = Mathf.Abs(new Vector2(before.X, before.Z).AngleTo(new(after.X, after.Z)));
                if (turn <= (before.Length() + after.Length()) / 2 / radius) continue;
                var middle = (centres[i - 1] + centres[i + 1]) / 2;
                middle.Y = centres[i].Y;
                if (middle.DistanceSquaredTo(centres[i]) < .0001f) continue;
                centres[i] = middle;
                moved++;
            }
        }

        // If easing cuts more than a turning diameter from a bend, it can
        // skip a whole loop. Keep the averaged line between its fixed ends.
        int start = 0;
        float saved = 0, shift = 0;
        for (int i = 1; i < centres.Count; i++)
        {
            saved += averaged[i].DistanceTo(averaged[i - 1]) - centres[i].DistanceTo(centres[i - 1]);
            shift = Mathf.Max(shift, centres[i].DistanceTo(averaged[i]));
            if (centres[i] != averaged[i]) continue;
            if (saved > 2 * radius)
                for (int j = start + 1; j < i; j++) centres[j] = averaged[j];
            else
            {
                // Scale the bend once to the tightest kerb so its ends still meet smoothly.
                float limit = shift;
                foreach (var (at, turnLimit) in kerbTurns)
                    if (at >= start * SmoothStep && at < i * SmoothStep) limit = Mathf.Min(limit, turnLimit);
                if (shift > limit)
                {
                    float blend = 1 - limit / shift;
                    for (int j = start + 1; j < i; j++) centres[j] = centres[j].Lerp(averaged[j], blend);
                }
            }
            saved = shift = 0;
            start = i;
        }
    }

    public Vector3 At(float distance, float lateral = 0)
    {
        if (_smooth.Count == 0)
        {
            int i = Segment(distance);
            return Raw(distance) + Right(Points[i], Points[i + 1]) * lateral;
        }
        float at = Mathf.Clamp(distance, 0, Length) / SmoothStep;
        int k = Math.Min((int)at, _smooth.Count - 2);
        float u = at - k;
        var (c0, r0) = _smooth[k]; var (c1, r1) = _smooth[k + 1];
        return c0.Lerp(c1, u) + r0.Lerp(r1, u).Normalized() * lateral;
    }

    public float BaseLane(float distance)
    {
        int i = Segment(distance);
        float t = Mathf.Clamp((distance - Along[i]) / Mathf.Max(Along[i + 1] - Along[i], .001f), 0, 1);
        return Mathf.Lerp(Lanes[i], Lanes[i + 1], t);
    }

    public string StreetAt(float distance) => Streets[Segment(distance)];
    public Vector3 Forward(float distance) => (At(distance + 2) - At(distance - 2)).Normalized();
    public float Heading(float distance) => Mathf.Atan2(-Forward(distance).X, -Forward(distance).Z);

    // Height joins plan distance so a deep tunnel never projects onto the street above it.
    // A distance window keeps routes that cross or repeat their own roads on the right pass. A facing
    // leaves out segments that run against it: a road driven both ways has one centreline for both.
    public (float Distance, float Lateral, float Gap) Project(Vector3 position, float from = 0, float to = float.MaxValue, Vector3 facing = default)
    {
        float best = float.MaxValue, along = 0, lateral = 0;
        int count = _smooth.Count > 0 ? _smooth.Count : Points.Count;
        int Index(float d) => _smooth.Count > 0 ? Math.Clamp((int)(Mathf.Clamp(d, 0, Length) / SmoothStep), 0, count - 2) : Segment(d);
        for (int i = Index(from), last = Index(to); i <= last; i++)
        {
            var a = _smooth.Count > 0 ? _smooth[i].Centre : Points[i];
            var b = _smooth.Count > 0 ? _smooth[i + 1].Centre : Points[i + 1];
            var delta = b - a;
            var flat = new Vector3(delta.X, 0, delta.Z);
            if (flat.Dot(facing) < 0) continue;
            var offset = new Vector3(position.X - a.X, 0, position.Z - a.Z);
            float t = Mathf.Clamp(offset.Dot(flat) / Mathf.Max(flat.LengthSquared(), .0001f), 0, 1);
            var side = offset - flat * t;
            float height = position.Y - Mathf.Lerp(a.Y, b.Y, t);
            float score = side.LengthSquared() + height * height;
            if (score >= best) continue;
            best = score;
            along = _smooth.Count > 0 ? (i + t) * SmoothStep : Along[i] + (Along[i + 1] - Along[i]) * t;
            lateral = side.Dot(_smooth.Count > 0 ? _smooth[i].Right.Lerp(_smooth[i + 1].Right, t).Normalized() : Right(a, b));
        }
        return (Mathf.Min(along, Length), lateral, Mathf.Sqrt(best));
    }

    // Junction turns: chord headings 10-35 m either side differ by over 40 degrees; centreline jogs cancel out.
    private float Chord(float from, float to) { var d = At(to) - At(from); return Mathf.Atan2(-d.X, -d.Z); }

    public void FindTurns()
    {
        Turns.Clear();
        float start = -1, peak = 0, sharpest = 0;
        for (float d = 35; d <= Length - 35; d += 2.5f)
        {
            float change = Mathf.AngleDifference(Chord(d - 35, d - 10), Chord(d + 10, d + 35));
            if (Mathf.Abs(change) > Mathf.DegToRad(40))
            {
                if (start < 0) { start = d; sharpest = 0; }
                if (Mathf.Abs(change) > Mathf.Abs(sharpest)) { sharpest = change; peak = d; }
            }
            else if (start >= 0)
            {
                Turns.Add((peak, Math.Sign(sharpest), StreetAt(Mathf.Min(Length, peak + 25))));
                start = -1;
            }
        }
    }

    public (float Distance, int Direction, string Street)? NextTurn(float distance, float range)
    {
        foreach (var turn in Turns)
            if (turn.Distance > distance - 4 && turn.Distance < distance + range) return turn;
        return null;
    }
}
