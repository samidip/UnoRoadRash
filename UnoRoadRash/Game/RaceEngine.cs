namespace UnoRoadRash.Game;

public sealed class InputState
{
    public bool Left;
    public bool Right;
    public bool Brake;
    public bool KickLeft;
    public bool KickRight;
}

public enum RacePhase
{
    Countdown,
    Racing,
    Finished,
}

/// <summary>
/// All race simulation: player physics, rival AI, kicks, crashes and standings.
/// Units follow the classic pseudo-3D racer: Z is distance along the road,
/// X is lateral position in road half-widths.
/// </summary>
public sealed class RaceEngine
{
    public const double RoadWidth = 2000;
    public const double CameraHeight = 1000;
    public const double FieldOfView = 100;
    public static readonly double CameraDepth = 1 / Math.Tan(FieldOfView / 2 * Math.PI / 180);
    public static readonly double PlayerZOffset = CameraHeight * CameraDepth;

    public const double MaxSpeed = 10000;
    public const double TopMph = 155;
    public const double Accel = MaxSpeed / 4;
    public const double Braking = -MaxSpeed;
    public const double OffRoadDecel = -MaxSpeed / 2;
    public const double OffRoadLimit = MaxSpeed / 4;
    public const double Centrifugal = 0.3;

    public const double BikeWidth = 260;
    public const double KickDuration = 0.42;
    public const double CrashDuration = 2.6;
    public const double CountdownSeconds = 3;

    /// <summary>Race length in segments, tuned for roughly a one-minute race.</summary>
    public const int RaceSegments = 2850;

    private static readonly string[] RivalNames = ["Axel", "Moxie", "Dax", "Jinx", "Rook", "Bruno", "Vex"];

    private static readonly BikeLook[] RivalLooks =
    [
        new(0xFF2E7DD7, 0xFF2B2B2B, 0xFFF2C230, 0xFF30343C),
        new(0xFFF2C230, 0xFF8B2FC9, 0xFFEFEFEF, 0xFF262A33),
        new(0xFF1FA35B, 0xFF6B4423, 0xFF1FA35B, 0xFF3B4A6B),
        new(0xFFEFEFEF, 0xFFD94A8C, 0xFF151515, 0xFF202020),
        new(0xFFFF7A1A, 0xFF34495E, 0xFFFF7A1A, 0xFF1D2A38),
        new(0xFF6C6C6C, 0xFF7A1F1F, 0xFF3D3D3D, 0xFF2A2F3A),
        new(0xFF19B5C9, 0xFF141414, 0xFFE8442E, 0xFF3A3A3A),
    ];

    private readonly Random _rng = new();
    private double _countdown;

    public RaceEngine()
    {
        Track = Track.BuildPacificCoast(RaceSegments, runOff: 400);
        Player = new Racer
        {
            Name = "You",
            IsPlayer = true,
            Look = new BikeLook(0xFFD7262E, 0xFF1A1A1A, 0xFFD7262E, 0xFF2D3E66),
        };
        Reset();
    }

    public Track Track { get; }
    public Racer Player { get; }
    public List<Racer> Rivals { get; } = new();
    public InputState Input { get; } = new();

    public RacePhase Phase { get; private set; }
    public double RaceTime { get; private set; }
    public int Knockouts { get; private set; }
    public int FinishPlace { get; private set; }

    public string Message { get; private set; } = "";
    public double MessageTime { get; private set; }

    /// <summary>Accumulated horizontal sky scroll for parallax backgrounds.</summary>
    public double SkyOffset { get; private set; }

    /// <summary>Camera Z (distance along the road).</summary>
    public double CameraZ => Player.Z - PlayerZOffset;

    public int RacerCount => Rivals.Count + 1;
    public double CountdownRemaining => _countdown;

    public double Progress => Math.Clamp((Player.Z - Track.StartZ) / (Track.FinishZ - Track.StartZ), 0, 1);

    public int Place
    {
        get
        {
            if (Player.Finished)
                return FinishPlace;
            var ahead = 0;
            foreach (var r in Rivals)
                if (r.Finished || r.Z > Player.Z)
                    ahead++;
            return ahead + 1;
        }
    }

    /// <summary>Closest rival within striking range, for the rival health readout.</summary>
    public Racer? NearestRival
    {
        get
        {
            Racer? best = null;
            var bestDist = 1600.0;
            foreach (var r in Rivals)
            {
                var d = Math.Abs(r.Z - Player.Z);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = r;
                }
            }
            return best;
        }
    }

    public void Reset()
    {
        Phase = RacePhase.Countdown;
        _countdown = CountdownSeconds;
        RaceTime = 0;
        Knockouts = 0;
        FinishPlace = 0;
        SkyOffset = 0;
        Message = "";
        MessageTime = 0;

        ResetRacer(Player, Track.StartZ - 150, 0);

        Rivals.Clear();
        for (var i = 0; i < RivalNames.Length; i++)
        {
            var row = i / 2;
            var x = i % 2 == 0 ? -0.45 : 0.45;
            var rival = new Racer
            {
                Name = RivalNames[i],
                IsPlayer = false,
                Look = RivalLooks[i],
                Skill = 0.8 + 0.16 * (RivalNames.Length - 1 - i) / (RivalNames.Length - 1) + _rng.NextDouble() * 0.02,
            };
            ResetRacer(rival, Track.StartZ + 250 + row * 380 + (i % 2) * 90, x);
            rival.TargetX = x;
            rival.LaneTimer = 1 + _rng.NextDouble() * 3;
            rival.AttackCooldown = 2 + _rng.NextDouble() * 3;
            Rivals.Add(rival);
        }
    }

    private static void ResetRacer(Racer r, double z, double x)
    {
        r.Z = z;
        r.X = x;
        r.Speed = 0;
        r.Health = 100;
        r.PushVelocity = 0;
        r.KickDir = 0;
        r.KickTime = 0;
        r.CrashTime = 0;
        r.Lean = 0;
        r.Finished = false;
        r.FinishTime = 0;
    }

    public void Update(double dt)
    {
        dt = Math.Min(dt, 1 / 20.0);

        if (MessageTime > 0)
            MessageTime -= dt;

        if (Phase == RacePhase.Countdown)
        {
            _countdown -= dt;
            if (_countdown <= 0)
            {
                Phase = RacePhase.Racing;
                Show("GO!", 1.0);
            }
            return;
        }

        if (Phase == RacePhase.Racing)
            RaceTime += dt;

        UpdatePlayer(dt);
        foreach (var r in Rivals)
            UpdateRival(r, dt);

        ResolveContacts();
        UpdateFinish();
    }

    private void Show(string text, double seconds = 1.2)
    {
        Message = text;
        MessageTime = seconds;
    }

    private void UpdatePlayer(double dt)
    {
        var p = Player;
        var segment = Track.Find(p.Z);
        var speedPercent = p.Speed / MaxSpeed;

        UpdateKick(p, dt);

        if (p.IsCrashed)
        {
            UpdateCrash(p, dt);
            Input.KickLeft = Input.KickRight = false;
        }
        else
        {
            // After the flag, coast to a stop hands-free.
            var finished = Phase == RacePhase.Finished;
            var left = !finished && Input.Left;
            var right = !finished && Input.Right;

            var dx = dt * 2 * speedPercent;
            if (left)
                p.X -= dx;
            else if (right)
                p.X += dx;

            p.Lean = Approach(p.Lean, left ? -1 : right ? 1 : 0, dt * 5);

            p.X -= dx * speedPercent * segment.Curve * Centrifugal;

            // Throttle is automatic: the bike always pulls unless you brake.
            if (finished)
                p.Speed += Braking * 0.4 * dt;
            else if (Input.Brake)
                p.Speed += Braking * dt;
            else
                p.Speed += Accel * (1.15 - speedPercent * 0.5) * dt;

            if (Math.Abs(p.X) > 1 && p.Speed > OffRoadLimit)
                p.Speed += OffRoadDecel * dt;

            // Kick presses are latched so a quick tap is never lost; one queued kick
            // fires as soon as the current one finishes.
            if (!finished && !p.IsKicking && (Input.KickLeft || Input.KickRight))
            {
                StartKick(p, Input.KickLeft ? -1 : 1);
                Input.KickLeft = Input.KickRight = false;
            }

            CheckSceneryCollision(p, segment);
        }

        ApplyPush(p, dt);
        p.X = Math.Clamp(p.X, -3.2, 3.2);
        p.Speed = Math.Clamp(p.Speed, 0, MaxSpeed);
        p.Z = Math.Min(p.Z + p.Speed * dt, Track.Length - 400 * Track.SegmentLength / 2);

        SkyOffset += segment.Curve * speedPercent * dt * 0.12;
    }

    private void CheckSceneryCollision(Racer p, Segment segment)
    {
        if (Math.Abs(p.X) <= 1)
            return;

        var half = BikeWidth / 2 / RoadWidth;
        foreach (var s in segment.Scenery)
        {
            if (s.HitWidth <= 0)
                continue;
            if (Math.Abs(p.X - s.Offset) < half + s.HitWidth / 2 / RoadWidth)
            {
                Crash(p, Math.Sign(p.X - s.Offset) is 0 ? 1 : Math.Sign(p.X - s.Offset));
                p.Speed *= 0.3;
                Show("WIPEOUT!");
                return;
            }
        }
    }

    private void UpdateRival(Racer r, double dt)
    {
        UpdateKick(r, dt);

        if (r.IsCrashed)
        {
            UpdateCrash(r, dt);
        }
        else
        {
            // Mild rubber-banding keeps the pack around the player.
            var gap = Player.Z - r.Z;
            var rubber = 1 + Math.Clamp(gap / 30000, -0.12, 0.14);
            var desired = r.Finished ? MaxSpeed * 0.35 : r.Skill * MaxSpeed * rubber;
            if (Phase == RacePhase.Finished && !r.Finished)
                desired = r.Skill * MaxSpeed;
            if (Math.Abs(r.X) > 1)
                desired = Math.Min(desired, OffRoadLimit * 1.5);

            r.Speed = Approach(r.Speed, desired, (r.Speed < desired ? Accel * 0.9 : -Braking * 0.5) * dt);

            // Lane wandering, with a tendency to ride up next to the player.
            r.LaneTimer -= dt;
            var dz = r.Z - Player.Z;
            var nearPlayer = Math.Abs(dz) < 900 && !Player.IsCrashed && Phase == RacePhase.Racing;
            if (r.LaneTimer <= 0)
            {
                r.LaneTimer = 1.5 + _rng.NextDouble() * 3;
                r.TargetX = nearPlayer && _rng.NextDouble() < 0.6
                    ? Math.Clamp(Player.X + (r.X < Player.X ? -0.22 : 0.22), -0.8, 0.8)
                    : -0.75 + _rng.NextDouble() * 1.5;
            }

            var before = r.X;
            r.X = Approach(r.X, r.TargetX, dt * 0.45);
            var moved = (r.X - before) / Math.Max(dt, 1e-6);
            r.Lean = Approach(r.Lean, Math.Clamp(moved * 2.5, -1, 1), dt * 4);

            // Throw a kick at the player when alongside.
            r.AttackCooldown -= dt;
            var sideGap = Player.X - r.X;
            if (nearPlayer && !r.IsKicking && r.AttackCooldown <= 0 &&
                Math.Abs(dz) < 320 && Math.Abs(sideGap) > 0.04 && Math.Abs(sideGap) < 0.4 &&
                _rng.NextDouble() < dt * 2.2)
            {
                StartKick(r, Math.Sign(sideGap));
                r.AttackCooldown = 1.6 + _rng.NextDouble() * 2.5;
            }

            if (Math.Abs(r.X) > 1.35)
            {
                Crash(r, Math.Sign(r.X));
                if (Math.Abs(dz) < 3000)
                    Show($"{r.Name.ToUpperInvariant()} HIT THE DIRT!");
            }
        }

        ApplyPush(r, dt);
        r.X = Math.Clamp(r.X, -2.2, 2.2);
        r.Speed = Math.Max(0, r.Speed);
        r.Z = Math.Min(r.Z + r.Speed * dt, Track.Length - 400 * Track.SegmentLength / 2);
    }

    private static void StartKick(Racer r, int dir)
    {
        r.KickDir = dir;
        r.KickTime = 0;
        r.KickResolved = false;
    }

    private void UpdateKick(Racer r, double dt)
    {
        if (!r.IsKicking)
            return;

        r.KickTime += dt;
        if (!r.KickResolved && r.KickTime >= KickDuration * 0.45)
        {
            r.KickResolved = true;
            if (!r.IsCrashed)
                ResolveKick(r);
        }
        if (r.KickTime >= KickDuration)
        {
            r.KickDir = 0;
            r.KickTime = 0;
        }
    }

    private void ResolveKick(Racer attacker)
    {
        var dir = attacker.KickDir;
        Racer? target = null;
        var best = double.MaxValue;

        IEnumerable<Racer> candidates = attacker.IsPlayer ? Rivals : [Player];
        foreach (var c in candidates)
        {
            if (c.IsCrashed)
                continue;
            var dz = Math.Abs(c.Z - attacker.Z);
            var side = (c.X - attacker.X) * dir;
            if (dz < 380 && side > 0.02 && side < 0.45 && dz + side * 1000 < best)
            {
                best = dz + side * 1000;
                target = c;
            }
        }

        if (target is null)
            return;

        var damage = attacker.IsPlayer ? 22 + _rng.Next(14) : 9 + _rng.Next(7);
        target.Health -= damage;
        target.PushVelocity += dir * (attacker.IsPlayer ? 1.5 : 1.1);
        target.Speed *= attacker.IsPlayer ? 0.9 : 0.95;

        if (attacker.IsPlayer)
        {
            if (target.Health <= 0)
            {
                Crash(target, dir);
                Knockouts++;
                Show($"{target.Name.ToUpperInvariant()} WIPED OUT!", 1.5);
            }
            else
            {
                Show("WHAM!", 0.6);
            }
        }
        else
        {
            if (target.Health <= 0)
            {
                Crash(target, dir);
                Show($"WASTED BY {attacker.Name.ToUpperInvariant()}!", 1.6);
            }
            else
            {
                Show($"{attacker.Name.ToUpperInvariant()} KICKS!", 0.7);
            }
        }
    }

    private static void Crash(Racer r, int side)
    {
        r.CrashTime = CrashDuration;
        r.CrashSide = side == 0 ? 1 : side;
        r.KickDir = 0;
        r.PushVelocity = side * 1.2;
    }

    private static void UpdateCrash(Racer r, double dt)
    {
        r.Speed = Math.Max(0, r.Speed - MaxSpeed * 1.4 * dt);
        r.CrashTime -= dt;
        r.Lean = 0;
        if (r.CrashTime <= 0)
        {
            r.CrashTime = 0;
            r.Health = 100;
            r.PushVelocity = 0;
            r.X = Math.Clamp(r.X, -0.8, 0.8);
            r.TargetX = r.X;
        }
    }

    private static void ApplyPush(Racer r, double dt)
    {
        r.X += r.PushVelocity * dt;
        r.PushVelocity *= Math.Exp(-5 * dt);
    }

    /// <summary>Body contact: bikes bump and trade a little paint instead of overlapping.</summary>
    private void ResolveContacts()
    {
        var p = Player;
        if (p.IsCrashed)
            return;

        var width = BikeWidth / RoadWidth * 0.9;
        foreach (var r in Rivals)
        {
            if (r.IsCrashed)
                continue;
            var dz = r.Z - p.Z;
            var dx = r.X - p.X;
            if (Math.Abs(dz) < 140 && Math.Abs(dx) < width)
            {
                if (dz > 0 && p.Speed > r.Speed)
                {
                    p.Speed = r.Speed * 0.92;
                    p.Z = r.Z - 140;
                }
                else if (dz < 0 && r.Speed > p.Speed)
                {
                    r.Speed = p.Speed * 0.92;
                    r.Z = p.Z - 140;
                }

                var sign = dx >= 0 ? 1 : -1;
                p.PushVelocity -= sign * 0.35;
                r.PushVelocity += sign * 0.35;
            }
        }
    }

    private void UpdateFinish()
    {
        foreach (var r in Rivals)
        {
            if (!r.Finished && r.Z >= Track.FinishZ)
            {
                r.Finished = true;
                r.FinishTime = RaceTime;
            }
        }

        if (!Player.Finished && Player.Z >= Track.FinishZ)
        {
            Player.Finished = true;
            Player.FinishTime = RaceTime;
            FinishPlace = 1 + Rivals.Count(r => r.Finished);
            Phase = RacePhase.Finished;
            Show(FinishPlace == 1 ? "YOU WIN!" : "FINISH!", 3);
        }
    }

    private static double Approach(double value, double target, double step)
    {
        step = Math.Abs(step);
        return value < target ? Math.Min(value + step, target) : Math.Max(value - step, target);
    }
}
