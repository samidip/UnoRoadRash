namespace UnoRoadRash.Game;

public sealed class Racer
{
    public required string Name { get; init; }
    public required bool IsPlayer { get; init; }
    public required BikeLook Look { get; init; }

    /// <summary>World Z of the bike.</summary>
    public double Z { get; set; }

    /// <summary>Lateral position in road half-widths.</summary>
    public double X { get; set; }

    /// <summary>Lateral knock-back velocity (road half-widths per second).</summary>
    public double PushVelocity { get; set; }

    public double Speed { get; set; }
    public double Health { get; set; } = 100;

    /// <summary>Fraction of max speed this rival likes to cruise at.</summary>
    public double Skill { get; init; } = 0.85;
    public double TargetX { get; set; }
    public double LaneTimer { get; set; }
    public double AttackCooldown { get; set; }

    /// <summary>Steering lean, -1 (left) .. 1 (right), used for rendering.</summary>
    public double Lean { get; set; }

    /// <summary>Kick direction -1 left, 1 right, 0 none.</summary>
    public int KickDir { get; set; }
    public double KickTime { get; set; }
    public bool KickResolved { get; set; }

    /// <summary>Seconds remaining in a wipe-out; 0 when riding.</summary>
    public double CrashTime { get; set; }
    public int CrashSide { get; set; } = 1;

    public bool Finished { get; set; }
    public double FinishTime { get; set; }

    public bool IsCrashed => CrashTime > 0;
    public bool IsKicking => KickDir != 0;

    /// <summary>0..1..0 kick extension curve.</summary>
    public double KickExtension => IsKicking ? Math.Sin(Math.Clamp(KickTime / RaceEngine.KickDuration, 0, 1) * Math.PI) : 0;

    /// <summary>0 at wipe-out start .. 1 when back on the bike.</summary>
    public double CrashProgress => IsCrashed ? 1 - (CrashTime / RaceEngine.CrashDuration) : 0;
}

public readonly record struct BikeLook(uint Bike, uint Jacket, uint Helmet, uint Pants);
