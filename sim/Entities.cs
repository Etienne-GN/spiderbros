namespace SpiderCore;

public enum Surface : byte { None, Floor, WallLeft, WallRight, Ceiling }

public enum WebState : byte { None, Flying, Anchored }

public enum EnemyKind : byte { Ant, Wasp, Turret }

public sealed class Spider
{
    public static readonly Fx HalfW = Fx.FromInt(5);
    public static readonly Fx HalfH = Fx.FromInt(5);

    public int Index;
    public int Team;
    public bool IsBot;
    public bool Alive = true;
    public V2 Pos, Vel;
    public Surface Surface;
    public V2 Aim = new(Fx.One, Fx.Zero);
    public Buttons Prev;

    public int Coyote;        // ticks left in which a jump still works after leaving the floor
    public int JumpBuffer;    // ticks left in which an early jump press still fires on landing
    public bool JumpCut;      // releasing jump early shortens the jump (only for floor jumps)
    public int StickCooldown; // ticks after a jump/detach during which walls don't grab
    public int DropTimer;     // falling through a one-way platform

    public WebState Web;
    public V2 WebPos, WebDir;
    public Fx WebTravel, RopeLen;

    public WeaponKind Weapon;
    public int Ammo, Cooldown, LungeTimer;   // Ammo doubles as blade durability
    public int Charge, BeamTimer;            // laser cannon wind-up / beam time left
    public readonly List<V2> Beam = new();   // current beam path (corner points)
    public WeaponDrop? LastThrown;           // what hold-Throw calls back
    public int Burn;                         // ticks spent in spikes/acid (Insulation)

    public int DeadTimer, Invuln;
    public int Kills;

    // Perks (bit per Perk), a one-hit shield, and the card hand while picking.
    public ulong Perks;
    public bool Has(Perk p) => (Perks & (1UL << (int)p)) != 0;
    public bool Shield;
    public bool SafetyNetUsed;
    public readonly List<Perk> Offer = new();
    public int Cursor;
    public bool Picked;

    // Objectification: the bug the web is stuck to (null = stuck to terrain).
    public Enemy? WebTarget;

    // CPU brain memory (bots only; still deterministic sim state).
    public int BotThink, BotWebHold;
    public int[]? BotField;   // path-search scratch (parents), reused between searches
    public int BotFieldKey = -1;
    public uint BotPathTick;
    public int BotDirX, BotDirY;

    public V2 Center => Pos;
    public V2 BladeTip => Pos + Aim * Sim.SaberReach(this);
}

public sealed class Enemy
{
    public EnemyKind Kind;
    public V2 Pos, Vel;
    public Fx HalfW, HalfH;
    public int Hp, Dir = 1, Timer, HitCooldown;
    public bool Alive = true;
    public bool Friendly; // Beeplomacy wasp: hunts bugs, ignored by everyone else
}

public sealed class Projectile
{
    public V2 Pos, Vel;
    public int Life;
    public int Team;  // shooter's team; -1 = fired by an enemy bug
    public int Owner; // shooter's spider index, -1 for enemies
    public int Damage;
    public ProjKind Kind;
    public int Bounces;     // railvolver with Reflective Beams
    public bool Stuck;      // mines
    public int Timer, HitCooldown;
    public bool Alive = true;
}

public sealed class Crate
{
    public WeaponKind Kind;
    public WeaponKind BaseKind; // what the level put here (More Particle Blades can swap it)
    public bool Random;         // arenas: rerolled from the whole arsenal every refill
    public V2 Pos;
    public int Respawn; // 0 = available
}

public sealed class Checkpoint
{
    public V2 Pos;
    public bool Active;
}

public enum EventKind : byte
{
    Jump, Shoot, Shotgun, SaberLunge, SaberHit, Deflect, WebShot, WebAttach,
    EnemyHit, EnemyDie, Stomp, SpiderDie, SpiderRespawn, Pickup, Checkpoint,
    LevelClear, GameOver, TurretShot,
    PerkPicked, Explosion, ShieldBreak, SlowMo,
    RailShot, BeamCharge, BeamStart, Launch, SawShot, Ricochet, BladeBreak, Throw, Catch,
}

// Fire-and-forget notifications for the view (sounds, particles). Not part of the
// simulated state and never hashed.
public readonly record struct SimEvent(EventKind Kind, V2 Pos, int Who = -1);
