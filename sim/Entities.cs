namespace SpiderCore;

public enum Surface : byte { None, Floor, WallLeft, WallRight, Ceiling }

public enum WebState : byte { None, Flying, Anchored }

public enum WeaponKind : byte { None, Blaster, Saber, Shotgun }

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
    public int Ammo, Cooldown, LungeTimer;

    public int DeadTimer, Invuln;
    public int Kills;

    // CPU brain memory (bots only; still deterministic sim state).
    public int BotThink, BotWebHold;
    public int[]? BotField;   // path-search scratch (parents), reused between searches
    public int BotFieldKey = -1;
    public uint BotPathTick;
    public int BotDirX, BotDirY;

    public V2 Center => Pos;
    public V2 BladeTip => Pos + Aim * (LungeTimer > 0 ? Sim.SaberLungeLen : Sim.SaberLen);
}

public sealed class Enemy
{
    public EnemyKind Kind;
    public V2 Pos, Vel;
    public Fx HalfW, HalfH;
    public int Hp, Dir = 1, Timer, HitCooldown;
    public bool Alive = true;
}

public sealed class Projectile
{
    public V2 Pos, Vel;
    public int Life;
    public int Team;  // shooter's team; -1 = fired by an enemy bug
    public int Owner; // shooter's spider index, -1 for enemies
    public int Damage;
    public bool Pellet;
    public bool Alive = true;
}

public sealed class Crate
{
    public WeaponKind Kind;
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
}

// Fire-and-forget notifications for the view (sounds, particles). Not part of the
// simulated state and never hashed.
public readonly record struct SimEvent(EventKind Kind, V2 Pos, int Who = -1);
