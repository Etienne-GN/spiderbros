using Godot;
using SpiderCore;

namespace SpiderBros;

// Draws the sim state in world pixels (the Camera2D zooms it up). Dark art direction:
// chitin-black bodies, the player color only in glowing markings and eyes, cold rim
// light on terrain. Owns only cosmetic state: leg rigs, particles, screen shake.
public partial class WorldView : Node2D
{
    public static readonly Color[] PlayerColors =
    {
        new(0.95f, 0.22f, 0.20f), // crimson
        new(0.25f, 0.65f, 1.00f), // ice blue
        new(0.40f, 0.95f, 0.45f), // toxic green
        new(1.00f, 0.72f, 0.20f), // amber
    };
    public static readonly string[] PlayerNames = { "Itsy", "Bitsy", "Mitsy", "Fitzy" };

    private static readonly Color Acid = new(0.55f, 0.95f, 0.25f);

    public static LevelTheme ThemeFor(string levelName) => LevelTheme.For(levelName);

    public Sim? Sim { get; set; }
    public Rect2 VisibleWorld { get; set; }
    public Vector2 Shake { get; private set; }

    private readonly Dictionary<int, SpiderRig> _rigs = new();
    private readonly List<Particle> _particles = new();
    private readonly List<(Vector2 Pos, int Radius, float Life)> _flashes = new();
    private readonly RandomNumberGenerator _rand = new();
    private float _shake;
    private float _time;

    private struct Particle
    {
        public Vector2 Pos, Vel;
        public float Life, MaxLife, Size, Gravity;
        public Color Color;
        public bool Glow;
    }

    // Called after every sim step with that step's events.
    public void OnEvents(List<SimEvent> events)
    {
        foreach (var e in events)
        {
            Vector2 p = e.Pos.ToGodot();
            switch (e.Kind)
            {
                case EventKind.SpiderDie:
                {
                    var c = Sim != null && e.Who >= 0 ? SpiderColor(Sim.Spiders[e.Who]) : Colors.White;
                    Burst(p, new Color(0.08f, 0.07f, 0.07f), 22, 2.6f, 1.2f);         // chitin shards
                    Burst(p, c, 14, 3.2f, 0.8f, glow: true);                          // marking sparks
                    AddShake(5f);
                    break;
                }
                case EventKind.EnemyDie:
                    Burst(p, new Color(0.10f, 0.08f, 0.06f), 14, 2.2f, 1.0f);
                    Burst(p, new Color(0.45f, 0.65f, 0.20f), 10, 2.0f, 0.7f);         // ichor
                    AddShake(2.5f);
                    break;
                case EventKind.EnemyHit:
                case EventKind.SaberHit:
                    Burst(p, new Color(0.45f, 0.65f, 0.20f), 5, 1.6f, 0.35f);
                    Burst(p, new Color(1f, 0.9f, 0.7f), 3, 2f, 0.15f, glow: true);
                    break;
                case EventKind.Stomp:
                    Burst(p, new Color(0.45f, 0.65f, 0.20f), 8, 1.8f, 0.4f);
                    break;
                case EventKind.Shoot:
                    Burst(p, Sim != null && e.Who >= 0 ? SpiderColor(Sim.Spiders[e.Who]) : Colors.White, 2, 1f, 0.12f, 0f, glow: true);
                    break;
                case EventKind.Shotgun:
                    Burst(p, new Color(1f, 0.7f, 0.35f), 12, 2.4f, 0.22f, 0f, glow: true);
                    Burst(p, new Color(0.25f, 0.25f, 0.28f, 0.5f), 8, 0.8f, 0.8f, -0.01f); // smoke
                    AddShake(3f);
                    break;
                case EventKind.Deflect:
                    Burst(p, new Color(0.8f, 1f, 1f), 7, 2.2f, 0.25f, glow: true);
                    break;
                case EventKind.WebAttach:
                    Burst(p, new Color(0.8f, 0.85f, 0.9f), 4, 0.8f, 0.3f, 0f);
                    break;
                case EventKind.TurretShot:
                    Burst(p, Acid, 4, 1.2f, 0.25f, 0f, glow: true);
                    break;
                case EventKind.Pickup:
                case EventKind.Checkpoint:
                case EventKind.SpiderRespawn:
                    Burst(p, new Color(0.7f, 0.9f, 1f), 12, 1.4f, 0.7f, -0.02f, glow: true);
                    break;
                case EventKind.Explosion:
                {
                    float k = Mathf.Max(e.Who, 20) / 32f; // Who carries the blast radius
                    Burst(p, new Color(1f, 0.55f, 0.2f), (int)(30 * k), 3.6f * k, 0.5f, 0.02f, glow: true);
                    Burst(p, new Color(1f, 0.9f, 0.6f), (int)(10 * k), 1.6f * k, 0.25f, 0f, glow: true);
                    Burst(p, new Color(0.2f, 0.18f, 0.18f, 0.6f), (int)(14 * k), 1.2f * k, 1.2f, -0.02f);
                    _flashes.Add((p, e.Who, 0.25f));
                    AddShake(7f * k);
                    break;
                }
                case EventKind.RailShot:
                    Burst(p, new Color(0.45f, 0.75f, 1f), 10, 2.6f, 0.25f, 0f, glow: true);
                    AddShake(3f);
                    break;
                case EventKind.BeamStart:
                    Burst(p, new Color(1f, 0.35f, 0.5f), 14, 2.2f, 0.3f, 0f, glow: true);
                    AddShake(4f);
                    break;
                case EventKind.Launch:
                case EventKind.SawShot:
                case EventKind.Throw:
                    Burst(p, new Color(0.7f, 0.7f, 0.75f, 0.6f), 5, 1f, 0.4f, -0.01f);
                    break;
                case EventKind.Ricochet:
                    Burst(p, new Color(1f, 0.85f, 0.5f), 5, 1.8f, 0.2f, 0.05f, glow: true);
                    break;
                case EventKind.BladeBreak:
                    Burst(p, Sim != null && e.Who >= 0 ? SpiderColor(Sim.Spiders[e.Who]).Lightened(0.4f) : Colors.White, 14, 2f, 0.35f, 0f, glow: true);
                    break;
                case EventKind.Catch:
                    Burst(p, new Color(0.7f, 0.9f, 1f), 6, 1.2f, 0.3f, 0f, glow: true);
                    break;
                case EventKind.ShieldBreak:
                    Burst(p, new Color(0.6f, 0.9f, 1f), 18, 2.4f, 0.45f, 0f, glow: true);
                    AddShake(2f);
                    break;
                case EventKind.LevelClear:
                    Burst(p, new Color(0.85f, 0.9f, 1f), 40, 3f, 1.6f, 0.01f, glow: true);
                    break;
            }
        }
    }

    public static Color PlayerColor(int i) => i >= 0 && i < PlayerColors.Length ? PlayerColors[i] : Colors.White;

    // Versus colors spiders by team (teammates get a lighter shade) so sides read at a glance.
    public Color SpiderColor(Spider s)
    {
        if (Sim == null || Sim.Mode != GameMode.Versus) return PlayerColor(s.Index);
        int rank = 0;
        foreach (var o in Sim.Spiders) { if (o == s) break; if (o.Team == s.Team) rank++; }
        return PlayerColor(s.Team).Lightened(rank * 0.35f);
    }

    private void AddShake(float amount) => _shake = Mathf.Max(_shake, amount);

    private void Burst(Vector2 at, Color c, int n, float speed, float life, float gravity = 0.08f, bool glow = false)
    {
        for (int i = 0; i < n; i++)
        {
            float a = _rand.RandfRange(0, Mathf.Tau);
            float sp = _rand.RandfRange(0.3f, 1f) * speed;
            _particles.Add(new Particle
            {
                Pos = at,
                Vel = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp,
                Life = life * _rand.RandfRange(0.6f, 1f),
                MaxLife = life,
                Size = _rand.RandfRange(0.8f, 2f),
                Gravity = gravity,
                Color = c,
                Glow = glow,
            });
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        if (Sim == null) return;

        foreach (var s in Sim.Spiders)
        {
            if (!_rigs.TryGetValue(s.Index, out var rig)) _rigs[s.Index] = rig = new SpiderRig();
            if (s.Alive) rig.Update(s, Sim.Level, dt);
        }

        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Life -= dt;
            if (p.Life <= 0) { _particles.RemoveAt(i); continue; }
            p.Vel.Y += p.Gravity * 60f * dt;
            p.Vel *= 1f - dt * 1.5f;
            p.Pos += p.Vel * 60f * dt;
            _particles[i] = p;
        }

        for (int i = _flashes.Count - 1; i >= 0; i--)
        {
            var f = _flashes[i];
            f.Life -= dt;
            if (f.Life <= 0) _flashes.RemoveAt(i);
            else _flashes[i] = f;
        }

        _shake = Mathf.Max(0, _shake - dt * 22f);
        Shake = _shake > 0 ? new Vector2(_rand.RandfRange(-1, 1), _rand.RandfRange(-1, 1)) * _shake : Vector2.Zero;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Sim == null) return;
        var theme = ThemeFor(Sim.Level.Name);
        DrawTiles(theme);
        DrawCheckpointsAndGoal();
        DrawCrates();
        foreach (var d in Sim.Drops) DrawDrop(d);
        foreach (var e in Sim.Enemies) DrawEnemy(e);
        foreach (var s in Sim.Spiders) DrawAimGuide(s);
        foreach (var s in Sim.Spiders) DrawSpider(s);
        foreach (var p in Sim.Projectiles) DrawProjectile(p);
        foreach (var s in Sim.Spiders) DrawBeam(s);
        DrawDeathZone(theme);
        foreach (var f in _flashes)
        {
            float k = f.Life / 0.25f;
            DrawCircle(f.Pos, f.Radius * (1.1f - 0.3f * k), new Color(1f, 0.6f, 0.25f, 0.18f * k));
            DrawCircle(f.Pos, f.Radius * 0.55f * (1.2f - 0.4f * k), new Color(1f, 0.9f, 0.7f, 0.5f * k));
        }
        foreach (var p in _particles)
        {
            float a = Mathf.Clamp(p.Life / p.MaxLife, 0, 1);
            if (p.Glow) DrawCircle(p.Pos, p.Size * 2.2f, p.Color with { A = 0.18f * a });
            DrawRect(new Rect2(p.Pos - Vector2.One * p.Size * 0.5f, Vector2.One * p.Size), p.Color with { A = p.Color.A * a });
        }
    }

    // --- drawing helpers ----------------------------------------------------------------

    private void Ellipse(Vector2 c, float rx, float ry, float angle, Color color)
    {
        DrawSetTransform(c, angle, new Vector2(rx, ry));
        DrawCircle(Vector2.Zero, 1f, color);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private void Glow(Vector2 c, float r, Color color, float strength = 1f)
    {
        DrawCircle(c, r * 3f, color with { A = 0.06f * strength });
        DrawCircle(c, r * 1.8f, color with { A = 0.14f * strength });
        DrawCircle(c, r, color);
    }

    // --- terrain ------------------------------------------------------------------------

    private void DrawTiles(LevelTheme th)
    {
        var lvl = Sim!.Level;
        const int T = Level.TileSize;
        int c0 = Mathf.Max(0, Mathf.FloorToInt(VisibleWorld.Position.X / T) - 1);
        int r0 = Mathf.Max(0, Mathf.FloorToInt(VisibleWorld.Position.Y / T) - 1);
        int c1 = Mathf.Min(lvl.Width - 1, Mathf.CeilToInt(VisibleWorld.End.X / T) + 1);
        int r1 = Mathf.Min(lvl.Height - 1, Mathf.CeilToInt(VisibleWorld.End.Y / T) + 1);

        for (int r = r0; r <= r1; r++)
        for (int c = c0; c <= c1; c++)
        {
            Tile t = lvl.At(c, r);
            var pos = new Vector2(c * T, r * T);
            uint h = (uint)(c * 73856093 ^ r * 19349663);
            switch (t)
            {
                case Tile.Solid:
                {
                    // Darker the deeper inside the mass you are.
                    int depth = 4;
                    for (int d = 1; d <= 3 && depth == 4; d++)
                        if (!lvl.IsSolid(c, r - d) || !lvl.IsSolid(c - d, r) || !lvl.IsSolid(c + d, r) || !lvl.IsSolid(c, r + d)) depth = d;
                    var baseC = th.Soil.Lerp(th.SoilDeep, (depth - 1) / 3f);
                    DrawRect(new Rect2(pos, new Vector2(T, T)), baseC);
                    // Stones and cracks.
                    var stone = baseC.Lerp(th.Rim, 0.06f);
                    Ellipse(pos + new Vector2(3 + h % 9, 3 + (h >> 4) % 9), 2.5f + (h >> 8) % 3, 1.6f + (h >> 10) % 2, 0, stone);
                    DrawLine(pos + new Vector2((h >> 12) % 14, (h >> 16) % 14), pos + new Vector2((h >> 12) % 14 + 3, (h >> 16) % 14 + 2), baseC.Darkened(0.4f), 0.6f);

                    bool airUp = !lvl.IsSolid(c, r - 1), airL = !lvl.IsSolid(c - 1, r), airR = !lvl.IsSolid(c + 1, r), airD = !lvl.IsSolid(c, r + 1);
                    if (airUp)
                    {
                        // Rim light on top edges, with sparse dark moss and grass blades.
                        DrawRect(new Rect2(pos, new Vector2(T, 1)), th.Rim with { A = 0.85f });
                        DrawRect(new Rect2(pos + new Vector2(0, -1), new Vector2(T, 1)), th.Rim with { A = 0.15f });
                        DrawRect(new Rect2(pos + new Vector2(0, 1), new Vector2(T, 2)), th.Moss);
                        for (int k = 0; k < 3; k++)
                        {
                            float bx = pos.X + 2 + k * 5 + (h >> (k * 3)) % 3;
                            float bh = 2 + (h >> (k + 5)) % 4;
                            float lean = Mathf.Sin(_time * 1.2f + bx * 0.3f) * 0.8f;
                            DrawLine(new Vector2(bx, pos.Y + 1), new Vector2(bx + lean, pos.Y - bh), th.Moss.Lightened(0.1f), 0.7f);
                        }
                    }
                    if (airL) DrawRect(new Rect2(pos, new Vector2(1, T)), th.Rim with { A = 0.3f });
                    if (airR) DrawRect(new Rect2(pos + new Vector2(T - 1, 0), new Vector2(1, T)), th.Rim with { A = 0.3f });
                    if (airUp && h % 7 == 0) DrawGrowth(pos, h, th);
                    if (airD && h % 9 == 1) DrawHangingGlow(pos, h, th);
                    if (airD) DrawRect(new Rect2(pos + new Vector2(0, T - 2), new Vector2(T, 2)), Colors.Black with { A = 0.35f });
                    break;
                }
                case Tile.Spikes:
                {
                    // Thorn bramble: a twisted vine with hooked thorns.
                    var b = pos + new Vector2(0, T - 3);
                    DrawLine(b, b + new Vector2(T, 0), th.Branch, 2f);
                    for (int k = 0; k < 4; k++)
                    {
                        var root = b + new Vector2(2 + k * 4, 0);
                        float lean = ((h >> k) & 1) == 0 ? -1.5f : 1.5f;
                        DrawColoredPolygon(new[] { root - new Vector2(1.6f, 0), root + new Vector2(1.6f, 0), root + new Vector2(lean, -8 - (h >> (k + 4)) % 3) }, th.Thorn);
                    }
                    break;
                }
                case Tile.Platform:
                {
                    // A gnarled branch you can jump up through.
                    float wob = (h % 3) * 0.5f;
                    DrawRect(new Rect2(pos + new Vector2(0, 0.5f + wob * 0.3f), new Vector2(T, 3.5f)), th.Branch);
                    DrawRect(new Rect2(pos + new Vector2(0, 0.5f), new Vector2(T, 0.8f)), th.Rim with { A = 0.35f });
                    DrawLine(pos + new Vector2(3 + h % 8, 4), pos + new Vector2(5 + h % 8, 7 + (h >> 3) % 3), th.Branch, 1f);
                    break;
                }
            }
        }
    }

    // Bioluminescent fungi and bulbs: the light sources of the night.
    private void DrawGrowth(Vector2 tilePos, uint h, LevelTheme th)
    {
        var c = (h >> 5) % 3 == 0 ? th.Glow2 : th.Glow;
        float x = tilePos.X + 3 + (h >> 7) % 10;
        float pulse = 0.75f + 0.25f * Mathf.Sin(_time * 1.5f + x);
        if ((h >> 3) % 2 == 0)
        {
            float stem = 2.5f + (h >> 9) % 3;
            DrawLine(new Vector2(x, tilePos.Y), new Vector2(x, tilePos.Y - stem), th.Moss.Lightened(0.2f), 0.6f);
            Vector2 cap = new(x, tilePos.Y - stem);
            DrawCircle(cap, 7f, c with { A = 0.05f * pulse });
            DrawColoredPolygon(new[] { cap + new Vector2(-2.2f, 0.4f), cap + new Vector2(0, -1.6f), cap + new Vector2(2.2f, 0.4f) }, c with { A = 0.9f * pulse });
        }
        else
        {
            for (int k = 0; k < 3; k++)
            {
                Vector2 b = new(x + (k - 1) * 1.6f, tilePos.Y - 1.5f - (k % 2) * 1.5f);
                DrawCircle(b, 3.5f, c with { A = 0.04f * pulse });
                DrawCircle(b, 0.7f, c with { A = 0.9f * pulse });
            }
        }
    }

    private void DrawHangingGlow(Vector2 tilePos, uint h, LevelTheme th)
    {
        float x = tilePos.X + 4 + (h >> 6) % 8;
        float len = 3 + (h >> 10) % 6;
        Vector2 top = new(x, tilePos.Y + Level.TileSize);
        Vector2 tip = top + new Vector2(Mathf.Sin(_time + x) * 0.6f, len);
        DrawLine(top, tip, th.Moss.Lightened(0.15f), 0.5f);
        DrawCircle(tip, 4f, th.Glow with { A = 0.05f });
        DrawCircle(tip, 0.8f, th.Glow);
    }

    private void DrawCheckpointsAndGoal()
    {
        foreach (var cp in Sim!.Checkpoints)
        {
            // A silk cocoon lantern hanging from a thread; it glows once reached.
            Vector2 p = cp.Pos.ToGodot();
            float sway = Mathf.Sin(_time * 1.5f + p.X) * 1.2f;
            Vector2 lantern = p + new Vector2(sway, 0);
            DrawLine(p - new Vector2(0, 14), lantern, new Color(0.7f, 0.72f, 0.75f, 0.6f), 0.5f);
            if (cp.Active) Glow(lantern, 2.5f, new Color(0.75f, 0.95f, 1f), 1.4f);
            Ellipse(lantern, 3f, 4.5f, 0, cp.Active ? new Color(0.70f, 0.82f, 0.85f) : new Color(0.32f, 0.33f, 0.35f));
            DrawLine(lantern - new Vector2(2, 1), lantern + new Vector2(2, 1), Colors.Black with { A = 0.3f }, 0.5f);
        }

        if (Sim.Goal is V2 g)
        {
            // A great orb web catching the moonlight: the way onward.
            Vector2 c = g.ToGodot();
            float pulse = 0.6f + 0.4f * Mathf.Sin(_time * 2f);
            var silk = new Color(0.85f, 0.9f, 1f, 0.35f + 0.3f * pulse);
            for (int k = 0; k < 10; k++)
            {
                float a = k * Mathf.Tau / 10f;
                DrawLine(c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 18f, silk, 0.6f, true);
            }
            for (int ring = 1; ring <= 4; ring++) DrawArc(c, ring * 4.2f, 0, Mathf.Tau, 20, silk, 0.6f, true);
            Glow(c, 1.6f + pulse * 0.6f, new Color(0.8f, 0.9f, 1f), 1.5f);
        }
    }

    private void DrawCrates()
    {
        foreach (var cr in Sim!.Crates)
        {
            if (cr.Respawn > 0) continue;
            // Dark weapon case with a cold glowing glyph of what's inside.
            Vector2 p = cr.Pos.ToGodot() + new Vector2(0, Mathf.Sin(_time * 2f + cr.Pos.X.ToFloat()) * 0.8f);
            var box = new Rect2(p - new Vector2(6.5f, 5), new Vector2(13, 10));
            DrawCircle(p, 11f, new Color(0.6f, 0.9f, 1f, 0.05f));
            DrawRect(box, new Color(0.10f, 0.11f, 0.13f));
            DrawRect(new Rect2(box.Position, new Vector2(box.Size.X, 1)), new Color(0.5f, 0.6f, 0.7f, 0.5f));
            DrawRect(box, new Color(0.03f, 0.03f, 0.04f), false, 0.8f);
            DrawWeaponIcon(cr.Kind, p, Vector2.Right, 0.75f);
        }
    }

    // Thrown weapons: tumble while flying (blades spin like discs), rest flat on the ground.
    private void DrawDrop(WeaponDrop d)
    {
        Vector2 p = d.Pos.ToGodot();
        float speed = d.Vel.ToGodot().Length();
        float angle = speed > 0.8f ? _time * (Weapons.CutsWhenThrown(d.Kind) ? 26f : 10f) + d.Owner : 0f;
        Vector2 dir = Vector2.Right.Rotated(angle);
        var color = SpiderColor(Sim!.Spiders[d.Owner]);
        if (d.Returning) DrawLine(p, Sim.Spiders[d.Owner].Pos.ToGodot(), color with { A = 0.18f }, 0.6f, true);
        DrawCircle(p, 6f, color with { A = 0.05f });
        DrawWeaponShape(d.Kind, p - dir * 7f, dir, color, 1f, Weapons.IsBlade(d.Kind) ? 14f : 0f, Weapons.IsBlade(d.Kind));
    }

    // Railvolver aim guide: a faint dotted line along where the bolt will go (bounces too).
    private void DrawAimGuide(Spider s)
    {
        if (!s.Alive || s.Weapon != WeaponKind.Railvolver || s.Cooldown > 0) return;
        var pts = Sim.Trace(Sim!.Level, s.Pos + s.Aim * Fx.FromInt(7), s.Aim, Fx.FromInt(260), s.Has(Perk.ReflectiveBeams) ? 3 : 0);
        var c = new Color(0.45f, 0.75f, 1f, 0.35f);
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector2 a = pts[i].ToGodot(), b = pts[i + 1].ToGodot();
            float len = a.DistanceTo(b);
            Vector2 dir = (b - a) / Mathf.Max(len, 0.01f);
            for (float t = 0; t < len; t += 6f) DrawLine(a + dir * t, a + dir * Mathf.Min(t + 2.5f, len), c, 0.6f);
        }
    }

    private void DrawBeam(Spider s)
    {
        if (!s.Alive) return;
        var color = SpiderColor(s);
        if (s.Charge > 0)
        {
            float k = 1f - s.Charge / 24f;
            Vector2 muzzle = s.Pos.ToGodot() + s.Aim.ToGodot() * 13f;
            Glow(muzzle, 0.5f + 1.6f * k, new Color(1f, 0.35f, 0.5f).Lerp(Colors.White, k * 0.5f), 0.6f + k);
            return;
        }
        if (s.Beam.Count < 2) return;
        float flicker = 0.85f + 0.15f * Mathf.Sin(_time * 70f);
        var core = new Color(1f, 0.35f, 0.5f);
        for (int i = 0; i + 1 < s.Beam.Count; i++)
        {
            Vector2 a = s.Beam[i].ToGodot(), b = s.Beam[i + 1].ToGodot();
            DrawLine(a, b, core with { A = 0.10f }, 11f * flicker, true);
            DrawLine(a, b, core with { A = 0.35f }, 5f * flicker, true);
            DrawLine(a, b, Colors.White.Lerp(core, 0.2f), 1.6f, true);
        }
        Glow(s.Beam[^1].ToGodot(), 1.6f * flicker, core, 1.2f);
    }

    // Versus sudden death: glowing acid rising from below.
    private void DrawDeathZone(LevelTheme th)
    {
        if (!Sim!.DeathZoneActive) return;
        float y = Sim.DeathZoneY.ToFloat();
        float w = Sim.Level.Width * Level.TileSize, h = Sim.Level.Height * Level.TileSize + 64;
        var acid = new Color(0.45f, 1f, 0.2f);
        DrawRect(new Rect2(0, y, w, h - y), new Color(0.05f, 0.18f, 0.02f, 0.82f));
        var surface = new List<Vector2>();
        for (float x = 0; x <= w; x += 4f) surface.Add(new Vector2(x, y + Mathf.Sin(x * 0.12f + _time * 3f) * 1.4f));
        DrawPolyline(surface.ToArray(), acid with { A = 0.9f }, 1.2f, true);
        DrawRect(new Rect2(0, y - 10, w, 10), acid with { A = 0.05f });
        for (int i = 0; i < 18; i++)
        {
            float bx = (i * 97.3f + _time * 11f * (1 + i % 3)) % w;
            float by = y + 4 + (i * 13 % 20) + Mathf.Sin(_time * 2f + i) * 2f;
            DrawCircle(new Vector2(bx, by), 0.8f + i % 3 * 0.4f, acid with { A = 0.35f });
        }
    }

    private void DrawWeaponIcon(WeaponKind k, Vector2 at, Vector2 dir, float scale)
    {
        var glyph = new Color(0.55f, 0.9f, 1f);
        DrawWeaponShape(k, at - dir * 6f * scale, dir, glyph, scale * 0.8f, Weapons.IsBlade(k) ? 9f : 0f, Weapons.IsBlade(k));
    }

    // --- spiders ------------------------------------------------------------------------

    // SpiderHeck-style: one small round body in the player's color, long thin black legs.
    private void DrawSpider(Spider s)
    {
        var color = SpiderColor(s);
        if (!s.Alive)
        {
            // Story co-op: a faint wisp marks where you fell while you wait to come back.
            if (Sim!.Mode == GameMode.Story && Sim.Lives > 0 && s.DeadTimer < 150)
            {
                Vector2 gp = s.Pos.ToGodot() - new Vector2(0, s.DeadTimer * 0.12f);
                Glow(gp, 1.2f, color with { A = 0.5f }, 0.6f);
            }
            return;
        }
        if (s.Invuln > 0 && (s.Invuln / 4) % 2 == 0) return; // respawn blink

        Vector2 body = s.Pos.ToGodot();
        Vector2 aim = s.Aim.ToGodot();
        if (aim == Vector2.Zero) aim = Vector2.Right;
        _rigs.TryGetValue(s.Index, out var rig);
        Vector2 up = rig != null ? -rig.Down : Vector2.Up;

        if (s.Web != WebState.None)
        {
            var silk = new Color(0.85f, 0.9f, 0.95f, s.Web == WebState.Anchored ? 0.9f : 0.55f);
            DrawLine(body, s.WebPos.ToGodot(), silk, 0.6f, true);
        }

        DrawCircle(body, 12f, color with { A = 0.06f }); // soft light from the body

        rig?.Draw(this, body, new Color(0.03f, 0.03f, 0.035f), color.Darkened(0.2f));

        // Body: shaded sphere, highlight up-left of the light, dark underside.
        DrawCircle(body, 4.3f, color.Darkened(0.55f));
        DrawCircle(body + up * 0.35f, 3.8f, color.Darkened(0.1f));
        DrawCircle(body + up * 1.1f - new Vector2(0.9f, 0), 1.7f, color.Lightened(0.3f));
        DrawCircle(body + up * 1.6f - new Vector2(1.3f, 0), 0.6f, Colors.White with { A = 0.8f });

        // Two small hard eyes on the aim side: narrow and focused, not cartoony.
        Vector2 side = new(-aim.Y, aim.X);
        Vector2 eyeC = body + aim * 2.4f + up * 0.4f;
        foreach (int k in new[] { -1, 1 })
        {
            Vector2 e = eyeC + side * k * 1.05f;
            DrawLine(e - side * k * 0.5f + up * 0.15f * k, e + side * k * 0.5f, Colors.Black, 0.9f, true);
            DrawCircle(e + aim * 0.15f, 0.32f, Colors.White);
        }

        DrawHeldWeapon(s, body, aim, color);

        if (s.Shield)
        {
            float shimmer = 0.6f + 0.4f * Mathf.Sin(_time * 5f + s.Index);
            DrawCircle(body, 9f, new Color(0.55f, 0.85f, 1f, 0.06f * shimmer));
            DrawArc(body, 9f, 0, Mathf.Tau, 28, new Color(0.6f, 0.9f, 1f, 0.55f * shimmer), 0.7f, true);
        }
    }

    private void DrawHeldWeapon(Spider s, Vector2 body, Vector2 aim, Color color)
    {
        if (s.Weapon == WeaponKind.None) return;
        float bladeLen = 0f;
        if (Weapons.IsBlade(s.Weapon))
        {
            var shape = Sim.Blade(s);
            bladeLen = shape.Len.ToFloat();
            // Durability shows as a dimmer, flickering blade near the end.
            float wear = Mathf.Clamp(s.Ammo / (float)Mathf.Max(1, Sim!.MaxAmmo(s, s.Weapon)), 0f, 1f);
            if (wear < 0.3f && Mathf.Sin(_time * 40f) > 0.6f) bladeLen *= 0.85f;
        }
        DrawWeaponShape(s.Weapon, body + aim * 1.5f, aim, color, 1f, bladeLen, true, Weapons.IsBlade(s.Weapon) ? Sim.Blade(s).Thick.ToFloat() : 1f);
    }

    // One drawing per weapon, from its grip along dir. Used for held weapons, crate glyphs
    // and thrown weapons. bladeLen > 0 draws a lit particle blade of that length.
    private void DrawWeaponShape(WeaponKind k, Vector2 o, Vector2 dir, Color accent, float sc, float bladeLen = 0f, bool lit = true, float thick = 1f)
    {
        var metal = new Color(0.14f, 0.15f, 0.18f);
        var metalHi = new Color(0.55f, 0.60f, 0.70f);
        var wood = new Color(0.14f, 0.09f, 0.06f);
        Vector2 n = new(-dir.Y, dir.X);
        Vector2 P(float along, float side = 0f) => o + (dir * along + n * side) * sc;
        void Line(float a, float b, Color c, float w, float side = 0f) => DrawLine(P(a, side), P(b, side), c, w * sc, true);

        void Blade(float from, float to, Vector2 bdir)
        {
            if (bladeLen <= 0) return;
            var bl = accent.Lightened(0.3f);
            Vector2 a = o + bdir * from * sc, b = o + bdir * to * sc;
            float w = 1f + (thick - 1f) * 0.6f;
            DrawLine(a, b, bl with { A = 0.12f }, 7f * w * sc, true);
            DrawLine(a, b, bl with { A = 0.4f }, 3.5f * w * sc, true);
            DrawLine(a, b, Colors.White.Lerp(bl, 0.25f), 1.2f * w * sc, true);
        }

        switch (k)
        {
            case WeaponKind.Blaster:
                Line(1.5f, 9.5f, metal, 2.4f);
                Line(2.5f, 8.5f, metalHi, 0.5f);
                if (lit) Glow(P(9.8f), 0.6f * sc, accent.Lightened(0.4f), 0.8f);
                break;
            case WeaponKind.Shotgun:
                Line(-0.5f, 5.5f, wood, 3.2f);
                Line(3.5f, 12.5f, metal, 2.2f);
                Line(4.5f, 11.5f, metalHi, 0.5f);
                break;
            case WeaponKind.AutoShotgun:
                Line(-0.5f, 5f, wood, 3f);
                Line(3f, 12f, metal, 2.8f);
                Line(5f, 7.5f, metal, 2.4f, 2f); // drum
                Line(4f, 11f, metalHi, 0.5f, -0.6f);
                break;
            case WeaponKind.Railvolver:
                Line(0f, 4f, metal, 2.6f);
                DrawCircle(P(4.5f), 1.8f * sc, metal); // cylinder
                Line(5f, 13f, metal, 1.6f);
                Line(5f, 13f, new Color(0.45f, 0.75f, 1f, lit ? 0.9f : 0.5f), 0.5f);
                break;
            case WeaponKind.LaserCannon:
                Line(0f, 11f, metal, 3.6f);
                Line(2f, 10f, new Color(1f, 0.35f, 0.5f, 0.8f), 0.7f);
                Line(11f, 13f, metalHi, 4.2f);
                break;
            case WeaponKind.RocketLauncher:
                Line(-2f, 12f, new Color(0.17f, 0.2f, 0.15f), 3.8f);
                Line(-2f, 12f, metalHi with { A = 0.4f }, 0.5f, -1.3f);
                Line(3f, 5f, metal, 1.8f, 2.5f); // grip
                break;
            case WeaponKind.GrenadeLauncher:
                Line(-0.5f, 4f, wood, 3f);
                DrawCircle(P(5.5f), 2.6f * sc, metal);
                Line(6f, 12f, metal, 3.2f);
                break;
            case WeaponKind.Mines:
                DrawCircle(P(5f), 3f * sc, new Color(0.2f, 0.17f, 0.12f));
                DrawCircle(P(5f), 1f * sc, lit ? new Color(1f, 0.25f, 0.15f) : metalHi);
                break;
            case WeaponKind.Hecksaw:
            {
                Line(0f, 5f, metal, 2f);
                Vector2 c = P(9f);
                float r = 4f * sc;
                DrawCircle(c, r, new Color(0.3f, 0.3f, 0.34f));
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.Tau / 8 + _time * 18f;
                    DrawLine(c + Vector2.Right.Rotated(a) * r, c + Vector2.Right.Rotated(a + 0.3f) * (r + 1.3f * sc), metalHi, 0.7f * sc);
                }
                DrawCircle(c, 1f * sc, metal);
                break;
            }
            case WeaponKind.Saber or WeaponKind.BigBlade:
                Line(0f, 2.5f, metal, k == WeaponKind.BigBlade ? 3f : 2.2f);
                Blade(2.5f, Mathf.Max(bladeLen, 3f) - 1.5f, dir);
                break;
            case WeaponKind.DoubleBlade:
                Line(-2f, 2f, metal, 2.2f);
                Blade(2f, Mathf.Max(bladeLen, 3f) - 1.5f, dir);
                Blade(-2f, -(Mathf.Max(bladeLen, 3f) - 1.5f), dir);
                break;
            case WeaponKind.Spear:
                Line(-3f, 12f, new Color(0.22f, 0.2f, 0.22f), 1.4f); // long haft
                Blade(12f, Mathf.Max(bladeLen, 14f) - 1.5f, dir);
                break;
        }
    }

    // --- enemies ------------------------------------------------------------------------

    private static readonly Color EyeRed = new(1f, 0.12f, 0.08f);

    private void DrawEnemy(Enemy e)
    {
        Vector2 p = e.Pos.ToGodot();
        bool flash = e.HitCooldown > 6;
        switch (e.Kind)
        {
            case EnemyKind.Ant: DrawAnt(e, p, flash); break;
            case EnemyKind.Wasp when e.Friendly: DrawAllyWasp(e, p); break;
            case EnemyKind.Wasp: DrawWasp(e, p, flash); break;
            case EnemyKind.Turret: DrawSpitter(e, p, flash); break;
        }
    }

    // Polygon in a local frame: x along facing (d = +1 right / -1 left), y down.
    private void Poly(Vector2 at, float d, Color c, params Vector2[] local)
    {
        var pts = new Vector2[local.Length];
        for (int i = 0; i < local.Length; i++) pts[i] = at + new Vector2(local[i].X * d, local[i].Y);
        DrawColoredPolygon(pts, c);
    }

    // Soldier ant: angular black armour edged in hot red, a huge head with sickle
    // mandibles, a spine on the thorax and burning eyes.
    private void DrawAnt(Enemy e, Vector2 p, bool flash)
    {
        float d = e.Dir;
        var armor = flash ? Colors.White : new Color(0.07f, 0.02f, 0.02f);
        var edge = new Color(0.95f, 0.18f, 0.10f);
        var leg = new Color(0.05f, 0.015f, 0.015f);
        float walk = _time * 16f + p.X * 0.5f;

        // Six long, sharply bent legs.
        for (int k = 0; k < 3; k++)
        {
            Vector2 hip = p + new Vector2((k - 1) * 2.6f * d, 0f);
            float swing = Mathf.Sin(walk + k * 2.1f) * 2.4f;
            foreach (float sgn in new[] { -1f, 1f })
            {
                Vector2 knee = hip + new Vector2((swing * sgn + (k - 1) * 3f) * d, -3.5f);
                Vector2 foot = hip + new Vector2((swing * sgn * 1.5f + (k - 1) * 5f) * d, 5f);
                DrawLine(hip, knee, leg, 0.8f);
                DrawLine(knee, foot, leg, 0.6f);
            }
        }
        // Gaster: a pointed armoured teardrop.
        Poly(p, d, armor, new(-1.5f, -2.5f), new(-6f, -4.5f), new(-10f, -1.5f), new(-7.5f, 1.5f), new(-2f, 0.5f));
        DrawLine(p + new Vector2(-6f * d, -4.5f), p + new Vector2(-10f * d, -1.5f), edge, 0.5f);
        // Thorax with a back spine.
        Poly(p, d, armor, new(-2f, -1f), new(0f, -3.5f), new(2.5f, -2f), new(1.5f, 1f), new(-1.5f, 0.8f));
        Poly(p, d, armor, new(-0.5f, -3f), new(-1.5f, -6.5f), new(1f, -3.2f));
        DrawLine(p + new Vector2(-1.5f * d, -6.5f), p + new Vector2(1f * d, -3.2f), edge, 0.4f);
        // Head: wide and heavy.
        Poly(p, d, armor, new(2f, -3.5f), new(6f, -5f), new(8f, -2.5f), new(7f, 0.5f), new(2.5f, 0.5f));
        DrawLine(p + new Vector2(2f * d, -3.5f), p + new Vector2(6f * d, -5f), edge, 0.5f);
        // Sickle mandibles that snap.
        float snap = Mathf.Abs(Mathf.Sin(_time * 6f + p.X)) * 1.2f;
        Vector2 jaw = p + new Vector2(7.5f * d, -0.5f);
        DrawPolyline(new[] { jaw, jaw + new Vector2(3f * d, -1.5f - snap), jaw + new Vector2(4.5f * d, 0.2f - snap) }, armor, 0.9f);
        DrawPolyline(new[] { jaw + new Vector2(0, 0.6f), jaw + new Vector2(3f * d, 2f + snap), jaw + new Vector2(4.5f * d, 0.8f + snap) }, armor, 0.9f);
        // Antennae swept back.
        Vector2 a0 = p + new Vector2(5f * d, -4.5f);
        DrawPolyline(new[] { a0, a0 + new Vector2(1f * d, -3.5f), a0 + new Vector2(4.5f * d, -4f) }, leg, 0.5f);
        Glow(p + new Vector2(5.8f * d, -2.6f), 0.55f, EyeRed, 1.2f);
    }

    // Wasp: lean black hunter with vivid warning bands, a dripping stinger, a blur of
    // wings and red eyes.
    private void DrawWasp(Enemy e, Vector2 p, bool flash)
    {
        float d = e.Dir;
        p += new Vector2(0, Mathf.Sin(_time * 7f + p.X) * 0.6f);
        var black = flash ? Colors.White : new Color(0.04f, 0.035f, 0.03f);
        var band = new Color(1.0f, 0.62f, 0.05f);

        float flap = Mathf.Sin(_time * 60f);
        var wing = new Color(0.75f, 0.85f, 0.95f, 0.18f);
        Poly(p, d, wing, new(0f, -2f), new(-7f + flap * 2f, -8f - flap * 2f), new(-9f, -5f), new(-2f, -1f));
        Poly(p, d, wing, new(0.5f, -2f), new(-4f - flap * 2f, -9f + flap * 2f), new(-6.5f, -7f), new(-1f, -1.5f));

        for (int k = 0; k < 3; k++)
        {
            Vector2 hip = p + new Vector2((k - 1) * 1.4f * d, 1.5f);
            DrawPolyline(new[] { hip, hip + new Vector2(-1.2f * d, 3.2f), hip + new Vector2(-0.4f * d, 6f) }, black, 0.45f);
        }

        // Abdomen: long, tapering to the stinger, banded.
        Vector2 abd = p + new Vector2(-1.5f * d, 0.5f);
        Poly(abd, d, black, new(0f, -2f), new(-4f, -3f), new(-8f, -1.5f), new(-10.5f, 1.5f), new(-7f, 2.5f), new(-1f, 1.5f));
        foreach (float bx in new[] { -3.2f, -6.2f })
            Poly(abd, d, band, new(bx, -2.7f), new(bx - 1.1f, -2.6f), new(bx - 1.1f, 2.3f), new(bx, 2.2f));
        DrawLine(abd + new Vector2(-10.5f * d, 1.5f), abd + new Vector2(-14f * d, 3f), black, 0.6f);
        DrawCircle(abd + new Vector2(-14.2f * d, 3.4f + Mathf.PosMod(_time * 2f, 1f)), 0.4f, new Color(0.7f, 1f, 0.3f, 0.8f)); // venom drip
        // Thorax and a skull-like head.
        Poly(p, d, black, new(-2f, -2.5f), new(1.5f, -3f), new(2.5f, 0.5f), new(-1.5f, 1.5f));
        Poly(p, d, black, new(2f, -2.8f), new(5f, -3f), new(6f, -0.5f), new(4f, 1.2f), new(2.2f, 0.4f));
        DrawLine(p + new Vector2(5.5f * d, 0.6f), p + new Vector2(6.8f * d, 2f), band, 0.5f);
        Glow(p + new Vector2(4.6f * d, -1.6f), 0.7f, EyeRed, 1.2f);
    }

    // Beeplomacy ally: a small pale-gold wasp with a cool cyan glow instead of red eyes.
    private void DrawAllyWasp(Enemy e, Vector2 p)
    {
        float d = e.Dir;
        var body = new Color(0.85f, 0.75f, 0.35f);
        var dark = new Color(0.15f, 0.12f, 0.06f);
        var ally = new Color(0.4f, 0.95f, 1f);
        DrawCircle(p, 10f, ally with { A = 0.05f });
        float flap = Mathf.Sin(_time * 60f);
        Poly(p, d, new Color(0.85f, 0.95f, 1f, 0.25f), new(0f, -1.5f), new(-5f + flap * 1.5f, -6f - flap * 1.5f), new(-6.5f, -3.5f));
        Poly(p, d, body, new(-1f, -1.5f), new(-5f, -1f), new(-7f, 1.5f), new(-1f, 1.5f));
        DrawLine(p + new Vector2(-3f * d, -1.5f), p + new Vector2(-3.5f * d, 1.5f), dark, 0.7f);
        Poly(p, d, body, new(-1f, -2f), new(2.5f, -2f), new(3.5f, 0.5f), new(0f, 1.2f));
        Glow(p + new Vector2(2.6f * d, -0.8f), 0.45f, ally, 1f);
    }

    // Spitter beetle (the "turret"): a horned armoured dome over a sac of glowing acid
    // that swells and brightens before it spits.
    private void DrawSpitter(Enemy e, Vector2 p, bool flash)
    {
        Vector2 aim = Vector2.Right * e.Dir;
        Spider? t = null;
        float best = 1e9f;
        foreach (var s in Sim!.Spiders)
        {
            if (!s.Alive) continue;
            float dist = s.Pos.ToGodot().DistanceSquaredTo(p);
            if (dist < best) { best = dist; t = s; }
        }
        if (t != null && best < 220 * 220) aim = (t.Pos.ToGodot() - p).Normalized();
        float d = aim.X >= 0 ? 1 : -1;

        float charge = Mathf.Clamp(e.Timer / 100f, 0, 1);
        var shell = flash ? Colors.White : new Color(0.04f, 0.06f, 0.05f);
        var leg = new Color(0.03f, 0.04f, 0.035f);

        for (int k = -1; k <= 1; k++)
            DrawPolyline(new[] { p + new Vector2(k * 3f, 3f), p + new Vector2(k * 6f, 3.5f), p + new Vector2(k * 7f, 7f) }, leg, 0.8f);

        Glow(p + new Vector2(0, -1f), 2.5f + charge * 2f, Acid with { A = 0.3f + charge * 0.7f }, 0.6f + charge * 1.2f);
        // Domed carapace, split down the middle, with a forward horn.
        Poly(p, d, shell, new(-8f, 4f), new(-7f, -2f), new(-3f, -5.5f), new(2f, -6f), new(6f, -3.5f), new(8f, 2f), new(7f, 4f));
        Poly(p, d, shell, new(4f, -4.5f), new(7.5f, -9.5f), new(6.5f, -3.5f));
        DrawPolyline(new[] { p + new Vector2(-7f * d, -2f), p + new Vector2(-3f * d, -5.5f), p + new Vector2(2f * d, -6f), p + new Vector2(6f * d, -3.5f) }, Acid with { A = 0.55f }, 0.5f);
        DrawLine(p + new Vector2(-1f * d, -5.8f), p + new Vector2(-2f * d, 4f), Acid with { A = 0.25f + charge * 0.5f }, 0.6f); // glowing seam
        // Mouth tube aiming at you.
        Vector2 mouth = p + aim * 4.5f + new Vector2(0, 1f);
        DrawLine(mouth, mouth + aim * 4.5f, shell, 2.4f);
        Glow(mouth + aim * 4.8f, 0.6f, Acid, 0.4f + charge);
        Glow(p + new Vector2(5.2f * d, -1f), 0.45f, EyeRed, 1f);
    }

    private void DrawProjectile(Projectile p)
    {
        Vector2 pos = p.Pos.ToGodot();
        Vector2 v = p.Vel.ToGodot();
        if (p.Team < 0 && p.Kind == ProjKind.Spit)
        {
            Glow(pos, 1.3f, Acid, 1.2f);
            DrawLine(pos - v * 1.5f, pos, Acid with { A = 0.4f }, 1.4f, true);
            return;
        }
        Color c = p.Owner >= 0 ? SpiderColor(Sim!.Spiders[p.Owner]).Lightened(0.35f) : Acid;
        switch (p.Kind)
        {
            case ProjKind.Pellet:
                DrawLine(pos - v * 0.5f, pos, c with { A = 0.25f }, 2.5f, true);
                DrawLine(pos - v * 0.5f, pos, Colors.White.Lerp(c, 0.4f), 0.8f, true);
                break;
            case ProjKind.Rail:
            {
                var rail = new Color(0.45f, 0.75f, 1f);
                DrawLine(pos - v * 1.6f, pos, rail with { A = 0.2f }, 4f, true);
                DrawLine(pos - v * 1.6f, pos, Colors.White.Lerp(rail, 0.3f), 1.2f, true);
                Glow(pos, 1.1f, rail, 1f);
                break;
            }
            case ProjKind.Rocket:
            {
                Vector2 d = v.Normalized();
                DrawLine(pos - d * 4f, pos + d * 2f, new Color(0.25f, 0.28f, 0.22f), 2.6f, true);
                DrawCircle(pos + d * 2f, 1.2f, new Color(0.7f, 0.2f, 0.15f));
                Glow(pos - d * 5f, 1f + Mathf.Sin(_time * 50f) * 0.3f, new Color(1f, 0.6f, 0.2f), 1f);
                if (Engine.GetProcessFrames() % 2 == 0)
                    _particles.Add(new Particle { Pos = pos - d * 5f, Vel = -d * 0.3f, Life = 0.6f, MaxLife = 0.6f, Size = 1.6f, Gravity = -0.01f, Color = new Color(0.3f, 0.3f, 0.32f, 0.5f) });
                break;
            }
            case ProjKind.Grenade:
            {
                bool blink = p.Life < 30 && (p.Life / 4) % 2 == 0;
                DrawCircle(pos, 2.2f, new Color(0.18f, 0.2f, 0.15f));
                DrawCircle(pos + new Vector2(-0.6f, -0.6f), 0.7f, new Color(0.5f, 0.55f, 0.45f));
                Glow(pos + new Vector2(0, -2f), 0.45f, blink ? Colors.White : new Color(1f, 0.3f, 0.2f), 0.8f);
                break;
            }
            case ProjKind.Mine:
            {
                bool armed = p.Stuck && p.Timer >= 45;
                DrawCircle(pos, 2.8f, new Color(0.2f, 0.17f, 0.12f));
                DrawArc(pos, 2.8f, 0, Mathf.Tau, 12, new Color(0.05f, 0.04f, 0.03f), 0.6f);
                var lamp = armed ? new Color(1f, 0.2f, 0.12f) : new Color(1f, 0.75f, 0.2f);
                if (!armed || Mathf.Sin(_time * 6f + p.Pos.X.ToFloat()) > 0) Glow(pos, 0.7f, lamp, armed ? 1.2f : 0.6f);
                if (armed) DrawArc(pos, 14f, 0, Mathf.Tau, 24, lamp with { A = 0.08f }, 0.6f);
                break;
            }
            case ProjKind.Saw:
            {
                float r = 3.4f;
                DrawCircle(pos, r + 2.5f, c with { A = 0.08f });
                DrawCircle(pos, r, new Color(0.35f, 0.35f, 0.4f));
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.Tau / 8 + _time * 30f;
                    DrawLine(pos + Vector2.Right.Rotated(a) * r, pos + Vector2.Right.Rotated(a + 0.35f) * (r + 1.4f), new Color(0.8f, 0.82f, 0.88f), 0.7f);
                }
                DrawCircle(pos, 1f, c);
                break;
            }
            default:
                DrawLine(pos - v * 1.1f, pos, c with { A = 0.25f }, 3.2f, true);
                DrawLine(pos - v * 1.1f, pos, Colors.White.Lerp(c, 0.4f), 1f, true);
                break;
        }
    }
}
