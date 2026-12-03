using System.Buffers.Binary;

namespace SpiderCore;

public enum Phase : byte
{
    Playing,
    Intermission, // waves: breather between waves; versus: round over, next round soon
    Clear,        // story: level beaten, next level soon
    PerkChoice,   // waves: every few waves, each spider picks a perk card
    GameOver,
    Won,          // story finished / parkour finished / versus match won
}

// The whole game state and its 60 Hz step. Pure C#, integer math only, no Godot: the view
// reads it, lockstep feeds it inputs, and every peer stays bit-identical.
public sealed partial class Sim
{
    // --- tuning (pixels, ticks) -------------------------------------------------------
    public static readonly Fx Gravity = Fx.Frac(28, 100);
    public static readonly Fx MaxFall = Fx.FromInt(6);
    public static readonly Fx MaxSpeed = Fx.FromInt(9);
    public static readonly Fx RunAccel = Fx.Frac(45, 100);
    public static readonly Fx AirAccel = Fx.Frac(28, 100);
    public static readonly Fx MaxRun = Fx.Frac(26, 10);
    public static readonly Fx GroundFriction = Fx.Frac(35, 100);
    public static readonly Fx AirDrag = Fx.Frac(4, 100);
    public static readonly Fx JumpVel = Fx.Frac(54, 10);
    public static readonly Fx WallJumpX = Fx.Frac(34, 10);
    public static readonly Fx WallJumpY = Fx.Frac(48, 10);
    public static readonly Fx ClimbSpeed = Fx.Frac(19, 10);
    public static readonly Fx CeilingSpeed = Fx.Frac(21, 10);
    public static readonly Fx WebSpeed = Fx.FromInt(10);
    public static readonly Fx WebMaxLen = Fx.FromInt(210);
    public static readonly Fx RopeMin = Fx.FromInt(14);
    public static readonly Fx RopeReel = Fx.Frac(22, 10);
    public static readonly Fx SwingAccel = Fx.Frac(22, 100);
    public static readonly Fx RopeJumpBoost = Fx.FromInt(3);
    public static readonly Fx SaberLen = Fx.FromInt(18);
    public static readonly Fx SaberLungeLen = Fx.FromInt(24);

    public const int StartLives = 5;

    // --- state --------------------------------------------------------------------------
    public MatchConfig Config { get; }
    public GameMode Mode => Config.Mode;
    public LevelDef Def { get; private set; } = null!;
    public Level Level { get; private set; } = null!;
    public int LevelIndex { get; private set; }

    public Phase Phase { get; private set; }
    public int PhaseTimer { get; private set; }
    public uint Tick { get; private set; }

    public int Lives { get; private set; } = StartLives;
    public int Score { get; private set; }
    public int Wave { get; private set; }
    public int ParkourTicks { get; private set; }
    public int[] TeamScores { get; } = new int[4];
    public int RoundWinner { get; private set; } = -1;

    public readonly List<Spider> Spiders = new();
    public readonly List<Enemy> Enemies = new();
    public readonly List<Projectile> Projectiles = new();
    public readonly List<Crate> Crates = new();
    public readonly List<Checkpoint> Checkpoints = new();
    public readonly List<V2> Portals = new();
    public V2? Goal { get; private set; }
    public readonly List<SimEvent> Events = new();

    private readonly Rng _rng;
    private int _checkpoint = -1;
    private int _waveToSpawn, _waveSpawnCd, _portalIdx;

    public Sim(MatchConfig config)
    {
        Config = config;
        _rng = new Rng(config.Seed);
        for (int i = 0; i < config.SpiderCount; i++)
        {
            Spiders.Add(new Spider
            {
                Index = i,
                IsBot = i >= config.Humans,
                Team = config.Mode == GameMode.Versus ? config.Teams[i] : 0,
            });
        }
        LoadLevel(config.LevelIndex);
    }

    public IReadOnlyList<LevelDef> LevelList => Levels.For(Mode);
    public bool IsCoop => Mode != GameMode.Versus;

    public void LoadLevel(int index, bool keepProgress = false)
    {
        var list = LevelList;
        LevelIndex = System.Math.Clamp(index, 0, list.Count - 1);
        Def = list[LevelIndex];
        Level = new Level(Def.Name, Def.Rows);
        _checkpoint = -1;
        ParkourTicks = 0;

        Checkpoints.Clear();
        Portals.Clear();
        Goal = null;
        foreach (var sp in Level.Spawns)
        {
            V2 c = Level.CellCenter(sp.Col, sp.Row);
            switch (sp.Kind)
            {
                case SpawnKind.Checkpoint: Checkpoints.Add(new Checkpoint { Pos = c }); break;
                case SpawnKind.Goal: Goal = c; break;
                case SpawnKind.Portal: Portals.Add(c); break;
            }
        }

        ResetWorld();
        foreach (var s in Spiders) RespawnAt(s, Level.Start(s.Index), invuln: 60);
        SpawnFriendlyWasps();

        if (Mode == GameMode.Waves)
        {
            if (!keepProgress)
            {
                Wave = 0;
                Lives = WaveStartLives;
            }
            SetPhase(Phase.Intermission);
        }
        else SetPhase(Phase.Playing);
    }

    // Enemies, crates and shots back to the level's initial layout.
    private void ResetWorld()
    {
        Enemies.Clear();
        Projectiles.Clear();
        Crates.Clear();
        foreach (var sp in Level.Spawns)
        {
            V2 c = Level.CellCenter(sp.Col, sp.Row);
            switch (sp.Kind)
            {
                case SpawnKind.Ant or SpawnKind.Wasp or SpawnKind.Turret:
                    if (Mode == GameMode.Story) SpawnEnemy((EnemyKind)(byte)sp.Kind, c);
                    break;
                case SpawnKind.Blaster: Crates.Add(new Crate { Kind = WeaponKind.Blaster, BaseKind = WeaponKind.Blaster, Pos = c }); break;
                case SpawnKind.Saber: Crates.Add(new Crate { Kind = WeaponKind.Saber, BaseKind = WeaponKind.Saber, Pos = c }); break;
                case SpawnKind.Shotgun: Crates.Add(new Crate { Kind = WeaponKind.Shotgun, BaseKind = WeaponKind.Shotgun, Pos = c }); break;
            }
        }
    }

    private Enemy SpawnEnemy(EnemyKind kind, V2 pos)
    {
        var e = new Enemy { Kind = kind, Pos = pos };
        switch (kind)
        {
            case EnemyKind.Ant: e.HalfW = Fx.FromInt(6); e.HalfH = Fx.FromInt(5); e.Hp = 2; e.Dir = -1; break;
            case EnemyKind.Wasp: e.HalfW = Fx.FromInt(6); e.HalfH = Fx.FromInt(6); e.Hp = 2; break;
            case EnemyKind.Turret:
                e.HalfW = Fx.FromInt(7); e.HalfH = Fx.FromInt(7); e.Hp = 4;
                e.Pos.Y = pos.Y + Fx.FromInt(Level.TileSize / 2) - e.HalfH; // sit on the tile's floor
                break;
        }
        Enemies.Add(e);
        return e;
    }

    private void SetPhase(Phase p)
    {
        Phase = p;
        PhaseTimer = 0;
    }

    private void Emit(EventKind k, V2 pos, int who = -1) => Events.Add(new SimEvent(k, pos, who));

    // --- step ---------------------------------------------------------------------------

    // humanInputs[i] drives spider i for i < Humans; bots think for themselves.
    public void Step(ReadOnlySpan<SpiderInput> humanInputs)
    {
        Events.Clear();
        Tick++;
        PhaseTimer++;

        switch (Phase)
        {
            case Phase.Playing:
            case Phase.Intermission:
                UpdateWorld(humanInputs);
                UpdateModeRules();
                break;
            case Phase.PerkChoice:
                UpdatePerkChoice(humanInputs);
                break;
            case Phase.Clear:
                if (PhaseTimer >= 180)
                {
                    if (LevelIndex + 1 < LevelList.Count) LoadLevel(LevelIndex + 1);
                    else SetPhase(Phase.Won);
                }
                break;
            case Phase.GameOver:
                if (Mode == GameMode.Story && PhaseTimer >= 300)
                {
                    Lives = StartLives;
                    Score = 0;
                    foreach (var s in Spiders) { s.Weapon = WeaponKind.None; s.Ammo = 0; }
                    LoadLevel(LevelIndex);
                }
                break;
        }
    }

    private void UpdateWorld(ReadOnlySpan<SpiderInput> humanInputs)
    {
        if (SlowMo > 0) SlowMo--;
        foreach (var s in Spiders)
        {
            SpiderInput inp = s.IsBot ? BotThink(s)
                : s.Index < humanInputs.Length ? humanInputs[s.Index] : default;
            if (s.Alive) UpdateSpider(s, inp);
            else s.DeadTimer++;
            s.Prev = inp.Buttons;
        }

        UpdateProjectiles();
        UpdateEnemies();
        UpdateSabers();
        UpdateContacts();
        UpdatePickups();
    }

    // --- spiders ------------------------------------------------------------------------

    private void UpdateSpider(Spider s, SpiderInput inp)
    {
        Buttons held = inp.Buttons;
        Buttons pressed = held & ~s.Prev;
        bool Hold(Buttons b) => (held & b) != 0;
        bool Press(Buttons b) => (pressed & b) != 0;

        s.Aim = inp.AimDir();
        if (s.Invuln > 0) s.Invuln--;
        if (s.StickCooldown > 0) s.StickCooldown--;
        if (s.Coyote > 0) s.Coyote--;
        if (s.JumpBuffer > 0) s.JumpBuffer--;
        if (s.DropTimer > 0) s.DropTimer--;
        if (Press(Buttons.Jump)) s.JumpBuffer = 6;

        UpdateWeb(s, Hold(Buttons.Web), Press(Buttons.Web));
        bool anchored = s.Web == WebState.Anchored;

        // Which surface are we crawling on? Spiders stick to anything they touch.
        bool platforms = s.DropTimer == 0;
        Contacts c = Physics.Probe(Level, s.Pos, Spider.HalfW, Spider.HalfH, platforms);
        bool canStick = s.StickCooldown == 0 && !anchored;
        bool wallL = c.Left && canStick && !Hold(Buttons.Right);
        bool wallR = c.Right && canStick && !Hold(Buttons.Left);
        bool ceil = c.Ceiling && canStick && !Hold(Buttons.Down);

        Surface surf;
        if (s.Surface == Surface.WallLeft && wallL && !(c.Floor && Hold(Buttons.Down))) surf = Surface.WallLeft;
        else if (s.Surface == Surface.WallRight && wallR && !(c.Floor && Hold(Buttons.Down))) surf = Surface.WallRight;
        else if (s.Surface == Surface.Ceiling && ceil) surf = Surface.Ceiling;
        else if (c.Floor)
            surf = wallL && Hold(Buttons.Left) ? Surface.WallLeft
                 : wallR && Hold(Buttons.Right) ? Surface.WallRight
                 : Surface.Floor;
        else if (wallL) surf = Surface.WallLeft;
        else if (wallR) surf = Surface.WallRight;
        else if (ceil) surf = Surface.Ceiling;
        else surf = Surface.None;
        s.Surface = surf;

        // Perk-adjusted movement numbers for this spider.
        Fx maxRun = s.Has(Perk.FastLegs) ? MaxRun * Fx.Frac(13, 10) : MaxRun;
        Fx airAccel = s.Has(Perk.Aerodynamics) ? AirAccel * Fx.Frac(17, 10) : AirAccel;
        Fx gravity = s.Has(Perk.Floaty) ? Gravity * Fx.Frac(3, 4) : Gravity;
        Fx maxFall = s.Has(Perk.Floaty) ? MaxFall * Fx.Frac(3, 4) : MaxFall;
        Fx swing = s.Has(Perk.PowerWeb) ? SwingAccel * Fx.Frac(16, 10) : SwingAccel;
        Fx reel = s.Has(Perk.PowerWeb) ? RopeReel * 2 : RopeReel;

        int moveX = (Hold(Buttons.Right) ? 1 : 0) - (Hold(Buttons.Left) ? 1 : 0);
        int moveY = (Hold(Buttons.Down) ? 1 : 0) - (Hold(Buttons.Up) ? 1 : 0);

        if (anchored)
        {
            // Swinging: gravity + horizontal pumping; up/down reel the silk in and out.
            s.Vel.X += swing * moveX;
            s.Vel.Y = Fx.Min(s.Vel.Y + gravity, maxFall);
            if (moveY < 0) s.RopeLen = Fx.Max(RopeMin, s.RopeLen - reel);
            if (moveY > 0) s.RopeLen = Fx.Min(WebMaxLen, s.RopeLen + reel);
            // Objectification: reeling in also drags the bug toward you.
            if (moveY < 0 && s.WebTarget is Enemy hooked && hooked.Kind != EnemyKind.Turret)
                hooked.Vel += (s.Pos - hooked.Pos).Normalized() * (s.Has(Perk.PowerWeb) ? Fx.Frac(5, 10) : Fx.Frac(25, 100));
            if (Press(Buttons.Jump))
            {
                s.Web = WebState.None;
                s.Vel.Y -= RopeJumpBoost;
                s.StickCooldown = 6;
                Emit(EventKind.Jump, s.Pos, s.Index);
            }
            else ApplyRope(s);
        }
        else switch (surf)
        {
            case Surface.Floor:
                s.Coyote = 6;
                s.Vel.X = moveX != 0
                    ? Fx.Clamp(s.Vel.X + RunAccel * moveX, -maxRun, maxRun)
                    : Fx.Approach(s.Vel.X, Fx.Zero, GroundFriction);
                if (Fx.Abs(s.Vel.X) > maxRun) s.Vel.X = Fx.Approach(s.Vel.X, Fx.Zero, GroundFriction); // recoil bleeds off
                s.Vel.Y = Fx.Min(s.Vel.Y + gravity, maxFall);
                if (s.JumpBuffer > 0)
                {
                    if (Hold(Buttons.Down) && Physics.OnPlatform(Level, s.Pos, Spider.HalfW, Spider.HalfH))
                        s.DropTimer = 12;
                    else FloorJump(s);
                    s.JumpBuffer = 0;
                }
                break;

            case Surface.WallLeft:
            case Surface.WallRight:
            {
                int away = surf == Surface.WallLeft ? 1 : -1;
                // Up/down climb; with neither held, pushing into the wall climbs up it.
                int climb = moveY != 0 ? moveY : moveX == -away ? -1 : 0;
                s.Vel.X = Fx.Zero;
                s.Vel.Y = Fx.Approach(s.Vel.Y, ClimbSpeed * climb, Fx.Frac(4, 10));
                if (s.JumpBuffer > 0)
                {
                    s.Vel.X = WallJumpX * away;
                    s.Vel.Y = s.Has(Perk.StrongLegs) ? -WallJumpY * Fx.Frac(118, 100) : -WallJumpY;
                    s.Surface = Surface.None;
                    s.StickCooldown = 10;
                    s.JumpBuffer = 0;
                    s.JumpCut = false;
                    Emit(EventKind.Jump, s.Pos, s.Index);
                }
                break;
            }

            case Surface.Ceiling:
                s.Vel.Y = Fx.Zero;
                s.Vel.X = Fx.Approach(s.Vel.X, CeilingSpeed * moveX, Fx.Frac(4, 10));
                if (s.JumpBuffer > 0)
                {
                    s.Surface = Surface.None;
                    s.Vel.Y = Fx.One;
                    s.StickCooldown = 10;
                    s.JumpBuffer = 0;
                }
                break;

            default: // airborne
                if (moveX != 0)
                {
                    if (s.Vel.X * moveX < maxRun) s.Vel.X += airAccel * moveX;
                }
                else s.Vel.X = Fx.Approach(s.Vel.X, Fx.Zero, s.Has(Perk.Aerodynamics) ? AirDrag * 3 : AirDrag);
                Fx g = gravity;
                if (s.LungeTimer > 0) g = gravity / 4;
                else if (s.JumpCut && s.Vel.Y < Fx.Zero && !Hold(Buttons.Jump)) g = gravity * 2;
                s.Vel.Y = Fx.Min(s.Vel.Y + g, maxFall);
                if (s.JumpBuffer > 0 && s.Coyote > 0)
                {
                    FloorJump(s);
                    s.JumpBuffer = 0;
                }
                break;
        }

        UpdateWeapon(s, Hold(Buttons.Fire), Press(Buttons.Fire));

        s.Vel.X = Fx.Clamp(s.Vel.X, -MaxSpeed, MaxSpeed);
        s.Vel.Y = Fx.Clamp(s.Vel.Y, -MaxSpeed, MaxSpeed);

        Surface before = s.Surface;
        Contacts after = Physics.Move(Level, ref s.Pos, ref s.Vel, Spider.HalfW, Spider.HalfH, s.DropTimer == 0);

        // Climbed past the top of a wall: hop up onto the ledge instead of hanging in the air.
        if ((before == Surface.WallLeft && !after.Left) || (before == Surface.WallRight && !after.Right))
        {
            int toward = before == Surface.WallLeft ? -1 : 1;
            if (moveY < 0 || (moveY == 0 && moveX == toward))
            {
                s.Vel.Y = -Fx.Frac(28, 10);
                s.Vel.X = Fx.Frac(16, 10) * toward;
            }
            s.Surface = Surface.None;
        }

        // Hazards.
        Fx two = Fx.FromInt(2);
        if (Level.BoxHits(s.Pos.X - Spider.HalfW + two, s.Pos.Y - Spider.HalfH + two,
                          s.Pos.X + Spider.HalfW - two, s.Pos.Y + Spider.HalfH, Tile.Spikes))
            Kill(s, -1);
        if (s.Pos.Y > Level.PixelHeight + Fx.FromInt(32))
            Kill(s, -1);
    }

    private void FloorJump(Spider s)
    {
        s.Vel.Y = s.Has(Perk.StrongLegs) ? -JumpVel * Fx.Frac(118, 100) : -JumpVel;
        s.Surface = Surface.None;
        s.Coyote = 0;
        s.JumpCut = true;
        s.StickCooldown = 4;
        Emit(EventKind.Jump, s.Pos, s.Index);
    }

    private void UpdateWeb(Spider s, bool held, bool pressed)
    {
        if (!held)
        {
            s.Web = WebState.None;
            s.WebTarget = null;
            return;
        }
        if (s.Web == WebState.Anchored && s.WebTarget != null)
        {
            if (!s.WebTarget.Alive) { s.Web = WebState.None; s.WebTarget = null; return; }
            s.WebPos = s.WebTarget.Pos; // the silk rides along with the bug
        }
        if (pressed && s.Web == WebState.None)
        {
            s.Web = WebState.Flying;
            s.WebPos = s.Pos;
            s.WebDir = s.Aim;
            s.WebTravel = Fx.Zero;
            Emit(EventKind.WebShot, s.Pos, s.Index);
        }
        if (s.Web != WebState.Flying) return;

        // March the silk forward; it sticks to the first solid tile it touches.
        V2 step = s.WebDir * Fx.FromInt(2);
        for (int i = 0; i < 5; i++)
        {
            s.WebPos += step;
            s.WebTravel += Fx.FromInt(2);
            if (s.Has(Perk.Objectification))
            {
                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Friendly || !Physics.PointInBox(s.WebPos, e.Pos, e.HalfW, e.HalfH)) continue;
                    s.Web = WebState.Anchored;
                    s.WebTarget = e;
                    s.WebPos = e.Pos;
                    s.RopeLen = Fx.Clamp((s.WebPos - s.Pos).Length, RopeMin, WebMaxLen);
                    s.Surface = Surface.None;
                    Emit(EventKind.WebAttach, s.WebPos, s.Index);
                    return;
                }
            }
            if (Level.PointSolid(s.WebPos))
            {
                s.Web = WebState.Anchored;
                s.WebTarget = null;
                s.RopeLen = Fx.Clamp((s.WebPos - s.Pos).Length, RopeMin, WebMaxLen);
                s.Surface = Surface.None;
                Emit(EventKind.WebAttach, s.WebPos, s.Index);
                return;
            }
            if (s.WebTravel >= WebMaxLen)
            {
                s.Web = WebState.None; // missed: the silk falls slack until web is pressed again
                return;
            }
        }
    }

    // Position-based rope: if this tick's motion would overstretch the silk, steer the
    // velocity so we land exactly on the rope circle instead (keeps tangential speed).
    private void ApplyRope(Spider s)
    {
        V2 next = s.Pos + s.Vel;
        V2 d = next - s.WebPos;
        if (d.WithinRadius(s.RopeLen)) return;
        V2 target = s.WebPos + d.Normalized() * s.RopeLen;
        s.Vel = target - s.Pos;
    }

    // --- weapons ------------------------------------------------------------------------

    private static readonly (Fx cos, Fx sin)[] PelletSpread =
    {
        (Fx.Frac(96593, 100000), -Fx.Frac(25882, 100000)), // -15 deg
        (Fx.Frac(98769, 100000), -Fx.Frac(15643, 100000)), //  -9
        (Fx.Frac(99863, 100000), -Fx.Frac(5234, 100000)),  //  -3
        (Fx.Frac(99863, 100000), Fx.Frac(5234, 100000)),   //   3
        (Fx.Frac(98769, 100000), Fx.Frac(15643, 100000)),  //   9
        (Fx.Frac(96593, 100000), Fx.Frac(25882, 100000)),  //  15
    };

    private static Fx RecoilScale(Spider s) =>
        (s.Has(Perk.MuscleArms) ? Fx.Frac(4, 10) : Fx.One) * (s.Has(Perk.ImmovableObject) ? Fx.Frac(6, 10) : Fx.One);

    public static int MaxAmmo(Spider s, WeaponKind k) => s.Has(Perk.Efficiency) ? MaxAmmo(k) * 3 / 2 : MaxAmmo(k);

    public static int MaxAmmo(WeaponKind k) => k switch
    {
        WeaponKind.Blaster => 30,
        WeaponKind.Shotgun => 8,
        _ => 0,
    };

    private void UpdateWeapon(Spider s, bool held, bool pressed)
    {
        if (s.Cooldown > 0) s.Cooldown--;
        if (s.LungeTimer > 0) s.LungeTimer--;
        if (s.Cooldown > 0) return;

        switch (s.Weapon)
        {
            case WeaponKind.Blaster when held:
                Shoot(s, s.Aim * Fx.FromInt(8), 70, 1, pellet: false);
                s.Vel -= s.Aim * (Fx.Frac(5, 10) * RecoilScale(s));
                s.Cooldown = 8;
                s.Ammo--;
                Emit(EventKind.Shoot, s.Pos, s.Index);
                break;

            case WeaponKind.Shotgun when pressed:
                for (int i = 0; i < PelletSpread.Length; i++)
                {
                    var (cos, sin) = PelletSpread[i];
                    Fx speed = Fx.FromInt(7) - Fx.Frac(i % 3, 3);
                    Shoot(s, s.Aim.Rotate(cos, sin) * speed, 20, 1, pellet: true);
                }
                // Big kick: aim down and fire to rocket-jump.
                s.Vel -= s.Aim * (Fx.Frac(45, 10) * RecoilScale(s));
                s.Surface = Surface.None;
                s.StickCooldown = 6;
                s.Cooldown = 32;
                s.Ammo--;
                Emit(EventKind.Shotgun, s.Pos, s.Index);
                break;

            case WeaponKind.Saber when pressed:
                s.Vel = s.Aim * Fx.Frac(55, 10);
                s.Surface = Surface.None;
                s.StickCooldown = 8;
                s.LungeTimer = 12;
                s.Cooldown = 30;
                Emit(EventKind.SaberLunge, s.Pos, s.Index);
                break;
        }

        if ((s.Weapon == WeaponKind.Blaster || s.Weapon == WeaponKind.Shotgun) && s.Ammo <= 0)
            s.Weapon = WeaponKind.None;
    }

    private void Shoot(Spider s, V2 vel, int life, int dmg, bool pellet)
    {
        Projectiles.Add(new Projectile
        {
            Pos = s.Pos + s.Aim * Fx.FromInt(7),
            Vel = vel,
            Life = life,
            Team = s.Team,
            Owner = s.Index,
            Damage = dmg,
            Pellet = pellet,
        });
    }

    private void UpdateProjectiles()
    {
        bool frozen = BugsFrozenThisTick;
        foreach (var p in Projectiles)
        {
            if (frozen && p.Team < 0) continue;
            if (--p.Life <= 0) { p.Alive = false; continue; }
            V2 step = p.Vel / 2;
            for (int i = 0; i < 2 && p.Alive; i++)
            {
                p.Pos += step;
                if (Level.PointSolid(p.Pos)) p.Alive = false;
            }
        }
        Projectiles.RemoveAll(p => !p.Alive);
    }

    // Blade = segment from the body along the aim. Cuts bugs and rival spiders, and bats
    // hostile shots back where it points.
    public static Fx SaberReach(Spider s)
    {
        Fx len = s.LungeTimer > 0 ? SaberLungeLen : SaberLen;
        return s.Has(Perk.SizeMatters) ? len * Fx.Frac(14, 10) : len;
    }

    private void UpdateSabers()
    {
        Fx four = Fx.FromInt(4);
        Fx deflectR = Fx.FromInt(6);
        foreach (var s in Spiders)
        {
            if (!s.Alive || s.Weapon != WeaponKind.Saber) continue;
            Fx len = SaberReach(s);
            int dmg = s.LungeTimer > 0 ? 4 : 2;
            Fx thick = s.Has(Perk.ThickBlades) ? Fx.FromInt(4) : Fx.One;
            Fx knock = s.Has(Perk.ParticleTechnology) ? Fx.FromInt(5) : Fx.FromInt(2);
            if (AnyHas(Perk.FeebleEnemies)) knock = knock * 2;

            for (Fx t = four; t <= len; t += Fx.FromInt(3))
            {
                V2 pt = s.Pos + s.Aim * t;

                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Friendly || e.HitCooldown > 0) continue;
                    if (Physics.PointInBox(pt, e.Pos, e.HalfW + thick, e.HalfH + thick))
                    {
                        e.HitCooldown = 10;
                        if (e.Kind != EnemyKind.Turret) e.Vel += s.Aim * knock;
                        HurtEnemy(e, dmg, s.Index);
                        Emit(EventKind.SaberHit, pt, s.Index);
                        if (s.Has(Perk.Blademaster)) StartSlowMo(50);
                    }
                }

                foreach (var o in Spiders)
                {
                    if (o == s || !o.Alive || o.Team == s.Team) continue;
                    if (Physics.PointInBox(pt, o.Pos, Spider.HalfW + thick - Fx.One, Spider.HalfH + thick - Fx.One))
                        Kill(o, s.Index);
                }

                foreach (var p in Projectiles)
                {
                    if (p.Team == s.Team) continue;
                    if ((p.Pos - pt).WithinRadius(deflectR + thick - Fx.One))
                    {
                        Fx speed = Fx.Min(p.Vel.Length + Fx.FromInt(2), Fx.FromInt(9));
                        p.Vel = s.Aim * speed;
                        p.Team = s.Team;
                        p.Owner = s.Index;
                        p.Life = System.Math.Max(p.Life, 40);
                        Emit(EventKind.Deflect, p.Pos, s.Index);
                    }
                }
            }
        }
    }

    // --- enemies ------------------------------------------------------------------------

    private Spider? NearestSpider(V2 from, Fx range, bool needSight, int exceptTeam = int.MinValue)
    {
        Spider? best = null;
        long bestD = (long)range.Raw * range.Raw;
        foreach (var s in Spiders)
        {
            if (!s.Alive || s.Team == exceptTeam) continue;
            long d = (s.Pos - from).LenSqRaw;
            if (d > bestD) continue;
            if (needSight && !Level.LineClear(from, s.Pos)) continue;
            best = s;
            bestD = d;
        }
        return best;
    }

    private void UpdateEnemies()
    {
        bool fatigue = AnyHas(Perk.Fatigue);
        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            if (e.Friendly) { UpdateFriendlyWasp(e); continue; }
            if (BugsFrozenThisTick) continue;
            e.Timer++;
            if (e.HitCooldown > 0) e.HitCooldown--;

            switch (e.Kind)
            {
                case EnemyKind.Ant:
                {
                    e.Vel.X = Fx.Approach(e.Vel.X, (fatigue ? Fx.Frac(45, 100) : Fx.Frac(7, 10)) * e.Dir, Fx.Frac(2, 10));
                    e.Vel.Y = Fx.Min(e.Vel.Y + Gravity, MaxFall);
                    Contacts c = Physics.Move(Level, ref e.Pos, ref e.Vel, e.HalfW, e.HalfH);
                    if ((c.Left && e.Dir < 0) || (c.Right && e.Dir > 0)) e.Dir = -e.Dir;
                    else if (c.Floor)
                    {
                        // Turn around at ledges rather than walking off.
                        int col = Level.CellOf(e.Pos.X + (e.HalfW + Fx.FromInt(2)) * e.Dir);
                        int row = Level.CellOf(e.Pos.Y + e.HalfH + Fx.FromInt(2));
                        Tile below = Level.At(col, row);
                        if (below != Tile.Solid && below != Tile.Platform) e.Dir = -e.Dir;
                    }
                    if (e.Pos.Y > Level.PixelHeight + Fx.FromInt(32)) e.Alive = false;
                    break;
                }

                case EnemyKind.Wasp:
                {
                    Spider? t = NearestSpider(e.Pos, Fx.FromInt(160), needSight: true);
                    if (t != null)
                    {
                        V2 dir = (t.Pos - e.Pos).Normalized();
                        e.Vel += dir * Fx.Frac(7, 100);
                        Fx max = fatigue ? Fx.One : Fx.Frac(14, 10);
                        e.Vel.X = Fx.Clamp(e.Vel.X, -max, max);
                        e.Vel.Y = Fx.Clamp(e.Vel.Y, -max, max);
                        e.Dir = Fx.Sign(dir.X) >= 0 ? 1 : -1;
                    }
                    else
                    {
                        e.Vel.X = Fx.Approach(e.Vel.X, Fx.Zero, Fx.Frac(5, 100));
                        e.Vel.Y = (e.Timer / 40) % 2 == 0 ? Fx.Frac(25, 100) : -Fx.Frac(25, 100);
                    }
                    Physics.Move(Level, ref e.Pos, ref e.Vel, e.HalfW, e.HalfH, platforms: false);
                    break;
                }

                case EnemyKind.Turret:
                {
                    if (e.Timer < (fatigue ? 140 : 100)) break;
                    Spider? t = NearestSpider(e.Pos, Fx.FromInt(220), needSight: true);
                    if (t == null) break;
                    e.Timer = 0;
                    V2 dir = (t.Pos - e.Pos).Normalized();
                    e.Dir = Fx.Sign(dir.X) >= 0 ? 1 : -1;
                    Projectiles.Add(new Projectile
                    {
                        Pos = e.Pos + dir * Fx.FromInt(8),
                        Vel = dir * Fx.Frac(26, 10),
                        Life = 160,
                        Team = -1,
                        Owner = -1,
                        Damage = 1,
                    });
                    Emit(EventKind.TurretShot, e.Pos);
                    break;
                }
            }
        }
        Enemies.RemoveAll(e => !e.Alive);
    }

    private void HurtEnemy(Enemy e, int dmg, int by = -1)
    {
        if (!e.Alive) return;
        e.Hp -= dmg;
        if (e.Hp <= 0)
        {
            e.Alive = false;
            if (e.Friendly) { Emit(EventKind.EnemyDie, e.Pos, (int)e.Kind); return; }
            Score += 100;
            Emit(EventKind.EnemyDie, e.Pos, (int)e.Kind);
            if (by >= 0 && by < Spiders.Count && Spiders[by].Has(Perk.Adrenaline)) StartSlowMo(75);
        }
        else Emit(EventKind.EnemyHit, e.Pos);
    }

    // --- contacts -----------------------------------------------------------------------

    private static bool IsStomp(Spider s, V2 targetPos, Fx targetHalfH)
    {
        if (s.Vel.Y <= Fx.Zero) return false;
        Fx prevBottom = s.Pos.Y + Spider.HalfH - s.Vel.Y;
        return prevBottom <= targetPos.Y - targetHalfH + Fx.FromInt(4);
    }

    private void Bounce(Spider s)
    {
        s.Vel.Y = (s.Prev & Buttons.Jump) != 0 ? -Fx.FromInt(6) : -Fx.Frac(42, 10);
        s.Surface = Surface.None;
        s.JumpCut = false;
    }

    private void UpdateContacts()
    {
        foreach (var p in Projectiles)
        {
            if (!p.Alive) continue;
            if (p.Team >= 0)
            {
                foreach (var e in Enemies)
                {
                    if (e.Alive && !e.Friendly && Physics.PointInBox(p.Pos, e.Pos, e.HalfW, e.HalfH))
                    {
                        if (e.Kind != EnemyKind.Turret) e.Vel += AnyHas(Perk.FeebleEnemies) ? p.Vel / 2 : p.Vel / 4;
                        HurtEnemy(e, p.Damage, p.Owner);
                        p.Alive = false;
                        break;
                    }
                }
            }
            if (!p.Alive) continue;
            foreach (var s in Spiders)
            {
                if (!s.Alive || s.Team == p.Team) continue;
                if (Physics.PointInBox(p.Pos, s.Pos, Spider.HalfW, Spider.HalfH))
                {
                    p.Alive = false;
                    Kill(s, p.Owner);
                    break;
                }
            }
        }
        Projectiles.RemoveAll(p => !p.Alive);

        foreach (var s in Spiders)
        {
            if (!s.Alive) continue;

            foreach (var e in Enemies)
            {
                if (!e.Alive || e.Friendly || !Physics.BoxesOverlap(s.Pos, Spider.HalfW, Spider.HalfH, e.Pos, e.HalfW, e.HalfH)) continue;
                if (IsStomp(s, e.Pos, e.HalfH))
                {
                    HurtEnemy(e, 3, s.Index);
                    Score += 100;
                    Bounce(s);
                    Emit(EventKind.Stomp, e.Pos, s.Index);
                }
                else Kill(s, -1);
                if (!s.Alive) break;
            }
            if (!s.Alive) continue;

            // Versus: land on a rival to squash them.
            foreach (var o in Spiders)
            {
                if (o == s || !o.Alive || o.Team == s.Team) continue;
                if (!Physics.BoxesOverlap(s.Pos, Spider.HalfW, Spider.HalfH, o.Pos, Spider.HalfW, Spider.HalfH)) continue;
                if (IsStomp(s, o.Pos, Spider.HalfH) && o.Invuln == 0)
                {
                    Kill(o, s.Index);
                    Bounce(s);
                    Emit(EventKind.Stomp, o.Pos, s.Index);
                }
            }
        }
        Enemies.RemoveAll(e => !e.Alive);
    }

    private void UpdatePickups()
    {
        Fx pick = Fx.FromInt(8);
        foreach (var cr in Crates)
        {
            if (cr.Respawn > 0)
            {
                if (--cr.Respawn == 0)
                    cr.Kind = AnyHas(Perk.MoreParticleBlades) && _rng.Chance(45) ? WeaponKind.Saber : cr.BaseKind;
                continue;
            }
            foreach (var s in Spiders)
            {
                if (!s.Alive || !Physics.BoxesOverlap(s.Pos, Spider.HalfW, Spider.HalfH, cr.Pos, pick, pick)) continue;
                s.Weapon = cr.Kind;
                s.Ammo = MaxAmmo(s, cr.Kind);
                s.Cooldown = 10;
                cr.Respawn = AnyHas(Perk.SupplyChain) ? 300 : 600;
                Emit(EventKind.Pickup, cr.Pos, s.Index);
                break;
            }
        }

        if (Mode is GameMode.Story or GameMode.Parkour)
        {
            for (int i = 0; i < Checkpoints.Count; i++)
            {
                var cp = Checkpoints[i];
                if (cp.Active) continue;
                foreach (var s in Spiders)
                {
                    if (s.Alive && Physics.BoxesOverlap(s.Pos, Spider.HalfW, Spider.HalfH, cp.Pos, pick, Fx.FromInt(16)))
                    {
                        cp.Active = true;
                        _checkpoint = i;
                        Emit(EventKind.Checkpoint, cp.Pos, s.Index);
                        break;
                    }
                }
            }

            if (Goal is V2 g && Phase == Phase.Playing)
            {
                foreach (var s in Spiders)
                {
                    if (!s.Alive || !Physics.BoxesOverlap(s.Pos, Spider.HalfW, Spider.HalfH, g, pick, Fx.FromInt(16))) continue;
                    Emit(EventKind.LevelClear, g, s.Index);
                    if (Mode == GameMode.Story)
                    {
                        Score += 1000;
                        SetPhase(Phase.Clear);
                    }
                    else SetPhase(Phase.Won);
                    break;
                }
            }
        }
    }

    // --- life and death -----------------------------------------------------------------

    private void Kill(Spider s, int killer)
    {
        if (!s.Alive || s.Invuln > 0 || Phase is Phase.Clear or Phase.Won) return;
        if (s.Shield)
        {
            s.Shield = false;
            s.Invuln = 60;
            Emit(EventKind.ShieldBreak, s.Pos, s.Index);
            return;
        }
        s.Alive = false;
        s.WebTarget = null;
        s.DeadTimer = 0;
        s.Web = WebState.None;
        s.Weapon = WeaponKind.None;
        s.Ammo = 0;
        if (killer >= 0 && killer != s.Index) Spiders[killer].Kills++;
        if (Mode == GameMode.Story) Lives = System.Math.Max(0, Lives - 1);
        Emit(EventKind.SpiderDie, s.Pos, s.Index);
        if (s.Has(Perk.LastChance)) Explode(s.Pos, s.Index, s.Team);
    }

    private void RespawnAt(Spider s, V2 pos, int invuln)
    {
        s.Alive = true;
        s.Pos = pos;
        s.Vel = V2.Zero;
        s.Surface = Surface.None;
        s.Web = WebState.None;
        s.DeadTimer = 0;
        s.Invuln = invuln;
        s.LungeTimer = 0;
        s.Cooldown = 0;
        s.WebTarget = null;
        GrantSpawnShield(s);
        Emit(EventKind.SpiderRespawn, pos, s.Index);
    }

    private V2 RespawnPoint(int index) =>
        _checkpoint >= 0
            ? Checkpoints[_checkpoint].Pos + V2.Of(index * 12 - 6, 0)
            : Level.Start(index);

    private bool AnyAlive() => Spiders.Exists(s => s.Alive);

    private void UpdateModeRules()
    {
        switch (Mode)
        {
            case GameMode.Story: StoryRules(); break;
            case GameMode.Parkour: ParkourRules(); break;
            case GameMode.Waves: WaveRules(); break;
            case GameMode.Versus: VersusRules(); break;
        }
    }

    // Co-op like the classic platformers: a fallen partner pops back in next to the
    // survivor (costs a life); if everyone is down, back to the last checkpoint.
    private void StartSlowMo(int ticks)
    {
        if (SlowMo == 0) Emit(EventKind.SlowMo, Spiders[0].Pos);
        SlowMo = System.Math.Max(SlowMo, ticks);
    }

    // Beeplomacy wasp: hunts the nearest bug and stings it; ignores spiders.
    private void UpdateFriendlyWasp(Enemy w)
    {
        w.Timer++;
        if (w.HitCooldown > 0) w.HitCooldown--;
        Enemy? prey = null;
        long best = (long)Fx.FromInt(240).Raw * Fx.FromInt(240).Raw;
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.Friendly) continue;
            long d = (e.Pos - w.Pos).LenSqRaw;
            if (d < best) { best = d; prey = e; }
        }
        // No prey: stay near the first spider that's alive.
        V2? goal = prey?.Pos ?? Spiders.Find(s => s.Alive)?.Pos - V2.Of(0, 20);
        if (goal is V2 g)
        {
            V2 dir = (g - w.Pos).Normalized();
            w.Vel += dir * Fx.Frac(9, 100);
            Fx max = Fx.Frac(17, 10);
            w.Vel.X = Fx.Clamp(w.Vel.X, -max, max);
            w.Vel.Y = Fx.Clamp(w.Vel.Y, -max, max);
            w.Dir = Fx.Sign(dir.X) >= 0 ? 1 : -1;
        }
        Physics.Move(Level, ref w.Pos, ref w.Vel, w.HalfW, w.HalfH, platforms: false);
        if (prey != null && w.HitCooldown == 0 && Physics.BoxesOverlap(w.Pos, w.HalfW, w.HalfH, prey.Pos, prey.HalfW, prey.HalfH))
        {
            HurtEnemy(prey, 2);
            w.HitCooldown = 25;
            w.Hp--; // every sting costs it
            w.Vel = -w.Vel;
            if (w.Hp <= 0) HurtEnemy(w, 1);
        }
    }

    private void StoryRules()
    {
        if (Phase != Phase.Playing) return;
        if (!AnyAlive())
        {
            int waited = Spiders.Min(s => s.DeadTimer);
            if (waited < 120) return;
            if (Lives <= 0)
            {
                SetPhase(Phase.GameOver);
                Emit(EventKind.GameOver, Spiders[0].Pos);
                return;
            }
            ResetWorld();
            foreach (var s in Spiders) RespawnAt(s, RespawnPoint(s.Index), 90);
            SpawnFriendlyWasps();
            return;
        }
        foreach (var s in Spiders)
        {
            if (s.Alive || s.DeadTimer < 150 || Lives <= 0) continue;
            Spider partner = Spiders.First(o => o.Alive);
            RespawnAt(s, partner.Pos - V2.Of(0, 4), 120);
        }
    }

    private void ParkourRules()
    {
        if (Phase != Phase.Playing) return;
        ParkourTicks++;
        foreach (var s in Spiders)
            if (!s.Alive && s.DeadTimer >= 40) RespawnAt(s, RespawnPoint(s.Index), 30);
    }

    public int WaveSize(int wave) => 3 + wave * 2;

    // SpiderHeck-style survival: shared lives (start with 3), a fallen spider comes back
    // after a moment if a life is left; every WavesPerLevel waves everyone picks a perk,
    // gets a life back and moves to the next arena.
    private void WaveRules()
    {
        if (Phase == Phase.GameOver) return;

        foreach (var s in Spiders)
        {
            if (!s.Alive && s.DeadTimer >= 120 && Lives > 0)
            {
                Lives--;
                RespawnAt(s, Level.Start(s.Index), 90);
            }
            // Safety Net: a shield the moment you're down to your last life.
            if (s.Alive && Lives == 0 && s.Has(Perk.SafetyNet) && !s.SafetyNetUsed)
            {
                s.Shield = true;
                s.SafetyNetUsed = true;
            }
        }
        if (!AnyAlive() && Lives == 0)
        {
            SetPhase(Phase.GameOver);
            Emit(EventKind.GameOver, Spiders[0].Pos);
            return;
        }

        if (Phase == Phase.Intermission)
        {
            if (PhaseTimer < 150) return;
            Wave++;
            _waveToSpawn = WaveSize(Wave);
            _waveSpawnCd = 0;
            SetPhase(Phase.Playing);
            return;
        }

        if (_waveToSpawn > 0 && Portals.Count > 0)
        {
            if (_waveSpawnCd > 0) { _waveSpawnCd--; return; }
            V2 at = Portals[_portalIdx++ % Portals.Count];
            int roll = _rng.Range(100);
            EnemyKind kind = Wave >= 2 && roll < 35 ? EnemyKind.Wasp
                           : Wave >= 4 && roll < 45 ? EnemyKind.Turret
                           : EnemyKind.Ant;
            var e = SpawnEnemy(kind, at);
            if (kind == EnemyKind.Ant) e.Dir = _rng.Chance(50) ? 1 : -1;
            if (Wave >= 6) e.Hp++; // later waves hit back harder
            _waveToSpawn--;
            _waveSpawnCd = System.Math.Max(15, 50 - Wave * 3);
        }
        else if (_waveToSpawn == 0 && !Enemies.Exists(e => !e.Friendly))
        {
            Score += Wave * 250;
            if (Wave % WavesPerLevel == 0) StartPerkChoice();
            else SetPhase(Phase.Intermission);
        }
    }

    private void VersusRules()
    {
        if (Phase == Phase.Intermission)
        {
            if (PhaseTimer < 150) return;
            if (RoundWinner >= 0 && TeamScores[RoundWinner] >= Config.RoundsToWin)
            {
                SetPhase(Phase.Won);
                return;
            }
            ResetWorld();
            foreach (var s in Spiders)
            {
                s.Weapon = WeaponKind.None;
                s.Ammo = 0;
                RespawnAt(s, Level.Start(s.Index), 60);
            }
            SetPhase(Phase.Playing);
            return;
        }

        int aliveTeams = 0, lastTeam = -1, teamMask = 0;
        foreach (var s in Spiders)
        {
            if (!s.Alive || (teamMask & (1 << s.Team)) != 0) continue;
            teamMask |= 1 << s.Team;
            aliveTeams++;
            lastTeam = s.Team;
        }
        if (aliveTeams <= 1)
        {
            RoundWinner = aliveTeams == 1 ? lastTeam : -1; // everyone down at once: a draw
            if (RoundWinner >= 0) TeamScores[RoundWinner]++;
            SetPhase(Phase.Intermission);
        }
    }

    // --- desync detection ---------------------------------------------------------------

    // Compact digest of everything that matters; lockstep hashes it every tick and the
    // peers compare rolling hashes, so a divergence is caught within seconds.
    public byte[] Digest()
    {
        var buf = new List<byte>(64 + Spiders.Count * 40 + Enemies.Count * 12);
        void I(int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); buf.AddRange(b.ToArray()); }

        I((int)Tick); I((int)Phase); I(PhaseTimer); I(LevelIndex); I(Lives); I(Score); I(Wave); I(SlowMo);
        I((int)(_rng.State & 0x7FFFFFFF));
        foreach (var s in Spiders)
        {
            I(s.Alive ? 1 : 0); I(s.Pos.X.Raw); I(s.Pos.Y.Raw); I(s.Vel.X.Raw); I(s.Vel.Y.Raw);
            I((int)s.Surface); I((int)s.Web); I((int)s.Weapon); I(s.Ammo); I(s.RopeLen.Raw);
            I((int)(s.Perks & 0x7FFFFFFF)); I(s.Shield ? 1 : 0); I(s.Cursor); I(s.Picked ? 1 : 0);
        }
        I(Enemies.Count);
        foreach (var e in Enemies) { I(e.Pos.X.Raw); I(e.Pos.Y.Raw); I(e.Hp); }
        I(Projectiles.Count);
        return buf.ToArray();
    }
}
