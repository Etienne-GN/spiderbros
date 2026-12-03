using Godot;
using SpiderCore;

namespace SpiderBros;

// Purely cosmetic eight-legged rig. The sim only knows a 10x10 box; the legs here plant
// their feet on nearby surfaces, step in alternating groups, and dangle in the air. Floats
// are fine: nothing here feeds back into the sim.
public sealed class SpiderRig
{
    private const int Legs = 8;
    private readonly Vector2[] _foot = new Vector2[Legs];
    private readonly Vector2[] _from = new Vector2[Legs];
    private readonly float[] _step = new float[Legs]; // <0 planted, 0..1 mid-step
    private bool _init;
    public Vector2 Down { get; private set; } = Vector2.Down;

    private static readonly float[] Spread = { 5f, 9f, 12.5f, 15.5f };

    public void Update(Spider s, Level level, float dt)
    {
        Vector2 body = s.Pos.ToGodot();
        Vector2 down = s.Surface switch
        {
            Surface.Ceiling => Vector2.Up,
            Surface.WallLeft => Vector2.Left,
            Surface.WallRight => Vector2.Right,
            _ => Vector2.Down,
        };
        Down = Down.Lerp(down, Mathf.Min(1f, dt * 14f)).Normalized();
        Vector2 tan = new(-Down.Y, Down.X);
        bool grounded = s.Surface != Surface.None && s.Web != WebState.Anchored;

        if (!_init)
        {
            for (int i = 0; i < Legs; i++) { _foot[i] = body; _step[i] = -1; }
            _init = true;
        }

        int stepping = 0;
        for (int i = 0; i < Legs; i++) if (_step[i] >= 0) stepping++;

        for (int i = 0; i < Legs; i++)
        {
            int side = i < 4 ? -1 : 1;
            float spread = Spread[i % 4] * side;
            Vector2 target;

            if (grounded)
            {
                // Probe from beside the body toward the surface for a foothold.
                Vector2 origin = body + tan * spread;
                target = origin + Down * 9f;
                for (float d = 0; d <= 18f; d += 1f)
                {
                    Vector2 p = origin + Down * d;
                    if (Solid(level, p)) { target = p - Down * 0.5f; break; }
                }

                if (_step[i] < 0)
                {
                    bool group = ((i % 4) + (side > 0 ? 1 : 0)) % 2 == 0;
                    bool groupBusy = false;
                    for (int j = 0; j < Legs; j++)
                    {
                        int sj = j < 4 ? 0 : 1;
                        bool gj = ((j % 4) + sj) % 2 == 0;
                        if (_step[j] >= 0 && gj != group) groupBusy = true;
                    }
                    if (_foot[i].DistanceTo(target) > 8f && !groupBusy && stepping < 4)
                    {
                        _from[i] = _foot[i];
                        _step[i] = 0;
                        stepping++;
                    }
                }
                if (_step[i] >= 0)
                {
                    _step[i] += dt * 14f;
                    float t = Mathf.Min(_step[i], 1f);
                    _foot[i] = _from[i].Lerp(target, t) - Down * Mathf.Sin(t * Mathf.Pi) * 3.5f;
                    if (_step[i] >= 1f) _step[i] = -1;
                }
            }
            else
            {
                // Airborne: legs fan out from straight down to sideways, trail the motion
                // a little and wiggle.
                Vector2 vel = new(s.Vel.X.ToFloat(), s.Vel.Y.ToFloat());
                float wiggle = Mathf.Sin((float)Time.GetTicksMsec() * 0.02f + i * 1.7f) * 0.15f;
                float angle = (0.35f + (i % 4) * 0.38f + wiggle) * side;
                target = body + Vector2.Down.Rotated(angle) * 12f - vel * 0.6f;
                _foot[i] = _foot[i].Lerp(target, Mathf.Min(1f, dt * 18f));
                _step[i] = -1;
            }

            // Don't let a foot get left behind after teleports/respawns.
            if (_foot[i].DistanceTo(body) > 26f) { _foot[i] = target; _step[i] = -1; }
        }
    }

    // Long, jointed legs: femur up and out to a high knee, then tibia and a short tarsus
    // down to the foot. Far-side legs are drawn first and dimmer for a bit of depth.
    public void Draw(CanvasItem ci, Vector2 body, Color legColor, Color highlight)
    {
        Vector2 tan = new(-Down.Y, Down.X);
        for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < Legs; i++)
        {
            bool back = (i % 2 == 0) == (pass == 0);
            if (pass == 0 && !back || pass == 1 && back) continue;
            int side = i < 4 ? -1 : 1;
            Vector2 root = body + tan * side * 1.0f;
            Vector2 foot = _foot[i];
            float reach = root.DistanceTo(foot);
            // High, sharp knees: the long-legged silhouette is the whole look.
            Vector2 knee = root.Lerp(foot, 0.4f) - Down * (6f + reach * 0.35f) + tan * side * 1.5f;
            Vector2 ankle = knee.Lerp(foot, 0.75f) + tan * side * 0.6f;
            var c = back ? legColor.Lerp(highlight, 0.12f) : legColor;
            ci.DrawLine(root, knee, c, 0.9f, true);
            ci.DrawLine(knee, ankle, c, 0.7f, true);
            ci.DrawLine(ankle, foot, c, 0.5f, true);
        }
    }

    private static bool Solid(Level level, Vector2 p) =>
        level.At(Mathf.FloorToInt(p.X / Level.TileSize), Mathf.FloorToInt(p.Y / Level.TileSize)) is Tile.Solid or Tile.Platform;
}

public static class FxGodot
{
    public static Vector2 ToGodot(this V2 v) => new(v.X.ToFloat(), v.Y.ToFloat());
}
