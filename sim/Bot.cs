namespace SpiderCore;

// CPU spiders. They think inside the sim (seeded RNG, integer math), so a bot behaves
// identically on both peers and costs no bandwidth.
public sealed partial class Sim
{
    private SpiderInput BotThink(Spider s)
    {
        if (!s.Alive) return default;

        Spider? rival = NearestSpider(s.Pos, Fx.FromInt(2000), needSight: false, exceptTeam: s.Team);
        Enemy? bug = NearestEnemy(s.Pos);
        V2? target = rival?.Pos ?? bug?.Pos;

        // Unarmed: go grab the nearest crate first.
        V2? goal = target;
        if (s.Weapon == WeaponKind.None)
        {
            Crate? crate = null;
            long best = long.MaxValue;
            foreach (var c in Crates)
            {
                if (c.Respawn > 0) continue;
                long d = (c.Pos - s.Pos).LenSqRaw;
                if (d < best) { best = d; crate = c; }
            }
            if (crate != null) goal = crate.Pos;
        }

        var inp = new SpiderInput();
        if (goal is not V2 g) return inp;

        Fx dx = g.X - s.Pos.X, dy = g.Y - s.Pos.Y;
        var (_, keepAway, maxRange) = BotRanges(s.Weapon);
        bool wantsRange = s.Weapon != WeaponKind.None && !Weapons.IsBlade(s.Weapon) && goal == target;
        bool closeEnough = wantsRange && (g - s.Pos).WithinRadius(Fx.FromInt(System.Math.Max(keepAway + 20, maxRange / 3)))
                           && Level.LineClear(s.Pos, g);

        // Path toward the goal (jump-aware search, refreshed a few times a second).
        int dirX = 0, dirY = 0;
        if (!closeEnough)
        {
            (dirX, dirY) = PathStep(s, Level.CellOf(g.X), Level.CellOf(g.Y));
            if (dirX == 0 && dirY == 0)
            {
                // No path (or already there): head straight for it.
                dirX = Fx.Abs(dx) > Fx.FromInt(4) ? Fx.Sign(dx) : 0;
                dirY = Fx.Abs(dy) > Fx.FromInt(4) ? Fx.Sign(dy) : 0;
            }
            else
            {
                // Centre on the cell line we're moving along so we don't snag corners.
                V2 next = Level.CellCenter(Level.CellOf(s.Pos.X) + dirX, Level.CellOf(s.Pos.Y) + dirY);
                if (dirX == 0 && Fx.Abs(next.X - s.Pos.X) > Fx.FromInt(3)) dirX = Fx.Sign(next.X - s.Pos.X);
            }
        }

        // Saber: circle at a short distance, back off while the lunge recharges.
        if (Weapons.IsBlade(s.Weapon) && goal == target && (g - s.Pos).WithinRadius(Fx.FromInt(40)))
        {
            bool recharging = s.Cooldown > 0;
            bool tooClose = (g - s.Pos).WithinRadius(Fx.FromInt(22));
            dirX = recharging || tooClose ? -Fx.Sign(dx) : 0;
            dirY = 0;
        }
        if (dirX > 0) inp.Buttons |= Buttons.Right;
        if (dirX < 0) inp.Buttons |= Buttons.Left;
        if (dirY < 0) inp.Buttons |= Buttons.Up;
        if (dirY > 0) inp.Buttons |= Buttons.Down;

        // Jump when the path goes up (and keep holding for full height), drop through
        // one-way platforms when it goes down, hop now and then if stuck.
        if (dirY < 0 && s.Surface is Surface.Floor or Surface.None)
            inp.Buttons |= Buttons.Jump;
        else if (dirY > 0 && s.Surface == Surface.Floor)
            inp.Buttons |= Buttons.Down | Buttons.Jump;
        else if (s.Surface == Surface.Floor && dirX != 0 && Fx.Abs(s.Vel.X) < Fx.Frac(1, 10) && _rng.Chance(3))
            inp.Buttons |= Buttons.Jump;
        // Jump needs a fresh press each time.
        if ((inp.Buttons & Buttons.Jump) != 0 && (s.Prev & Buttons.Jump) != 0 && s.Surface == Surface.Floor)
            inp.Buttons &= ~Buttons.Jump;

        // Web: when the goal is well above, sling up toward it for a while.
        V2 aim;
        if (s.BotWebHold > 0)
        {
            s.BotWebHold--;
            inp.Buttons |= Buttons.Web;
            aim = new V2(Fx.Frac(Fx.Sign(dx) * 6, 10), -Fx.One);
        }
        else
        {
            if (dy < -Fx.FromInt(64) && dirY < 0 && s.Surface == Surface.None && _rng.Chance(2))
                s.BotWebHold = 30 + _rng.Range(20);
            aim = target is V2 t ? t - s.Pos : new V2(Fx.FromInt(Fx.Sign(dx) | 1), Fx.Zero);
        }

        // Shoot when there's a clear line; a bit of aim wobble keeps them beatable.
        if (target is V2 tgt && s.Weapon != WeaponKind.None && Level.LineClear(s.Pos, tgt))
        {
            long distSq = (tgt - s.Pos).LenSqRaw;
            var (minRange, _, range) = BotRanges(s.Weapon);
            // Explosives: never at point blank (the blast would take the bot too).
            bool inRange = distSq < Sq(range) && distSq > Sq(minRange);
            if (inRange || s.BeamTimer > 0)
            {
                // Edge-triggered weapons need a release between presses.
                bool edge = s.Weapon is not (WeaponKind.Blaster or WeaponKind.AutoShotgun);
                // Blades don't lunge on every opening: wait for a moment, like a duelist.
                bool commit = !Weapons.IsBlade(s.Weapon) || _rng.Chance(6);
                if (s.Weapon == WeaponKind.Mines) commit = _rng.Chance(3);
                if (commit && inRange && (!edge || (s.Prev & Buttons.Fire) == 0)) inp.Buttons |= Buttons.Fire;
                aim = tgt - s.Pos;
                // Lobbed weapons: aim above the target, more for far ones.
                if (s.Weapon is WeaponKind.GrenadeLauncher or WeaponKind.Mines)
                    aim.Y -= Fx.Abs(aim.X) / 3;
            }
        }

        V2 dir = aim.Normalized();
        int jitter = 14;
        inp.AimX = (sbyte)System.Math.Clamp((dir.X * 110).ToInt() + _rng.Range(jitter * 2 + 1) - jitter, -127, 127);
        inp.AimY = (sbyte)System.Math.Clamp((dir.Y * 110).ToInt() + _rng.Range(jitter * 2 + 1) - jitter, -127, 127);
        return inp;
    }

    private static readonly (int, int)[] Neighbours = { (1, 0), (-1, 0), (0, -1), (0, 1) };
    private const int AirBudget = 6; // a jump: ~3 tiles up (2 each) or ~6 across (1 each)

    // Forward BFS from the bot over (cell, air budget). Standing on a floor or clinging to
    // any surface refills the budget; going up through open air costs 2, sideways costs 1,
    // dropping is free and lets you drift. Returns the first step of the shortest path.
    private (int, int) PathStep(Spider s, int gc, int gr)
    {
        int sc = Level.CellOf(s.Pos.X), sr = Level.CellOf(s.Pos.Y);
        int key = (gr * 4096 + gc) * 65536 + sr * 256 + sc;
        if (s.BotFieldKey == key && Tick - s.BotPathTick < 10) return (s.BotDirX, s.BotDirY);
        s.BotFieldKey = key;
        s.BotPathTick = Tick;
        s.BotDirX = s.BotDirY = 0;

        int w = Level.Width, h = Level.Height, B = AirBudget + 1;
        if (gc < 0 || gr < 0 || gc >= w || gr >= h || sc < 0 || sr < 0 || sc >= w || sr >= h) return (0, 0);
        int n = w * h * B;
        if (s.BotField == null || s.BotField.Length != n) s.BotField = new int[n];
        var parent = s.BotField;
        Array.Fill(parent, -1);

        int startB = Standing(sc, sr) ? AirBudget : 2;
        int start = (sr * w + sc) * B + startB;
        parent[start] = start;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        int found = -1;
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            int cell = cur / B, budget = cur % B;
            int c = cell % w, r = cell / w;
            if (c == gc && r == gr) { found = cur; break; }
            foreach (var (ox, oy) in Neighbours)
            {
                int nc = c + ox, nr = r + oy;
                if (nc < 0 || nr < 0 || nc >= w || nr >= h) continue;
                Tile t = Level.At(nc, nr);
                if (t == Tile.Solid || t == Tile.Spikes) continue;
                int nb;
                if (Standing(nc, nr)) nb = AirBudget;
                else if (oy < 0) { if (budget < 2) continue; nb = budget - 2; }
                else if (oy > 0) nb = Math.Max(budget, 2);
                else { if (budget < 1) continue; nb = budget - 1; }
                int next = (nr * w + nc) * B + nb;
                if (parent[next] != -1) continue;
                parent[next] = cur;
                queue.Enqueue(next);
            }
        }
        if (found < 0) return (0, 0);

        // Walk back to the step right after the start.
        int step = found;
        while (parent[step] != start && parent[step] != step) step = parent[step];
        int scell = step / B;
        s.BotDirX = scell % w - sc;
        s.BotDirY = scell / w - sr;
        return (s.BotDirX, s.BotDirY);
    }

    // A spider can stand on a floor or cling to any adjacent surface.
    private bool Standing(int c, int r)
    {
        Tile below = Level.At(c, r + 1);
        return below == Tile.Solid || below == Tile.Platform || Crawlable(c, r);
    }

    private bool Crawlable(int c, int r)
    {
        foreach (var (ox, oy) in Neighbours)
            if (Level.At(c + ox, r + oy) == Tile.Solid) return true;
        return false;
    }

    // (don't fire closer than, preferred standoff, max range) in pixels.
    private static (int min, int keepAway, int max) BotRanges(WeaponKind k) => k switch
    {
        WeaponKind.Blaster => (0, 60, 240),
        WeaponKind.Shotgun or WeaponKind.AutoShotgun => (0, 30, 110),
        WeaponKind.Railvolver => (0, 90, 320),
        WeaponKind.LaserCannon => (0, 80, 280),
        WeaponKind.Hecksaw => (0, 60, 200),
        WeaponKind.RocketLauncher => (60, 100, 280),
        WeaponKind.GrenadeLauncher => (50, 80, 170),
        WeaponKind.Mines => (40, 60, 110),
        WeaponKind.BigBlade or WeaponKind.Spear => (0, 0, 65),
        _ when Weapons.IsBlade(k) => (0, 0, 55),
        _ => (0, 0, 0),
    };

    private static long Sq(int px) => (long)px * px << (2 * Fx.FractionBits);

    private Enemy? NearestEnemy(V2 from)
    {
        Enemy? best = null;
        long bestD = long.MaxValue;
        foreach (var e in Enemies)
        {
            if (e.Friendly) continue;
            long d = (e.Pos - from).LenSqRaw;
            if (d < bestD) { bestD = d; best = e; }
        }
        return best;
    }
}
