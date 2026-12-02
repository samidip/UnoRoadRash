using SkiaSharp;
using UnoRoadRash.Game;

namespace UnoRoadRash.Rendering;

/// <summary>
/// Procedural retro sprites: every bike, rider and roadside prop is drawn with
/// Skia primitives in local units (origin = bottom centre, negative Y is up).
/// </summary>
internal sealed class Painter : IDisposable
{
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKPath _path = new();
    private readonly SKFont _font = new(SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold), 100);

    public SKPaint Fill(uint color)
    {
        _fill.Shader = null;
        _fill.Color = new SKColor(color);
        return _fill;
    }

    public SKPaint Stroke(uint color, float width)
    {
        _stroke.Color = new SKColor(color);
        _stroke.StrokeWidth = width;
        return _stroke;
    }

    public SKPath Path()
    {
        _path.Reset();
        return _path;
    }

    public void Text(SKCanvas c, string text, float x, float y, float size, uint color, SKTextAlign align = SKTextAlign.Center)
    {
        _font.Size = size;
        c.DrawText(text, x, y, align, _font, Fill(color));
    }

    public static uint Shade(uint color, double factor)
    {
        var a = color & 0xFF000000;
        uint Ch(int shift) => (uint)Math.Clamp(((color >> shift) & 0xFF) * factor, 0, 255) << shift;
        return a | Ch(16) | Ch(8) | Ch(0);
    }

    public static uint Mix(uint a, uint b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        uint Ch(int shift) => (uint)Math.Round(((a >> shift) & 0xFF) * (1 - t) + ((b >> shift) & 0xFF) * t) << shift;
        return 0xFF000000 | Ch(16) | Ch(8) | Ch(0);
    }

    // ───────────────────────────── Bikes ─────────────────────────────

    /// <summary>Rear view of a rider on a bike, 100 units wide.</summary>
    public void DrawBike(SKCanvas c, Racer r, double time)
    {
        var look = r.Look;

        if (r.IsCrashed)
        {
            DrawCrash(c, look, r.CrashProgress, r.CrashSide);
            return;
        }

        // Shadow.
        c.DrawOval(0, -2, 50, 8, Fill(0x55000000));

        c.Save();
        // Engine vibration and lean into turns.
        var wobble = (float)(Math.Sin(time * 47 + r.Z * 0.01) * 0.8);
        c.Translate(0, wobble);
        c.RotateDegrees((float)(r.Lean * 13));

        DrawBikeFrame(c, look);
        DrawRiderUpright(c, look, r.KickDir, r.KickExtension);

        c.Restore();
    }

    private void DrawBikeFrame(SKCanvas c, in BikeLook look)
    {
        var dark = Shade(look.Bike, 0.6);

        // Rear tyre.
        c.DrawRoundRect(-12, -54, 24, 54, 7, 7, Fill(0xFF141414));
        for (var y = -48; y < -4; y += 9)
            c.DrawRect(-9, y, 18, 3, Fill(0xFF2B2B2B));

        // Exhaust on the right.
        c.DrawRoundRect(12, -52, 18, 13, 6, 6, Fill(0xFFB9BFC7));
        c.DrawRect(12, -47, 18, 3, Fill(0xFFE6EAEE));
        c.DrawOval(29, -45.5f, 3, 5, Fill(0xFF3B3F45));

        // Fender, taillight, plate.
        c.DrawRect(-19, -70, 38, 20, Fill(dark));
        c.DrawRoundRect(-10, -68, 20, 7, 2, 2, Fill(0xFFFF2A2A));
        c.DrawRect(-8, -60, 16, 8, Fill(0xFFF2F2F2));

        // Tank / side panels.
        c.DrawRoundRect(-31, -90, 62, 25, 9, 9, Fill(look.Bike));
        c.DrawRect(-31, -82, 62, 4, Fill(Shade(look.Bike, 1.35)));
        c.DrawRoundRect(-17, -97, 34, 11, 4, 4, Fill(0xFF141414));
    }

    private void DrawRiderUpright(SKCanvas c, in BikeLook look, int kickDir, double kick)
    {
        // Handlebars and mirrors sit in front of the rider.
        c.DrawLine(-47, -113, 47, -113, Stroke(0xFF8A9098, 4));
        c.DrawLine(-41, -113, -47, -130, Stroke(0xFF8A9098, 2.5f));
        c.DrawLine(41, -113, 47, -130, Stroke(0xFF8A9098, 2.5f));
        c.DrawCircle(-48, -132, 4.5f, Fill(0xFF22262B));
        c.DrawCircle(48, -132, 4.5f, Fill(0xFF22262B));

        // Legs (one may be lashing out in a kick).
        DrawLeg(c, look, -1, kickDir == -1 ? kick : 0);
        DrawLeg(c, look, 1, kickDir == 1 ? kick : 0);

        // The body twists away from the kick.
        var twist = (float)(kickDir * kick * -6);
        c.Save();
        c.Translate(twist, 0);

        // Arms to the grips (the kicking side swings wide for balance).
        var leftGrip = kickDir == -1 ? Lerp(new SKPoint(-41, -113), new SKPoint(-56, -128), kick) : new SKPoint(-41 - twist, -113);
        var rightGrip = kickDir == 1 ? Lerp(new SKPoint(41, -113), new SKPoint(56, -128), kick) : new SKPoint(41 - twist, -113);
        c.DrawLine(-22, -134, leftGrip.X, leftGrip.Y, Stroke(look.Jacket, 11));
        c.DrawLine(22, -134, rightGrip.X, rightGrip.Y, Stroke(look.Jacket, 11));
        c.DrawCircle(leftGrip, 6, Fill(0xFF101010));
        c.DrawCircle(rightGrip, 6, Fill(0xFF101010));

        // Torso.
        c.DrawRoundRect(-25, -143, 50, 56, 13, 13, Fill(look.Jacket));
        c.DrawRect(-25, -124, 50, 5, Fill(Shade(look.Jacket, 1.45)));
        c.DrawRect(-1.5f, -140, 3, 50, Fill(Shade(look.Jacket, 0.7)));
        c.DrawRect(-22, -92, 44, 6, Fill(0xFF1B1B1B));

        // Neck and helmet.
        c.DrawRect(-7, -146, 14, 7, Fill(0xFF1A1A1A));
        c.DrawCircle(0, -156, 16.5f, Fill(look.Helmet));
        c.DrawRoundRect(-3, -172, 6, 31, 3, 3, Fill(Shade(look.Helmet, 0.65)));
        c.DrawOval(-7, -163, 5, 3.5f, Fill(0x66FFFFFF));

        c.Restore();
    }

    private void DrawLeg(SKCanvas c, in BikeLook look, int side, double kick)
    {
        var hip = new SKPoint(side * 15, -95);
        var knee = Lerp(new SKPoint(side * 31, -82), new SKPoint(side * 52, -98), kick);
        var foot = Lerp(new SKPoint(side * 34, -60), new SKPoint(side * 88, -92), kick);

        var path = Path();
        path.MoveTo(hip);
        path.LineTo(knee);
        path.LineTo(foot);
        c.DrawPath(path, Stroke(look.Pants, 13));

        // Boot (bigger as it swings towards the camera-side).
        c.DrawCircle(foot, (float)(7 + kick * 3), Fill(0xFF0E0E0E));
        if (kick > 0.6)
        {
            // Impact streaks.
            var s = Stroke(0xCCFFFFFF, 2);
            c.DrawLine(foot.X + side * 14, foot.Y - 10, foot.X + side * 26, foot.Y - 16, s);
            c.DrawLine(foot.X + side * 15, foot.Y, foot.X + side * 29, foot.Y, s);
            c.DrawLine(foot.X + side * 14, foot.Y + 10, foot.X + side * 26, foot.Y + 16, s);
        }
    }

    private void DrawCrash(SKCanvas c, in BikeLook look, double t, int side)
    {
        // The bike slides away on its side...
        var fall = (float)Math.Min(1, t * 4);
        c.DrawOval(side * (float)(t * 50), -2, 70, 9, Fill(0x55000000));
        c.Save();
        c.Translate(side * (float)(t * 50), 0);
        c.RotateDegrees(side * 82 * fall);
        DrawBikeFrame(c, look);
        c.Restore();

        // ...while the rider tumbles down the road.
        var arc = (float)(Math.Sin(Math.Min(t / 0.55, 1) * Math.PI) * 90);
        var rx = side * (float)(35 + Math.Min(t, 0.7) * 170);
        c.Save();
        c.Translate(rx, -24 - arc);
        c.RotateDegrees(side * (float)(Math.Min(t, 0.7) * 720));
        c.DrawLine(-8, 18, -20, 42, Stroke(look.Pants, 12));
        c.DrawLine(8, 18, 22, 40, Stroke(look.Pants, 12));
        c.DrawLine(-18, -12, -34, 4, Stroke(look.Jacket, 10));
        c.DrawLine(18, -12, 34, 2, Stroke(look.Jacket, 10));
        c.DrawRoundRect(-20, -22, 40, 44, 11, 11, Fill(look.Jacket));
        c.DrawCircle(0, -36, 15, Fill(look.Helmet));
        c.Restore();
    }

    private static SKPoint Lerp(SKPoint a, SKPoint b, double t)
        => new((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t));

    // ───────────────────────────── Scenery ─────────────────────────────

    /// <summary>Draws a roadside prop in world units (origin = base centre).</summary>
    public void DrawScenery(SKCanvas c, Scenery s)
    {
        switch (s.Kind)
        {
            case SceneryKind.Pine: DrawPine(c); break;
            case SceneryKind.Oak: DrawOak(c); break;
            case SceneryKind.Bush: DrawBush(c); break;
            case SceneryKind.Rock: DrawRock(c); break;
            case SceneryKind.Pole: DrawPole(c); break;
            case SceneryKind.CurveSignLeft: DrawCurveSign(c, -1); break;
            case SceneryKind.CurveSignRight: DrawCurveSign(c, 1); break;
            case SceneryKind.Barn: DrawBarn(c); break;
            case SceneryKind.Billboard: DrawBillboard(c, s.Offset < 0); break;
            case SceneryKind.Cactus: DrawCactus(c); break;
        }
    }

    private void Triangle(SKCanvas c, float baseY, float halfWidth, float topY, float cx, uint color)
    {
        var p = Path();
        p.MoveTo(cx - halfWidth, baseY);
        p.LineTo(cx + halfWidth, baseY);
        p.LineTo(cx, topY);
        p.Close();
        c.DrawPath(p, Fill(color));
    }

    private void DrawPine(SKCanvas c)
    {
        c.DrawOval(0, -4, 220, 30, Fill(0x40000000));
        c.DrawRect(-38, -200, 76, 200, Fill(0xFF5B3A1E));
        uint dark = 0xFF1C5427, light = 0xFF2C7536;
        Triangle(c, -140, 260, -620, 0, dark);
        Triangle(c, -140, 130, -620, 130, light);
        Triangle(c, -430, 210, -860, 0, dark);
        Triangle(c, -430, 105, -860, 105, light);
        Triangle(c, -700, 150, -1120, 0, dark);
        Triangle(c, -700, 75, -1120, 75, light);
    }

    private void DrawOak(SKCanvas c)
    {
        c.DrawOval(0, -4, 280, 34, Fill(0x40000000));
        c.DrawRect(-46, -330, 92, 330, Fill(0xFF6A4424));
        c.DrawCircle(-180, -470, 175, Fill(0xFF2F6E25));
        c.DrawCircle(180, -470, 175, Fill(0xFF2F6E25));
        c.DrawCircle(0, -590, 260, Fill(0xFF3B8A2E));
        c.DrawCircle(-70, -660, 130, Fill(0xFF55A53C));
        c.DrawCircle(120, -520, 90, Fill(0xFF4A9934));
    }

    private void DrawBush(SKCanvas c)
    {
        c.DrawOval(-90, -70, 100, 70, Fill(0xFF2F6E1F));
        c.DrawOval(100, -60, 90, 60, Fill(0xFF2F6E1F));
        c.DrawOval(0, -95, 180, 95, Fill(0xFF3C8227));
        c.DrawOval(-40, -130, 80, 40, Fill(0xFF56A23A));
    }

    private void DrawRock(SKCanvas c)
    {
        var p = Path();
        p.MoveTo(-210, 0); p.LineTo(-185, -150); p.LineTo(-60, -235); p.LineTo(90, -210); p.LineTo(205, -105); p.LineTo(215, 0);
        p.Close();
        c.DrawPath(p, Fill(0xFF8D8A83));
        p = Path();
        p.MoveTo(20, 0); p.LineTo(90, -210); p.LineTo(205, -105); p.LineTo(215, 0);
        p.Close();
        c.DrawPath(p, Fill(0xFF6E6B65));
        p = Path();
        p.MoveTo(-185, -150); p.LineTo(-60, -235); p.LineTo(-30, -170);
        p.Close();
        c.DrawPath(p, Fill(0xFFB1AEA6));
    }

    private void DrawPole(SKCanvas c)
    {
        c.DrawRect(-28, -1350, 56, 1350, Fill(0xFF6B4A2B));
        c.DrawRect(-230, -1280, 460, 44, Fill(0xFF5A3D22));
        c.DrawRect(-210, -1320, 22, 40, Fill(0xFFDADADA));
        c.DrawRect(188, -1320, 22, 40, Fill(0xFFDADADA));
    }

    private void DrawCurveSign(SKCanvas c, int dir)
    {
        c.DrawRect(-18, -520, 36, 520, Fill(0xFF7C8088));
        c.DrawRect(-150, -800, 300, 290, Fill(0xFF141414));
        c.DrawRect(-135, -785, 270, 260, Fill(0xFFF2C230));
        var p = Path();
        p.MoveTo(-70 * dir, -735);
        p.LineTo(50 * dir, -655);
        p.LineTo(-70 * dir, -575);
        c.DrawPath(p, Stroke(0xFF141414, 48));
    }

    private void DrawBarn(SKCanvas c)
    {
        c.DrawOval(0, -4, 600, 50, Fill(0x40000000));
        c.DrawRect(-550, -620, 1100, 620, Fill(0xFFA8322D));
        c.DrawRect(80, -620, 470, 620, Fill(0xFF8E2925));
        var p = Path();
        p.MoveTo(-620, -600); p.LineTo(0, -980); p.LineTo(620, -600);
        p.Close();
        c.DrawPath(p, Fill(0xFF4E2A26));
        c.DrawRect(-190, -440, 380, 440, Fill(0xFF7A221F));
        var s = Stroke(0xFFF1EDE4, 26);
        c.DrawRect(-190, -440, 380, 440, s);
        c.DrawLine(-190, -440, 190, 0, s);
        c.DrawLine(190, -440, -190, 0, s);
        c.DrawRect(-90, -760, 180, 120, Fill(0xFFF1EDE4));
        c.DrawRect(-70, -742, 140, 84, Fill(0xFF2A1A18));
    }

    private void DrawBillboard(SKCanvas c, bool uno)
    {
        c.DrawRect(-500, -820, 50, 820, Fill(0xFF6B4A2B));
        c.DrawRect(450, -820, 50, 820, Fill(0xFF6B4A2B));
        c.DrawRect(-660, -1440, 1320, 660, Fill(0xFF1D1D2B));
        c.DrawRect(-630, -1410, 1260, 600, Fill(0xFFF7F7FB));
        if (uno)
        {
            // Uno Platform brand palette.
            c.DrawRect(-630, -1410, 315, 40, Fill(0xFF159BFF));
            c.DrawRect(-315, -1410, 315, 40, Fill(0xFF7A67F8));
            c.DrawRect(0, -1410, 315, 40, Fill(0xFF67E5AD));
            c.DrawRect(315, -1410, 315, 40, Fill(0xFFF85977));
            Text(c, "UNO PLATFORM", 0, -1110, 190, 0xFF242448);
            Text(c, "ONE CODEBASE  •  EVERY ROAD", 0, -930, 82, 0xFF7A67F8);
        }
        else
        {
            c.DrawRect(-630, -1410, 1260, 40, Fill(0xFFD7262E));
            Text(c, "RENDERED WITH SKIA", 0, -1110, 140, 0xFF242448);
            Text(c, "DESKTOP  •  60 FPS  •  NO BRAKES", 0, -930, 74, 0xFFD7262E);
        }
    }

    private void DrawCactus(SKCanvas c)
    {
        uint g = 0xFF4C8C3A, hi = 0xFF68A852;
        c.DrawOval(0, -4, 120, 20, Fill(0x40000000));
        c.DrawRoundRect(-45, -620, 90, 620, 45, 45, Fill(g));
        c.DrawRoundRect(-20, -600, 22, 560, 11, 11, Fill(hi));
        c.DrawRoundRect(-170, -430, 64, 220, 32, 32, Fill(g));
        c.DrawRect(-140, -270, 110, 56, Fill(g));
        c.DrawRoundRect(110, -520, 64, 240, 32, 32, Fill(g));
        c.DrawRect(30, -340, 110, 56, Fill(g));
    }

    /// <summary>Start / finish gantry spanning the road (world units, centred on the road).</summary>
    public void DrawBanner(SKCanvas c, Marker marker)
    {
        var span = (float)(RaceEngine.RoadWidth * 1.2);
        c.DrawRect(-span - 40, -1500, 80, 1500, Fill(0xFF3A3E45));
        c.DrawRect(span - 40, -1500, 80, 1500, Fill(0xFF3A3E45));
        c.DrawRect(-span, -1560, span * 2, 380, Fill(0xFF141414));

        // Checkered borders.
        const float sq = 60;
        for (var x = -span; x < span; x += sq)
        {
            var odd = (int)((x + span) / sq) % 2 == 0;
            c.DrawRect(x, -1560, sq, sq, Fill(odd ? 0xFFFFFFFF : 0xFF141414));
            c.DrawRect(x, -1240, sq, sq, Fill(odd ? 0xFF141414 : 0xFFFFFFFF));
        }

        Text(c, marker == Marker.Finish ? "FINISH" : "START", 0, -1290, 210, marker == Marker.Finish ? 0xFFF2C230 : 0xFFFFFFFF);
    }

    public void Dispose()
    {
        _fill.Dispose();
        _stroke.Dispose();
        _path.Dispose();
        _font.Dispose();
    }
}
