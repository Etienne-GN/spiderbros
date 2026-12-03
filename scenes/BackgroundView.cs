using Godot;

namespace SpiderBros;

// Screen-space backdrop behind the world: sky gradient, two parallax silhouette layers
// (grass stalks, wood fibre or honeycomb depending on the theme), fog bands and
// drifting spores/embers. A CanvasLayer keeps it behind everything.
public partial class BackgroundView : Node2D
{
    public LevelTheme? Theme { get; set; }
    public Vector2 CameraPos { get; set; }

    private float _time;

    public override void _Process(double delta)
    {
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Theme == null) return;
        Vector2 size = GetViewportRect().Size;

        const int bands = 32;
        for (int i = 0; i < bands; i++)
        {
            float t = i / (float)(bands - 1);
            DrawRect(new Rect2(0, size.Y * i / bands, size.X, size.Y / bands + 1), Theme.SkyTop.Lerp(Theme.SkyBottom, t * t));
        }

        if (Theme == LevelTheme.Hive)
        {
            DrawHoneycomb(size, 0.08f, 46f, Theme.FarSilhouette);
            DrawFog(size, 0.55f);
            DrawHoneycomb(size, 0.18f, 80f, Theme.NearSilhouette);
        }
        else if (Theme == LevelTheme.Log)
        {
            DrawFibres(size, 0.08f, Theme.FarSilhouette, 26f);
            DrawFog(size, 0.6f);
            DrawFibres(size, 0.2f, Theme.NearSilhouette, 60f);
        }
        else
        {
            DrawStalks(size, 0.07f, Theme.FarSilhouette, 0.55f, 9f, 61);
            DrawFog(size, 0.5f);
            DrawStalks(size, 0.18f, Theme.NearSilhouette, 0.8f, 16f, 17);
        }
        DrawFog(size, 0.85f);
        DrawMotes(size);
    }

    private void DrawFog(Vector2 size, float y)
    {
        for (int i = 0; i < 6; i++)
        {
            var c = Theme!.Fog;
            c.A *= 1f - i / 6f;
            DrawRect(new Rect2(0, size.Y * y - i * 18, size.X, 36 + i * 36), c);
        }
    }

    // A jungle of tall grass blades: tapered, curved, swaying slowly. Seen from an
    // insect's height, each blade is a tree.
    private void DrawStalks(Vector2 size, float parallax, Color c, float height, float width, int seed)
    {
        float off = CameraPos.X * parallax * 3f;
        float spacing = width * 3.2f;
        int first = Mathf.FloorToInt(off / spacing) - 2;
        int count = Mathf.CeilToInt(size.X / spacing) + 5;
        for (int k = first; k < first + count; k++)
        {
            uint h = (uint)(k * 2654435761u ^ (uint)seed * 40503u);
            float x = k * spacing - off + (h % 17);
            float bladeH = size.Y * height * (0.55f + (h >> 5) % 45 / 100f);
            float w = width * (0.6f + (h >> 9) % 6 / 10f);
            float bend = (((h >> 13) % 200) / 100f - 1f) * bladeH * 0.35f + Mathf.Sin(_time * 0.5f + k * 0.7f) * 5f;
            const int segs = 10;
            var pts = new Vector2[segs * 2 + 2];
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float cx = x + bend * t * t;
                float y = size.Y - bladeH * t;
                float half = w * 0.5f * (1f - t * 0.92f);
                pts[i] = new Vector2(cx - half, y);
                pts[segs * 2 + 1 - i] = new Vector2(cx + half, y);
            }
            DrawColoredPolygon(pts, c);
        }
    }

    // Vertical wood grain for the inside of the log.
    private void DrawFibres(Vector2 size, float parallax, Color c, float width)
    {
        float off = CameraPos.X * parallax * 3f;
        float spacing = width * 2.2f;
        int first = Mathf.FloorToInt(off / spacing) - 1;
        for (int k = first; k < first + Mathf.CeilToInt(size.X / spacing) + 3; k++)
        {
            uint h = (uint)(k * 2654435761u);
            float x = k * spacing - off;
            float w = width * (0.5f + (h % 50) / 100f);
            var pts = new List<Vector2>();
            for (int s = 0; s <= 12; s++)
            {
                float y = size.Y * s / 12f;
                pts.Add(new Vector2(x + Mathf.Sin(y * 0.01f + k) * 10f, y));
            }
            for (int s = 12; s >= 0; s--)
            {
                float y = size.Y * s / 12f;
                pts.Add(new Vector2(x + w + Mathf.Sin(y * 0.012f + k * 1.3f) * 10f, y));
            }
            DrawColoredPolygon(pts.ToArray(), c);
        }
    }

    // Wax honeycomb walls.
    private void DrawHoneycomb(Vector2 size, float parallax, float r, Color c)
    {
        float ox = CameraPos.X * parallax * 3f, oy = CameraPos.Y * parallax;
        float w = r * Mathf.Sqrt(3f), hgt = r * 1.5f;
        int r0 = Mathf.FloorToInt(oy / hgt) - 1, c0 = Mathf.FloorToInt(ox / w) - 1;
        for (int row = r0; row < r0 + Mathf.CeilToInt(size.Y / hgt) + 3; row++)
        for (int col = c0; col < c0 + Mathf.CeilToInt(size.X / w) + 3; col++)
        {
            var center = new Vector2(col * w + (row & 1) * w / 2 - ox, row * hgt - oy);
            var pts = new Vector2[7];
            for (int i = 0; i < 7; i++)
            {
                float a = Mathf.Pi / 6 + i * Mathf.Pi / 3;
                pts[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r - 3);
            }
            DrawPolyline(pts, c, 5f);
        }
    }

    private void DrawMotes(Vector2 size)
    {
        for (int i = 0; i < 40; i++)
        {
            uint h = (uint)(i * 2654435761u);
            float speed = 4f + h % 9;
            float x = Mathf.PosMod(h % 2000 + Mathf.Sin(_time * 0.3f + i) * 30f - CameraPos.X * 0.3f, size.X + 40) - 20;
            float y = Mathf.PosMod((h >> 11) % 1000 - _time * speed - CameraPos.Y * 0.2f, size.Y + 40) - 20;
            float flicker = 0.4f + 0.6f * Mathf.Abs(Mathf.Sin(_time * (0.5f + i % 5 * 0.3f) + i));
            var c = Theme!.Mote;
            DrawCircle(new Vector2(x, y), 4f, c with { A = 0.06f * flicker });
            DrawCircle(new Vector2(x, y), 1.4f, c with { A = 0.5f * flicker });
        }
    }
}
