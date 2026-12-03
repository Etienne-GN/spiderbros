namespace SpiderCore;

// SpiderHeck-style arsenal. Guns spend ammo; particle blades spend durability on every hit
// or deflect; everything can be thrown (Throw) and called back (hold Throw, empty-handed).
public enum WeaponKind : byte
{
    None,
    Blaster,
    Saber,          // Particle Blade
    Shotgun,
    Railvolver,     // one fast heavy bolt, aim guide
    LaserCannon,    // charge, then a sustained beam
    RocketLauncher,
    GrenadeLauncher,
    Mines,          // sticky proximity mines
    Hecksaw,        // ricocheting saw blades
    AutoShotgun,
    BigBlade,       // Big Particle Blade
    DoubleBlade,    // Double Particle Blade
    Spear,          // Particle Spear
}

public enum ProjKind : byte { Bolt, Pellet, Spit, Rail, Rocket, Grenade, Saw, Mine }

public readonly record struct BladeShape(Fx Start, Fx Len, Fx Thick, bool Double);

public static class Weapons
{
    public static bool IsBlade(WeaponKind k) => k is WeaponKind.Saber or WeaponKind.BigBlade or WeaponKind.DoubleBlade or WeaponKind.Spear;
    public static bool IsExplosive(WeaponKind k) => k is WeaponKind.RocketLauncher or WeaponKind.GrenadeLauncher or WeaponKind.Mines;
    public static bool CutsWhenThrown(WeaponKind k) => IsBlade(k) || k == WeaponKind.Hecksaw;

    public static int BaseAmmo(WeaponKind k) => k switch
    {
        WeaponKind.Blaster => 30,
        WeaponKind.Shotgun => 8,
        WeaponKind.AutoShotgun => 14,
        WeaponKind.Railvolver => 5,
        WeaponKind.LaserCannon => 3,
        WeaponKind.RocketLauncher => 3,
        WeaponKind.GrenadeLauncher => 4,
        WeaponKind.Mines => 3,
        WeaponKind.Hecksaw => 4,
        WeaponKind.Saber or WeaponKind.BigBlade or WeaponKind.Spear => 14,
        WeaponKind.DoubleBlade => 18,
        _ => 0,
    };

    public static string Name(WeaponKind k) => k switch
    {
        WeaponKind.Blaster => "Blaster",
        WeaponKind.Saber => "Particle Blade",
        WeaponKind.Shotgun => "Shotgun",
        WeaponKind.Railvolver => "Railvolver",
        WeaponKind.LaserCannon => "Laser Cannon",
        WeaponKind.RocketLauncher => "Rocket Launcher",
        WeaponKind.GrenadeLauncher => "Grenade Launcher",
        WeaponKind.Mines => "Mines",
        WeaponKind.Hecksaw => "Hecksaw",
        WeaponKind.AutoShotgun => "Auto Shotgun",
        WeaponKind.BigBlade => "Big Particle Blade",
        WeaponKind.DoubleBlade => "Double Particle Blade",
        WeaponKind.Spear => "Particle Spear",
        _ => "unarmed",
    };

    // Crate odds (weights). More Boom / More Particle Blades triple their family.
    public static readonly (WeaponKind Kind, int Weight)[] CratePool =
    {
        (WeaponKind.Blaster, 10), (WeaponKind.Shotgun, 8), (WeaponKind.AutoShotgun, 6),
        (WeaponKind.Railvolver, 7), (WeaponKind.LaserCannon, 5), (WeaponKind.Hecksaw, 6),
        (WeaponKind.RocketLauncher, 5), (WeaponKind.GrenadeLauncher, 5), (WeaponKind.Mines, 4),
        (WeaponKind.Saber, 8), (WeaponKind.BigBlade, 4), (WeaponKind.DoubleBlade, 4), (WeaponKind.Spear, 4),
    };
}

// Thrown weapon, flying or lying on the ground; anyone empty-handed can grab it, and its
// thrower can call it back.
public sealed class WeaponDrop
{
    public WeaponKind Kind;
    public int Ammo;
    public V2 Pos, Vel;
    public int Owner, Team;
    public bool Returning;
    public int Age, HitCooldown;
    public bool Alive = true;
}

public sealed partial class Sim
{
    public readonly List<WeaponDrop> Drops = new();

    public const int DeathZoneStart = 60 * 40; // versus: the acid starts rising after 40 s
    private int _deathZoneAt = DeathZoneStart;
    internal void DebugAcidNow() => _deathZoneAt = 1;
    public Fx DeathZoneY { get; private set; } = Fx.FromInt(30000);
    public bool DeathZoneActive => Mode == GameMode.Versus && DeathZoneY < Level.PixelHeight;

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

    // Efficiency: 5 railvolver shots become 8, 4 hecksaws become 6 (x1.6, as in SpiderHeck).
    public int MaxAmmo(Spider s, WeaponKind k)
    {
        if (Config.Has(VersusModifier.OneShot)) return k == WeaponKind.None ? 0 : 1;
        int a = Weapons.BaseAmmo(k);
        return s.Has(Perk.Efficiency) ? a * 8 / 5 : a;
    }

    public WeaponKind RollWeapon()
    {
        bool boom = AnyHas(Perk.MoreBoom), blades = AnyHas(Perk.MoreParticleBlades);
        int Weight((WeaponKind Kind, int Weight) e) =>
            e.Weight * (boom && Weapons.IsExplosive(e.Kind) ? 3 : 1) * (blades && Weapons.IsBlade(e.Kind) ? 3 : 1);
        int total = 0;
        foreach (var e in Weapons.CratePool) total += Weight(e);
        int roll = _rng.Range(total);
        foreach (var e in Weapons.CratePool)
        {
            roll -= Weight(e);
            if (roll < 0) return e.Kind;
        }
        return WeaponKind.Blaster;
    }

    private void Arm(Spider s, WeaponKind k)
    {
        s.Weapon = k;
        s.Ammo = MaxAmmo(s, k);
        s.Cooldown = 10;
        s.Charge = s.BeamTimer = 0;
        s.Beam.Clear();
    }

    // --- particle blades ------------------------------------------------------------------

    public static BladeShape Blade(Spider s)
    {
        bool lunge = s.LungeTimer > 0;
        (int start, int len, int thick) = s.Weapon switch
        {
            WeaponKind.BigBlade => (4, lunge ? 34 : 28, 3),
            WeaponKind.Spear => (13, lunge ? 34 : 29, 1),
            WeaponKind.DoubleBlade => (4, lunge ? 21 : 16, 1),
            _ => (4, lunge ? 24 : 18, 1),
        };
        Fx l = Fx.FromInt(len);
        if (s.Has(Perk.SizeMatters)) l = l * Fx.Frac(14, 10);
        return new BladeShape(Fx.FromInt(start), l, Fx.FromInt(thick + (s.Has(Perk.ThickBlades) ? 3 : 0)), s.Weapon == WeaponKind.DoubleBlade);
    }

    public static Fx SaberReach(Spider s) => Blade(s).Len;

    // Every hit or deflect wears the blade down; at zero it fizzles out.
    private void WearBlade(Spider s)
    {
        if (--s.Ammo > 0) return;
        Emit(EventKind.BladeBreak, s.BladeTip, s.Index);
        s.Weapon = WeaponKind.None;
    }

    private void UpdateSabers()
    {
        Fx deflectR = Fx.FromInt(6);
        foreach (var s in Spiders)
        {
            if (!s.Alive || !Weapons.IsBlade(s.Weapon)) continue;
            var shape = Blade(s);
            int dmg = s.LungeTimer > 0 ? 4 : 2;
            Fx pad = shape.Thick;
            Fx knock = s.Has(Perk.ParticleTechnology) ? Fx.FromInt(5) : Fx.FromInt(2);
            if (s.Weapon == WeaponKind.BigBlade) knock = knock * 3 / 2;
            if (AnyHas(Perk.FeebleEnemies)) knock = knock * 2;

            for (int side = 0; side < (shape.Double ? 2 : 1); side++)
            {
                V2 dir = side == 0 ? s.Aim : -s.Aim;
                for (Fx t = shape.Start; t <= shape.Len; t += Fx.FromInt(3))
                {
                    if (!Weapons.IsBlade(s.Weapon)) break; // worn out mid-swing
                    V2 pt = s.Pos + dir * t;

                    foreach (var e in Enemies)
                    {
                        if (!e.Alive || e.Friendly || e.HitCooldown > 0) continue;
                        if (!Physics.PointInBox(pt, e.Pos, e.HalfW + pad, e.HalfH + pad)) continue;
                        e.HitCooldown = 10;
                        if (e.Kind != EnemyKind.Turret) e.Vel += dir * knock;
                        HurtEnemy(e, dmg, s.Index);
                        Emit(EventKind.SaberHit, pt, s.Index);
                        if (s.Has(Perk.Blademaster)) StartSlowMo(50);
                        WearBlade(s);
                        if (!Weapons.IsBlade(s.Weapon)) break;
                    }

                    foreach (var o in Spiders)
                    {
                        if (o == s || !o.Alive || o.Team == s.Team || !Weapons.IsBlade(s.Weapon)) continue;
                        if (!Physics.PointInBox(pt, o.Pos, Spider.HalfW + pad - Fx.One, Spider.HalfH + pad - Fx.One)) continue;
                        Kill(o, s.Index);
                        if (!o.Alive) WearBlade(s);
                    }

                    foreach (var p in Projectiles)
                    {
                        if (p.Team == s.Team || p.Stuck || !Weapons.IsBlade(s.Weapon)) continue;
                        if (!(p.Pos - pt).WithinRadius(deflectR + pad - Fx.One)) continue;
                        Fx speed = Fx.Min(p.Vel.Length + Fx.FromInt(2), p.Kind == ProjKind.Rail ? Fx.FromInt(16) : Fx.FromInt(9));
                        p.Vel = dir * speed;
                        p.Team = s.Team;
                        p.Owner = s.Index;
                        p.Life = System.Math.Max(p.Life, 40);
                        Emit(EventKind.Deflect, p.Pos, s.Index);
                        WearBlade(s);
                    }
                }
            }
        }
    }

    // --- firing ---------------------------------------------------------------------------

    private void UpdateWeapon(Spider s, bool held, bool pressed)
    {
        if (s.Cooldown > 0) s.Cooldown--;
        if (s.LungeTimer > 0) s.LungeTimer--;

        // Laser cannon: wind-up, then the beam holds for a while.
        if (s.Charge > 0)
        {
            if (--s.Charge == 0)
            {
                s.BeamTimer = s.Has(Perk.BeamingTechnology) ? 80 : 45;
                Emit(EventKind.BeamStart, s.Pos, s.Index);
            }
            return;
        }
        if (s.BeamTimer > 0)
        {
            FireBeam(s);
            if (--s.BeamTimer == 0)
            {
                s.Beam.Clear();
                s.Cooldown = 20;
                if (s.Ammo <= 0) s.Weapon = WeaponKind.None;
            }
            return;
        }
        if (s.Cooldown > 0) return;

        Fx recoil = RecoilScale(s);
        switch (s.Weapon)
        {
            case WeaponKind.Blaster when held:
                Shoot(s, ProjKind.Bolt, s.Aim * Fx.FromInt(8), 70, 1);
                s.Vel -= s.Aim * (Fx.Frac(5, 10) * recoil);
                s.Cooldown = 8;
                s.Ammo--;
                Emit(EventKind.Shoot, s.Pos, s.Index);
                break;

            case WeaponKind.Shotgun when pressed:
                for (int i = 0; i < PelletSpread.Length; i++)
                {
                    var (cos, sin) = PelletSpread[i];
                    Shoot(s, ProjKind.Pellet, s.Aim.Rotate(cos, sin) * (Fx.FromInt(7) - Fx.Frac(i % 3, 3)), 20, 1);
                }
                Kick(s, Fx.Frac(45, 10) * recoil); // aim down and fire to rocket-jump
                s.Cooldown = 32;
                s.Ammo--;
                Emit(EventKind.Shotgun, s.Pos, s.Index);
                break;

            case WeaponKind.AutoShotgun when held:
                for (int i = 1; i < PelletSpread.Length - 1; i++)
                {
                    var (cos, sin) = PelletSpread[i];
                    Shoot(s, ProjKind.Pellet, s.Aim.Rotate(cos, sin) * (Fx.FromInt(7) - Fx.Frac(i % 2, 2)), 18, 1);
                }
                Kick(s, Fx.Frac(18, 10) * recoil);
                s.Cooldown = 14;
                s.Ammo--;
                Emit(EventKind.Shotgun, s.Pos, s.Index);
                break;

            case WeaponKind.Railvolver when pressed:
            {
                var p = Shoot(s, ProjKind.Rail, s.Aim * Fx.FromInt(16), 60, 5);
                p.Bounces = s.Has(Perk.ReflectiveBeams) ? 3 : 0;
                Kick(s, Fx.Frac(25, 10) * recoil);
                s.Cooldown = 28;
                s.Ammo--;
                Emit(EventKind.RailShot, s.Pos, s.Index);
                break;
            }

            case WeaponKind.LaserCannon when pressed:
                s.Charge = 24;
                s.Ammo--;
                Emit(EventKind.BeamCharge, s.Pos, s.Index);
                break;

            case WeaponKind.RocketLauncher when pressed:
                Shoot(s, ProjKind.Rocket, s.Aim * Fx.FromInt(4), 150, 0);
                Kick(s, Fx.Frac(15, 10) * recoil);
                s.Cooldown = 40;
                s.Ammo--;
                Emit(EventKind.Launch, s.Pos, s.Index);
                break;

            case WeaponKind.GrenadeLauncher when pressed:
                Shoot(s, ProjKind.Grenade, s.Aim * Fx.FromInt(5) + s.Vel / 2, 80, 0);
                Kick(s, Fx.One * recoil);
                s.Cooldown = 30;
                s.Ammo--;
                Emit(EventKind.Launch, s.Pos, s.Index);
                break;

            case WeaponKind.Mines when pressed:
                Shoot(s, ProjKind.Mine, s.Aim * Fx.FromInt(4) + s.Vel / 2, 60 * 60, 0);
                s.Cooldown = 25;
                s.Ammo--;
                Emit(EventKind.Launch, s.Pos, s.Index);
                break;

            case WeaponKind.Hecksaw when pressed:
                Shoot(s, ProjKind.Saw, s.Aim * Fx.FromInt(5), 180, 2);
                s.Cooldown = 30;
                s.Ammo--;
                Emit(EventKind.SawShot, s.Pos, s.Index);
                break;

            case WeaponKind.Saber or WeaponKind.BigBlade or WeaponKind.DoubleBlade or WeaponKind.Spear when pressed:
            {
                // Lunges are far stronger off a surface than in mid-air.
                Fx power = s.Surface != Surface.None ? Fx.Frac(60, 10) : Fx.Frac(40, 10);
                if (s.Weapon == WeaponKind.BigBlade) power = power * Fx.Frac(8, 10);
                if (s.Weapon == WeaponKind.Spear) power = power * Fx.Frac(11, 10);
                s.Vel = s.Aim * power;
                s.Surface = Surface.None;
                s.StickCooldown = 8;
                s.LungeTimer = 12;
                s.Cooldown = s.Weapon == WeaponKind.BigBlade ? 40 : 30;
                Emit(EventKind.SaberLunge, s.Pos, s.Index);
                break;
            }
        }

        if (!Weapons.IsBlade(s.Weapon) && s.Weapon != WeaponKind.None && s.Ammo <= 0)
            s.Weapon = WeaponKind.None;
    }

    private static void Kick(Spider s, Fx amount)
    {
        s.Vel -= s.Aim * amount;
        if (amount > Fx.FromInt(2))
        {
            s.Surface = Surface.None;
            s.StickCooldown = 6;
        }
    }

    private Projectile Shoot(Spider s, ProjKind kind, V2 vel, int life, int dmg)
    {
        var p = new Projectile
        {
            Kind = kind,
            Pos = s.Pos + s.Aim * Fx.FromInt(7),
            Vel = vel,
            Life = life,
            Team = s.Team,
            Owner = s.Index,
            Damage = dmg,
        };
        Projectiles.Add(p);
        return p;
    }

    // --- laser beams ----------------------------------------------------------------------

    // Path of a straight shot that may bounce off walls: list of corner points. Shared by
    // the beam, the railvolver's aim guide in the view, and the bots.
    public static List<V2> Trace(Level lvl, V2 start, V2 dir, Fx maxLen, int bounces)
    {
        var pts = new List<V2> { start };
        V2 p = start, d = dir;
        Fx step = Fx.FromInt(2), travelled = Fx.Zero;
        for (int guard = 0; guard < 2000 && travelled < maxLen; guard++)
        {
            V2 next = p + d * step;
            if (lvl.PointSolid(next))
            {
                if (bounces-- <= 0) break;
                Reflect(lvl, p, next, ref d);
                pts.Add(p);
                continue;
            }
            p = next;
            travelled += step;
        }
        pts.Add(p);
        return pts;
    }

    private static void Reflect(Level lvl, V2 from, V2 next, ref V2 vel)
    {
        bool sx = lvl.PointSolid(new V2(next.X, from.Y));
        bool sy = lvl.PointSolid(new V2(from.X, next.Y));
        if (sx) vel.X = -vel.X;
        if (sy) vel.Y = -vel.Y;
        if (!sx && !sy) vel = -vel; // dead-on corner
    }

    private readonly HashSet<Enemy> _beamHit = new();

    private void FireBeam(Spider s)
    {
        s.Vel -= s.Aim * (Fx.Frac(14, 100) * RecoilScale(s)); // the beam shoves you back
        var path = Trace(Level, s.Pos + s.Aim * Fx.FromInt(6), s.Aim, Fx.FromInt(420), s.Has(Perk.ReflectiveBeams) ? 3 : 0);
        s.Beam.Clear();
        s.Beam.AddRange(path);
        if (s.BeamTimer % 5 != 0) return;

        _beamHit.Clear();
        Fx three = Fx.FromInt(3);
        for (int i = 0; i + 1 < path.Count; i++)
        {
            V2 a = path[i], seg = path[i + 1] - a;
            Fx len = seg.Length;
            V2 dir = seg.Normalized();
            for (Fx t = Fx.Zero; t <= len; t += three)
            {
                V2 pt = a + dir * t;
                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Friendly || _beamHit.Contains(e)) continue;
                    if (!Physics.PointInBox(pt, e.Pos, e.HalfW + Fx.One, e.HalfH + Fx.One)) continue;
                    _beamHit.Add(e);
                    HurtEnemy(e, 2, s.Index);
                }
                foreach (var o in Spiders)
                    if (o != s && o.Alive && o.Team != s.Team && Physics.PointInBox(pt, o.Pos, Spider.HalfW, Spider.HalfH))
                        Kill(o, s.Index);
            }
        }
    }

    // --- projectiles ----------------------------------------------------------------------

    private void UpdateProjectiles()
    {
        bool frozen = BugsFrozenThisTick;
        foreach (var p in Projectiles)
        {
            if (!p.Alive || (frozen && p.Team < 0)) continue;
            if (p.HitCooldown > 0) p.HitCooldown--;
            p.Timer++;

            switch (p.Kind)
            {
                case ProjKind.Mine:
                    UpdateMine(p);
                    continue;
                case ProjKind.Grenade:
                    p.Vel.Y = Fx.Min(p.Vel.Y + Fx.Frac(18, 100), MaxFall);
                    break;
                case ProjKind.Rocket:
                    if (!p.Vel.WithinRadius(Fx.FromInt(7))) break;
                    p.Vel += p.Vel.Normalized() * Fx.Frac(15, 100);
                    break;
                case ProjKind.Saw:
                    SteerSaw(p);
                    break;
            }

            if (--p.Life <= 0)
            {
                if (p.Kind is ProjKind.Rocket or ProjKind.Grenade) Blast(p);
                else p.Alive = false;
                continue;
            }

            int sub = p.Kind == ProjKind.Rail ? 8 : 2;
            for (int i = 0; i < sub && p.Alive; i++)
            {
                V2 next = p.Pos + p.Vel / sub;
                if (!Level.PointSolid(next)) { p.Pos = next; continue; }
                switch (p.Kind)
                {
                    case ProjKind.Grenade:
                        Reflect(Level, p.Pos, next, ref p.Vel);
                        p.Vel = p.Vel * Fx.Frac(55, 100);
                        break;
                    case ProjKind.Saw:
                        Reflect(Level, p.Pos, next, ref p.Vel);
                        Emit(EventKind.Ricochet, p.Pos, p.Owner);
                        break;
                    case ProjKind.Rail when p.Bounces > 0:
                        p.Bounces--;
                        Reflect(Level, p.Pos, next, ref p.Vel);
                        Emit(EventKind.Ricochet, p.Pos, p.Owner);
                        break;
                    case ProjKind.Rocket:
                        Blast(p);
                        break;
                    default:
                        p.Alive = false;
                        break;
                }
                break; // a bounce ends this tick's travel
            }
        }
        Projectiles.RemoveAll(p => !p.Alive);
    }

    // Hecksaw blades bend toward the nearest target in front of them.
    private void SteerSaw(Projectile p)
    {
        V2? best = null;
        long bestD = (long)Fx.FromInt(90).Raw * Fx.FromInt(90).Raw;
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.Friendly) continue;
            long d = (e.Pos - p.Pos).LenSqRaw;
            if (d < bestD) { bestD = d; best = e.Pos; }
        }
        foreach (var o in Spiders)
        {
            if (!o.Alive || o.Team == p.Team) continue;
            long d = (o.Pos - p.Pos).LenSqRaw;
            if (d < bestD) { bestD = d; best = o.Pos; }
        }
        Fx speed = Fx.FromInt(5);
        if (best is V2 b) p.Vel = (p.Vel + (b - p.Pos).Normalized() * Fx.Frac(35, 100)).Normalized() * speed;
    }

    private void UpdateMine(Projectile p)
    {
        if (--p.Life <= 0) { p.Alive = false; return; }
        if (!p.Stuck)
        {
            p.Vel.Y = Fx.Min(p.Vel.Y + Fx.Frac(18, 100), MaxFall);
            for (int i = 0; i < 2; i++)
            {
                V2 next = p.Pos + p.Vel / 2;
                if (Level.PointSolid(next))
                {
                    p.Stuck = true; // sticks to whatever it touches
                    p.Vel = V2.Zero;
                    p.Timer = 0;
                    break;
                }
                p.Pos = next;
            }
            return;
        }
        if (p.Timer < 45) return; // arming

        Fx trigger = Fx.FromInt(14);
        bool tripped = Enemies.Exists(e => e.Alive && !e.Friendly && (e.Pos - p.Pos).WithinRadius(trigger + e.HalfW));
        // Light Legs: you're too light to set mines off (anyone's mines).
        tripped |= Spiders.Exists(s => s.Alive && !s.Has(Perk.LightLegs) && (s.Pos - p.Pos).WithinRadius(trigger));
        if (tripped) Blast(p);
    }

    // --- explosions -----------------------------------------------------------------------

    private Fx BlastRadius(int owner) =>
        owner >= 0 && owner < Spiders.Count && Spiders[owner].Has(Perk.BiggerBoom) ? Fx.FromInt(48) : Fx.FromInt(32);

    private void Blast(Projectile p)
    {
        if (!p.Alive) return;
        p.Alive = false;
        Explode(p.Pos, BlastRadius(p.Owner), p.Owner, p.Team, friendlyFire: true);
    }

    // Kills spiders in the inner part (friendly fire on, like SpiderHeck, unless it's Last
    // Chance), hurts bugs in the whole radius, flings everyone, and sets off other mines.
    private void Explode(V2 at, Fx r, int owner, int team, bool friendlyFire)
    {
        Emit(EventKind.Explosion, at, r.ToInt());
        Fx core = r * Fx.Frac(55, 100);
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.Friendly) continue;
            V2 d = e.Pos - at;
            if (!d.WithinRadius(r + e.HalfW)) continue;
            if (e.Kind != EnemyKind.Turret) e.Vel += Away(d) * Fx.FromInt(4);
            HurtEnemy(e, 6, owner);
        }
        foreach (var o in Spiders)
        {
            if (!o.Alive) continue;
            V2 d = o.Pos - at;
            if (!d.WithinRadius(r)) continue;
            if (d.WithinRadius(core) && (friendlyFire || o.Team != team)) Kill(o, owner);
            if (!o.Alive) continue;
            Fx push = Fx.FromInt(6) * (r - d.Length) / r;
            if (o.Has(Perk.ImmovableObject)) push = push * Fx.Frac(6, 10);
            o.Vel += Away(d) * push;
            o.Surface = Surface.None;
            o.StickCooldown = 8;
        }
        foreach (var m in Projectiles)
            if (m.Alive && m.Kind is ProjKind.Mine or ProjKind.Grenade or ProjKind.Rocket && (m.Pos - at).WithinRadius(r))
                Blast(m); // chain reaction

        if (owner >= 0 && owner < Spiders.Count && Spiders[owner].Has(Perk.CoolExplosions)) StartSlowMo(60);
    }

    private static V2 Away(V2 d) => d.LenSqRaw == 0 ? new V2(Fx.Zero, -Fx.One) : d.Normalized();

    // --- throwing and recalling -------------------------------------------------------------

    private void UpdateThrow(Spider s, bool held, bool pressed)
    {
        if (pressed && s.Weapon != WeaponKind.None && s.Charge == 0 && s.BeamTimer == 0)
        {
            var d = new WeaponDrop
            {
                Kind = s.Weapon,
                Ammo = s.Ammo,
                Pos = s.Pos + s.Aim * Fx.FromInt(6),
                Vel = s.Aim * Fx.FromInt(7) + s.Vel / 2,
                Owner = s.Index,
                Team = s.Team,
            };
            Drops.Add(d);
            s.LastThrown = d;
            s.Weapon = WeaponKind.None;
            s.Ammo = 0;
            s.LungeTimer = 0;
            Emit(EventKind.Throw, s.Pos, s.Index);
            return;
        }
        // Hold Throw with empty hands to call your weapon back. Vacuum: from anywhere, faster.
        if (s.LastThrown is not { Alive: true } mine) return;
        Fx range = s.Has(Perk.Vacuum) ? Fx.FromInt(2000) : Fx.FromInt(150);
        mine.Returning = held && s.Weapon == WeaponKind.None && (mine.Returning || (mine.Pos - s.Pos).WithinRadius(range));
    }

    private void UpdateDrops()
    {
        Fx half = Fx.FromInt(3), grab = Fx.FromInt(9);
        foreach (var d in Drops)
        {
            d.Age++;
            if (d.HitCooldown > 0) d.HitCooldown--;
            Spider owner = Spiders[d.Owner];

            if (d.Returning && owner.Alive)
            {
                bool vac = owner.Has(Perk.Vacuum);
                V2 to = owner.Pos - d.Pos;
                d.Vel += to.Normalized() * (vac ? Fx.Frac(9, 10) : Fx.Frac(45, 100));
                Fx max = Fx.FromInt(vac ? 9 : 6);
                if (!d.Vel.WithinRadius(max)) d.Vel = d.Vel.Normalized() * max;
                d.Pos += d.Vel; // recall flies through walls
                if (to.WithinRadius(grab) && owner.Weapon == WeaponKind.None)
                {
                    owner.Weapon = d.Kind;
                    owner.Ammo = d.Ammo;
                    owner.Cooldown = 6;
                    d.Alive = false;
                    Emit(EventKind.Catch, owner.Pos, owner.Index);
                    continue;
                }
            }
            else
            {
                d.Returning = false;
                d.Vel.Y = Fx.Min(d.Vel.Y + Gravity, MaxFall);
                Contacts c = Physics.Move(Level, ref d.Pos, ref d.Vel, half, half);
                if (c.Floor) d.Vel.X = Fx.Approach(d.Vel.X, Fx.Zero, Fx.Frac(3, 10));
                if (c.Left || c.Right) d.Vel.X = Fx.Zero;
                if (d.Pos.Y > Level.PixelHeight + Fx.FromInt(32) || d.Age > 60 * 25) { d.Alive = false; continue; }
            }

            // A weapon flying fast enough hurts: blades and saws cut, the rest just clonk.
            bool lethal = !d.Vel.WithinRadius(Fx.Frac(25, 10)) && d.HitCooldown == 0;
            bool cuts = Weapons.CutsWhenThrown(d.Kind);
            if (lethal)
            {
                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Friendly || !Physics.BoxesOverlap(d.Pos, half, half, e.Pos, e.HalfW, e.HalfH)) continue;
                    HurtEnemy(e, cuts ? 3 : 1, d.Owner);
                    if (e.Kind != EnemyKind.Turret) e.Vel += d.Vel / 2;
                    d.HitCooldown = 8;
                    if (!cuts && !d.Returning) d.Vel = -d.Vel / 3;
                    break;
                }
                foreach (var o in Spiders)
                {
                    if (!o.Alive || o.Team == d.Team || !Physics.BoxesOverlap(d.Pos, half, half, o.Pos, Spider.HalfW, Spider.HalfH)) continue;
                    if (cuts) Kill(o, d.Owner);
                    else o.Vel += d.Vel / 2;
                    d.HitCooldown = 8;
                }
            }

            // Grab it: anyone empty-handed (the thrower only after a moment). A weapon still
            // flying at a rival hits them instead of landing in their hands.
            if (d.Returning) continue;
            bool flying = !d.Vel.WithinRadius(Fx.Frac(25, 10));
            foreach (var s in Spiders)
            {
                if (!s.Alive || s.Weapon != WeaponKind.None || (s.Index == d.Owner && d.Age < 20)) continue;
                if (flying && s.Team != d.Team) continue;
                if (!Physics.BoxesOverlap(s.Pos, Spider.HalfW, Spider.HalfH, d.Pos, grab, grab)) continue;
                s.Weapon = d.Kind;
                s.Ammo = d.Ammo;
                s.Cooldown = 6;
                d.Alive = false;
                Emit(EventKind.Pickup, d.Pos, s.Index);
                break;
            }
        }
        Drops.RemoveAll(d => !d.Alive);
    }

    // --- hazards ----------------------------------------------------------------------------

    // Spikes and the versus acid. Insulation lets you shrug it off for a second.
    private void UpdateHazards(Spider s)
    {
        Fx two = Fx.FromInt(2);
        bool hurt = Level.BoxHits(s.Pos.X - Spider.HalfW + two, s.Pos.Y - Spider.HalfH + two,
                                  s.Pos.X + Spider.HalfW - two, s.Pos.Y + Spider.HalfH, Tile.Spikes)
                    || (DeathZoneActive && s.Pos.Y + Spider.HalfH > DeathZoneY);
        if (hurt)
        {
            s.Burn++;
            if (s.Burn > (s.Has(Perk.Insulation) ? 60 : 0)) Kill(s, -1);
        }
        else if (s.Burn > 0) s.Burn--;
        if (s.Pos.Y > Level.PixelHeight + Fx.FromInt(32)) Kill(s, -1);
    }

    private void UpdateDeathZone()
    {
        if (Phase != Phase.Playing || PhaseTimer < _deathZoneAt) return;
        if (DeathZoneY > Level.PixelHeight) DeathZoneY = Level.PixelHeight;
        Fx floor = Fx.FromInt(Level.TileSize * 6);
        if (DeathZoneY > floor) DeathZoneY -= Fx.Frac(22, 100);
        foreach (var e in Enemies)
            if (e.Alive && e.Pos.Y > DeathZoneY) HurtEnemy(e, 99);
    }

    private void ResetDeathZone() => DeathZoneY = Fx.FromInt(30000);
}
