namespace UnoRoadRash.Game;

public enum SceneryKind
{
    Pine,
    Oak,
    Bush,
    Rock,
    Pole,
    CurveSignLeft,
    CurveSignRight,
    Barn,
    Billboard,
    Cactus,
}

public sealed class Scenery
{
    public required SceneryKind Kind { get; init; }

    /// <summary>Lateral offset in road half-widths (|x| &gt; 1 is off the road).</summary>
    public required double Offset { get; init; }

    /// <summary>Visual width in world units.</summary>
    public double Width => Kind switch
    {
        SceneryKind.Pine => 520,
        SceneryKind.Oak => 640,
        SceneryKind.Bush => 360,
        SceneryKind.Rock => 420,
        SceneryKind.Pole => 60,
        SceneryKind.CurveSignLeft or SceneryKind.CurveSignRight => 300,
        SceneryKind.Barn => 1100,
        SceneryKind.Billboard => 1300,
        SceneryKind.Cactus => 260,
        _ => 300,
    };

    /// <summary>Width (world units) that wipes the rider out on contact; 0 means harmless.</summary>
    public double HitWidth => Kind switch
    {
        SceneryKind.Pine or SceneryKind.Oak => 140,
        SceneryKind.Rock => 380,
        SceneryKind.Pole => 60,
        SceneryKind.CurveSignLeft or SceneryKind.CurveSignRight => 80,
        SceneryKind.Barn => 1100,
        SceneryKind.Billboard => 1200,
        SceneryKind.Cactus => 120,
        _ => 0,
    };
}

public enum Marker
{
    None,
    Start,
    Finish,
}

public sealed class Segment
{
    public int Index { get; init; }
    public double Z1 { get; init; }
    public double Z2 { get; init; }
    public double Y1 { get; set; }
    public double Y2 { get; set; }
    public double Curve { get; init; }
    public bool Dark { get; init; }
    public Marker Marker { get; set; }
    public List<Scenery> Scenery { get; } = new();

    /// <summary>0 = forest, 1 = farmland, 2 = dry coast.</summary>
    public int Biome => (Index / 400) % 3;

    // Per-frame projection results (filled by the renderer).
    public double ScreenX1, ScreenY1, ScreenW1, Scale1;
    public double ScreenX2, ScreenY2, ScreenW2, Scale2;
    public double Clip;
    public bool Visible;
    public double Fog;
}

/// <summary>
/// A single country-road track built from eased curve and hill sections
/// (the classic "pseudo-3D" segment road).
/// </summary>
public sealed class Track
{
    public const double SegmentLength = 200;
    public const int RumbleLength = 3;

    public List<Segment> Segments { get; } = new();
    public int StartIndex { get; private set; }
    public int FinishIndex { get; private set; }
    public double StartZ => StartIndex * SegmentLength;
    public double FinishZ => FinishIndex * SegmentLength;
    public double Length => Segments.Count * SegmentLength;

    public Segment Find(double z)
    {
        var i = (int)Math.Floor(z / SegmentLength);
        return Segments[Math.Clamp(i, 0, Segments.Count - 1)];
    }

    public static Track BuildPacificCoast(int raceSegments, int runOff)
    {
        var t = new Track();
        var rng = new Random(1995);

        // Start straight and grid.
        t.AddStraight(60);
        t.StartIndex = 30;

        // Hand-tuned course; repeated sections give a ~1 minute race.
        while (t.Segments.Count < t.StartIndex + raceSegments + runOff)
        {
            t.AddCurve(Len.Medium, Curve.Medium, Hill.Low);
            t.AddHill(Len.Medium, Hill.Medium);
            t.AddSCurves();
            t.AddStraight(80);
            t.AddCurve(Len.Long, -Curve.Easy, Hill.Medium);
            t.AddBumps();
            t.AddCurve(Len.Medium, Curve.Hard, -Hill.Low);
            t.AddHill(Len.Long, -Hill.Medium);
            t.AddCurve(Len.Long, -Curve.Medium, 0);
            t.AddStraight(60);
            t.AddCurve(Len.Short, Curve.Hard, Hill.Low);
            t.AddCurve(Len.Short, -Curve.Hard, -Hill.Low);
            t.AddDownhillToEnd();
        }

        t.FinishIndex = t.StartIndex + raceSegments;
        t.Segments[t.StartIndex].Marker = Marker.Start;
        t.Segments[t.FinishIndex].Marker = Marker.Finish;

        t.PlaceScenery(rng);
        return t;
    }

    private static class Len { public const int Short = 25, Medium = 50, Long = 100; }
    private static class Curve { public const double Easy = 2, Medium = 4, Hard = 6; }
    private static class Hill { public const double Low = 20, Medium = 40, High = 60; }

    private double LastY => Segments.Count == 0 ? 0 : Segments[^1].Y2;

    private void AddSegment(double curve, double y)
    {
        var n = Segments.Count;
        Segments.Add(new Segment
        {
            Index = n,
            Z1 = n * SegmentLength,
            Z2 = (n + 1) * SegmentLength,
            Y1 = LastY,
            Y2 = y,
            Curve = curve,
            Dark = (n / RumbleLength) % 2 == 1,
        });
    }

    private void AddRoad(int enter, int hold, int leave, double curve, double hill)
    {
        var startY = LastY;
        var endY = startY + hill * SegmentLength;
        var total = enter + hold + leave;
        for (var n = 0; n < enter; n++)
            AddSegment(Ease.In(0, curve, (double)n / enter), Ease.InOut(startY, endY, (double)n / total));
        for (var n = 0; n < hold; n++)
            AddSegment(curve, Ease.InOut(startY, endY, (double)(enter + n) / total));
        for (var n = 0; n < leave; n++)
            AddSegment(Ease.InOut(curve, 0, (double)n / leave), Ease.InOut(startY, endY, (double)(enter + hold + n) / total));
    }

    private void AddStraight(int n) => AddRoad(n, n, n, 0, 0);
    private void AddHill(int n, double h) => AddRoad(n, n, n, 0, h);
    private void AddCurve(int n, double c, double h) => AddRoad(n, n, n, c, h);

    private void AddSCurves()
    {
        AddRoad(Len.Medium, Len.Medium, Len.Medium, -Curve.Easy, 0);
        AddRoad(Len.Medium, Len.Medium, Len.Medium, Curve.Medium, Hill.Medium);
        AddRoad(Len.Medium, Len.Medium, Len.Medium, Curve.Easy, -Hill.Low);
        AddRoad(Len.Medium, Len.Medium, Len.Medium, -Curve.Easy, Hill.Medium);
        AddRoad(Len.Medium, Len.Medium, Len.Medium, -Curve.Medium, -Hill.Medium);
    }

    private void AddBumps()
    {
        AddRoad(10, 10, 10, 0, 5);
        AddRoad(10, 10, 10, 0, -2);
        AddRoad(10, 10, 10, 0, -5);
        AddRoad(10, 10, 10, 0, 8);
        AddRoad(10, 10, 10, 0, 5);
        AddRoad(10, 10, 10, 0, -7);
        AddRoad(10, 10, 10, 0, 5);
        AddRoad(10, 10, 10, 0, -2);
    }

    private void AddDownhillToEnd()
    {
        AddRoad(100, 100, 100, -Curve.Easy, -LastY / SegmentLength);
    }

    private void PlaceScenery(Random rng)
    {
        void Add(int i, SceneryKind kind, double offset)
        {
            if (i >= 0 && i < Segments.Count)
                Segments[i].Scenery.Add(new Scenery { Kind = kind, Offset = offset });
        }

        // Billboards near the start.
        Add(StartIndex + 15, SceneryKind.Billboard, -1.9);
        Add(StartIndex + 60, SceneryKind.Billboard, 1.9);

        for (var i = 10; i < Segments.Count; i++)
        {
            var seg = Segments[i];
            var curve = seg.Curve;

            // Warning signs on the outside of curves as they begin.
            if (Math.Abs(curve) > 1.5 && Math.Abs(Segments[i - 1].Curve) <= 1.5 && i % 2 == 0)
            {
                var outside = curve > 0 ? -1.25 : 1.25;
                var kind = curve > 0 ? SceneryKind.CurveSignRight : SceneryKind.CurveSignLeft;
                Add(i, kind, outside);
                Add(i + 8, kind, outside);
                Add(i + 16, kind, outside);
            }

            // Telephone poles along the right shoulder.
            if (i % 20 == 0)
                Add(i, SceneryKind.Pole, 1.35);

            // Biome bands: forest / farmland / desert-ish coast.
            var band = seg.Biome;
            if (i % 6 == 0)
            {
                var side = rng.Next(2) == 0 ? -1 : 1;
                var offset = side * (1.6 + rng.NextDouble() * 3.5);
                var roll = rng.NextDouble();
                var kind = band switch
                {
                    0 => roll < 0.6 ? SceneryKind.Pine : roll < 0.85 ? SceneryKind.Oak : SceneryKind.Bush,
                    1 => roll < 0.4 ? SceneryKind.Oak : roll < 0.75 ? SceneryKind.Bush : roll < 0.95 ? SceneryKind.Rock : SceneryKind.Barn,
                    _ => roll < 0.45 ? SceneryKind.Cactus : roll < 0.8 ? SceneryKind.Rock : SceneryKind.Bush,
                };
                if (kind == SceneryKind.Barn)
                    offset = side * (2.4 + rng.NextDouble() * 2);
                Add(i, kind, offset);
            }

            if (band == 0 && i % 9 == 0)
                Add(i, SceneryKind.Pine, -(1.5 + rng.NextDouble() * 0.6));
        }
    }
}

public static class Ease
{
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
    public static double In(double a, double b, double t) => a + (b - a) * Math.Pow(t, 2);
    public static double InOut(double a, double b, double t) => a + (b - a) * ((-Math.Cos(t * Math.PI) / 2) + 0.5);
}
