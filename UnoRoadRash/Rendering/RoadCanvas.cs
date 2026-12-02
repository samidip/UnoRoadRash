using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using UnoRoadRash.Game;
using Windows.Foundation;

namespace UnoRoadRash.Rendering;

/// <summary>
/// Pseudo-3D road renderer drawing straight onto Uno's Skia surface.
/// Segments are projected front-to-back (so hills can occlude the road behind them),
/// then sprites are painted back-to-front, and finally the player's bike.
/// </summary>
public sealed class RoadCanvas : SKCanvasElement
{
    private const int DrawDistance = 240;
    private const double FogDensity = 4.5;

    private const uint SkyTop = 0xFF2F6FC8;
    private const uint SkyHorizon = 0xFFBFE3F5;
    private const uint FogColor = 0xFFC9E2EC;

    private static readonly (uint Light, uint Dark)[] GrassByBiome =
    [
        (0xFF4E9A2E, 0xFF45892A),
        (0xFF86A83C, 0xFF7A9C35),
        (0xFFD2B77E, 0xFFC6A970),
    ];

    private readonly Painter _painter = new();
    private readonly SKPaint _sky = new() { IsAntialias = false };
    private readonly SKPath _poly = new();
    private readonly List<Racer> _drawList = new();
    private float _skyHeight = -1;

    public RaceEngine? Engine { get; set; }

    /// <summary>Wall-clock seconds, used for idle animation.</summary>
    public double Time { get; set; }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        var w = (float)area.Width;
        var h = (float)area.Height;
        if (Engine is null || w < 2 || h < 2)
            return;

        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, w, h));

        DrawBackground(canvas, w, h, Engine.SkyOffset);
        DrawRoad(canvas, w, h, Engine);

        canvas.Restore();
    }

    // ───────────────────────────── Background ─────────────────────────────

    private void DrawBackground(SKCanvas c, float w, float h, double skyOffset)
    {
        var horizon = h * 0.52f;

        if (Math.Abs(_skyHeight - horizon) > 0.5f)
        {
            _skyHeight = horizon;
            _sky.Shader?.Dispose();
            _sky.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(0, horizon),
                [new SKColor(SkyTop), new SKColor(SkyHorizon)], SKShaderTileMode.Clamp);
        }
        c.DrawRect(0, 0, w, horizon + 2, _sky);
        c.DrawRect(0, horizon, w, h - horizon, _painter.Fill(FogColor));

        // Sun and clouds.
        c.DrawCircle(w * 0.78f, h * 0.14f, h * 0.05f, _painter.Fill(0x55FFF6D0));
        c.DrawCircle(w * 0.78f, h * 0.14f, h * 0.032f, _painter.Fill(0xFFFFF4C4));
        DrawClouds(c, w, h, skyOffset * 0.35);

        DrawRidge(c, w, horizon, h * 0.2f, skyOffset * 0.6, 0xFF7088AA, 3, 1.3);
        DrawRidge(c, w, horizon, h * 0.11f, skyOffset * 1.0, 0xFF5A7F8E, 5, 0.8);
        DrawRidge(c, w, horizon, h * 0.06f, skyOffset * 1.6, 0xFF4A7A3C, 7, 0.6);
    }

    private void DrawClouds(SKCanvas c, float w, float h, double offset)
    {
        var period = w * 1.6;
        for (var i = 0; i < 6; i++)
        {
            var baseX = i * period / 6 - offset * w;
            var x = (float)(((baseX % period) + period) % period - w * 0.2);
            var y = h * (0.08f + (i % 3) * 0.06f);
            var s = h * (0.035f + (i % 2) * 0.015f);
            var paint = _painter.Fill(0xE6FFFFFF);
            c.DrawOval(x, y, s * 2.4f, s * 0.8f, paint);
            c.DrawOval(x - s, y + s * 0.2f, s * 1.3f, s * 0.6f, paint);
            c.DrawOval(x + s * 0.9f, y - s * 0.3f, s * 1.2f, s * 0.75f, paint);
        }
    }

    /// <summary>Periodic mountain/hill silhouette that scrolls with the road's curvature.</summary>
    private void DrawRidge(SKCanvas c, float w, float baseY, float amplitude, double offset, uint color, int frequency, double periodScale)
    {
        var period = w * periodScale;
        var shift = offset * w;
        _poly.Reset();
        _poly.MoveTo(0, baseY + 2);
        for (float x = 0; x <= w + 8; x += 8)
        {
            var u = (x + shift) / period * Math.PI * 2;
            var n = 0.55 + 0.25 * Math.Sin(u * frequency) + 0.13 * Math.Sin(u * frequency * 2 + 1.7) + 0.07 * Math.Sin(u * frequency * 5 + 0.4);
            _poly.LineTo(x, baseY - (float)(n * amplitude));
        }
        _poly.LineTo(w + 8, baseY + 2);
        _poly.Close();
        c.DrawPath(_poly, _painter.Fill(color));
    }

    // ───────────────────────────── Road ─────────────────────────────

    private void DrawRoad(SKCanvas c, float w, float h, RaceEngine e)
    {
        var track = e.Track;
        var segLen = Track.SegmentLength;
        var cameraZ = e.CameraZ;

        var baseSeg = track.Find(cameraZ);
        var basePercent = (cameraZ % segLen) / segLen;
        var playerSeg = track.Find(e.Player.Z);
        var playerPercent = (e.Player.Z % segLen) / segLen;
        var playerY = Ease.Lerp(playerSeg.Y1, playerSeg.Y2, playerPercent);
        var cameraY = playerY + RaceEngine.CameraHeight;
        var cameraX = e.Player.X * RaceEngine.RoadWidth;

        double maxY = h;
        double x = 0;
        var dx = -(baseSeg.Curve * basePercent);
        var last = Math.Min(baseSeg.Index + DrawDistance, track.Segments.Count - 1);
        var depth = RaceEngine.CameraDepth;

        for (var i = baseSeg.Index; i <= last; i++)
        {
            var seg = track.Segments[i];
            var n = i - baseSeg.Index;
            var d = (double)n / DrawDistance;
            seg.Fog = 1 - 1 / Math.Exp(d * d * FogDensity);

            var cz1 = seg.Z1 - cameraZ;
            var cz2 = seg.Z2 - cameraZ;
            Project(x - cameraX, seg.Y1 - cameraY, cz1, w, h, out seg.ScreenX1, out seg.ScreenY1, out seg.ScreenW1, out seg.Scale1);
            Project(x + dx - cameraX, seg.Y2 - cameraY, cz2, w, h, out seg.ScreenX2, out seg.ScreenY2, out seg.ScreenW2, out seg.Scale2);
            x += dx;
            dx += seg.Curve;

            seg.Clip = maxY;
            seg.Visible = cz1 > depth;
            if (cz1 <= depth || seg.ScreenY2 >= seg.ScreenY1 || seg.ScreenY2 >= maxY)
                continue;

            c.Save();
            c.ClipRect(new SKRect(0, 0, w, (float)maxY));
            DrawSegment(c, w, seg);
            c.Restore();

            maxY = seg.ScreenY2;
        }

        DrawSprites(c, w, h, e, baseSeg.Index, last);
        DrawPlayer(c, w, h, e);
    }

    private static void Project(double camX, double camY, double camZ, float w, float h, out double sx, out double sy, out double sw, out double scale)
    {
        scale = RaceEngine.CameraDepth / Math.Max(camZ, 1);
        sx = w / 2 + scale * camX * w / 2;
        sy = h / 2 - scale * camY * h / 2;
        sw = scale * RaceEngine.RoadWidth * w / 2;
    }

    private void DrawSegment(SKCanvas c, float w, Segment seg)
    {
        var fog = seg.Fog;
        var grass = GrassByBiome[seg.Biome];
        uint Fogged(uint color) => Painter.Mix(color, FogColor, fog);

        float x1 = (float)seg.ScreenX1, y1 = (float)seg.ScreenY1, w1 = (float)seg.ScreenW1;
        float x2 = (float)seg.ScreenX2, y2 = (float)seg.ScreenY2, w2 = (float)seg.ScreenW2;

        var grassPaint = _painter.Fill(Fogged(seg.Dark ? grass.Dark : grass.Light));
        grassPaint.IsAntialias = false;
        c.DrawRect(0, y2, w, y1 - y2 + 1, grassPaint);
        grassPaint.IsAntialias = true;

        // Gravel shoulder, rumble strips, then asphalt.
        float s1 = w1 * 1.18f, s2 = w2 * 1.18f;
        Quad(c, x1 - s1, y1, x1 + s1, y1, x2 + s2, y2, x2 - s2, y2, Fogged(seg.Dark ? 0xFF8C7A5C : 0xFF9A876A));

        float r1 = w1 / 9, r2 = w2 / 9;
        var rumble = Fogged(seg.Dark ? 0xFFC8102E : 0xFFEDEDED);
        Quad(c, x1 - w1 - r1, y1, x1 - w1, y1, x2 - w2, y2, x2 - w2 - r2, y2, rumble);
        Quad(c, x1 + w1 + r1, y1, x1 + w1, y1, x2 + w2, y2, x2 + w2 + r2, y2, rumble);

        Quad(c, x1 - w1, y1, x1 + w1, y1, x2 + w2, y2, x2 - w2, y2, Fogged(seg.Dark ? 0xFF5E6064 : 0xFF66686D));

        if (seg.Marker != Marker.None)
        {
            // Checkered line across the road.
            const int cols = 10;
            for (var k = 0; k < cols; k++)
            {
                float a = k / (float)cols, b = (k + 1) / (float)cols;
                var ym = (y1 + y2) / 2;
                float L(float xs, float ws, float t) => xs - ws + ws * 2 * t;
                var xm = (x1 + x2) / 2;
                var wm = (w1 + w2) / 2;
                Quad(c, L(x1, w1, a), y1, L(x1, w1, b), y1, L(xm, wm, b), ym, L(xm, wm, a), ym, Fogged(k % 2 == 0 ? 0xFFFFFFFF : 0xFF141414));
                Quad(c, L(xm, wm, a), ym, L(xm, wm, b), ym, L(x2, w2, b), y2, L(x2, w2, a), y2, Fogged(k % 2 == 0 ? 0xFF141414 : 0xFFFFFFFF));
            }
        }
        else if (!seg.Dark)
        {
            // Dashed centre line plus solid edge lines.
            float l1 = w1 / 40, l2 = w2 / 40;
            var paint = Fogged(0xFFF3F3F3);
            Quad(c, x1 - l1, y1, x1 + l1, y1, x2 + l2, y2, x2 - l2, y2, paint);
        }

        float e1 = w1 * 0.9f, e2 = w2 * 0.9f, t1 = w1 / 60, t2 = w2 / 60;
        var edge = Fogged(0xFFDADADA);
        Quad(c, x1 - e1 - t1, y1, x1 - e1 + t1, y1, x2 - e2 + t2, y2, x2 - e2 - t2, y2, edge);
        Quad(c, x1 + e1 - t1, y1, x1 + e1 + t1, y1, x2 + e2 + t2, y2, x2 + e2 - t2, y2, edge);
    }

    private void Quad(SKCanvas c, float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy, uint color)
    {
        _poly.Reset();
        _poly.MoveTo(ax, ay);
        _poly.LineTo(bx, by);
        _poly.LineTo(cx, cy);
        _poly.LineTo(dx, dy);
        _poly.Close();
        // Hard edges: anti-aliased strips would leave hairline seams between segments.
        var paint = _painter.Fill(color);
        paint.IsAntialias = false;
        c.DrawPath(_poly, paint);
        paint.IsAntialias = true;
    }

    // ───────────────────────────── Sprites ─────────────────────────────

    private void DrawSprites(SKCanvas c, float w, float h, RaceEngine e, int first, int last)
    {
        var track = e.Track;
        var segLen = Track.SegmentLength;

        for (var i = last; i >= first; i--)
        {
            var seg = track.Segments[i];
            if (!seg.Visible)
                continue;

            var clip = (float)seg.Clip;
            c.Save();
            c.ClipRect(new SKRect(0, 0, w, clip));

            var k = seg.Scale1 * w / 2; // pixels per world unit at this depth

            if (seg.Marker != Marker.None)
            {
                c.Save();
                c.Translate((float)seg.ScreenX1, (float)seg.ScreenY1);
                c.Scale((float)k);
                _painter.DrawBanner(c, seg.Marker);
                c.Restore();
            }

            foreach (var s in seg.Scenery)
            {
                if (s.Width * k < 1.5)
                    continue;
                var sx = seg.ScreenX1 + k * s.Offset * RaceEngine.RoadWidth;
                if (sx + s.Width * k < 0 || sx - s.Width * k > w)
                    continue;
                c.Save();
                c.Translate((float)sx, (float)seg.ScreenY1);
                c.Scale((float)k);
                _painter.DrawScenery(c, s);
                c.Restore();
            }

            // Rivals riding through this segment, farthest first.
            _drawList.Clear();
            foreach (var r in e.Rivals)
                if (track.Find(r.Z).Index == i)
                    _drawList.Add(r);
            _drawList.Sort((a, b) => b.Z.CompareTo(a.Z));

            foreach (var r in _drawList)
            {
                var p = (r.Z % segLen) / segLen;
                var scale = Ease.Lerp(seg.Scale1, seg.Scale2, p);
                var rk = scale * w / 2;
                var rx = Ease.Lerp(seg.ScreenX1, seg.ScreenX2, p) + rk * r.X * RaceEngine.RoadWidth;
                var ry = Ease.Lerp(seg.ScreenY1, seg.ScreenY2, p);
                var artScale = (float)(rk * RaceEngine.BikeWidth / 100);
                if (artScale < 0.04f)
                    continue;

                c.Save();
                c.Translate((float)rx, (float)ry);
                c.Scale(artScale);
                _painter.DrawBike(c, r, Time);
                if (artScale > 0.35f && !r.IsCrashed)
                    DrawNameTag(c, r);
                c.Restore();
            }

            c.Restore();
        }
    }

    private void DrawNameTag(SKCanvas c, Racer r)
    {
        c.DrawRoundRect(-34, -214, 68, 22, 6, 6, _painter.Fill(0xAA101018));
        var health = (float)Math.Clamp(r.Health / 100, 0, 1);
        c.DrawRect(-30, -196, 60, 3, _painter.Fill(0xFF3A3A3A));
        c.DrawRect(-30, -196, 60 * health, 3, _painter.Fill(health > 0.5 ? 0xFF67E5AD : health > 0.25 ? 0xFFF2C230 : 0xFFF85977));
        _painter.Text(c, r.Name.ToUpperInvariant(), 0, -199, 13, 0xFFFFFFFF);
    }

    private void DrawPlayer(SKCanvas c, float w, float h, RaceEngine e)
    {
        var p = e.Player;
        var k = w / 2 / RaceEngine.CameraHeight;
        var artScale = (float)(k * RaceEngine.BikeWidth / 100);

        // Rattle over the rough when off the tarmac.
        var bounce = Math.Abs(p.X) > 1 && p.Speed > 0 ? Math.Sin(Time * 60) * 3 : 0;

        c.Save();
        c.Translate(w / 2, (float)(h - 6 + bounce));
        c.Scale(artScale);
        _painter.DrawBike(c, p, Time);
        c.Restore();
    }
}
