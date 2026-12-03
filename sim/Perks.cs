namespace SpiderCore;

// SpiderHeck-style modifiers ("perks"). In Waves, every WavesPerLevel cleared waves each
// spider is dealt a hand of cards and keeps one; then the team moves on to the next arena
// with a life back. Picks travel through the normal per-tick inputs (left/right to browse,
// jump or weapon to take), so the choice is deterministic and works online.
//
// Not yet here, because the weapons/systems they modify don't exist yet: Bigger Boom,
// More Boom, Cool Explosions, Light Legs (explosives, mines), Beaming Technology,
// Reflective Beams (lasers, railvolver), Insulation (death zone), Vacuum (weapon recall),
// and the versus-only Fair Weapons / One Shot / Invading AI.
public enum Perk : byte
{
    Nothing,
    Adrenaline,
    Aerodynamics,
    Blademaster,
    Efficiency,
    FastLegs,
    Fatigue,
    FeebleEnemies,
    Floaty,
    MuscleArms,
    LastChance,
    Objectification,
    Picky,
    PositiveEncouragement,
    SafetyBubble,
    SafetyNet,
    PowerWeb,
    SizeMatters,
    ThickBlades,
    ParticleTechnology,
    StrongLegs,
    SupplyChain,
    Beeplomacy,
    SpiderStorage,
    ImmovableObject,
    MoreParticleBlades,
}

public readonly record struct PerkInfo(Perk Perk, string Name, string Description);

public static class Perks
{
    public static readonly PerkInfo[] All =
    {
        new(Perk.Nothing, "Nothing", "It does nothing."),
        new(Perk.Adrenaline, "Adrenaline", "Killing enemies slows down time."),
        new(Perk.Aerodynamics, "Aerodynamics", "More control while in the air."),
        new(Perk.Blademaster, "Blademaster", "Laser saber hits slow down time."),
        new(Perk.Efficiency, "Efficiency", "Weapons have more ammo."),
        new(Perk.FastLegs, "Fast Legs", "Run faster."),
        new(Perk.Fatigue, "Fatigue", "Enemies move slower."),
        new(Perk.FeebleEnemies, "Feeble Enemies", "Enemies suffer more knockback."),
        new(Perk.Floaty, "Floaty", "You fall slower."),
        new(Perk.MuscleArms, "Muscle Arms", "Reduced weapon recoil."),
        new(Perk.LastChance, "Last Chance", "When you die, you explode."),
        new(Perk.Objectification, "Objectification", "Your web can attach to enemies."),
        new(Perk.Picky, "Picky", "Choose from more cards."),
        new(Perk.PositiveEncouragement, "Positive Encouragement", "Random chance to spawn with a shield."),
        new(Perk.SafetyBubble, "Safety Bubble", "Spawn with a shield."),
        new(Perk.SafetyNet, "Safety Net", "Gain a shield on your last life."),
        new(Perk.PowerWeb, "Power Web", "Stronger web pull."),
        new(Perk.SizeMatters, "Size Matters", "Laser sabers are longer."),
        new(Perk.ThickBlades, "Thick Blades", "Laser sabers are wider."),
        new(Perk.ParticleTechnology, "Particle Technology", "Laser sabers cause more knockback."),
        new(Perk.StrongLegs, "Strong Legs", "Higher jumps."),
        new(Perk.SupplyChain, "Supply Chain", "Weapon crates refill faster."),
        new(Perk.Beeplomacy, "Beeplomacy", "Start each level with a friendly wasp."),
        new(Perk.SpiderStorage, "Spider Storage", "+1 max life (you still have to earn it)."),
        new(Perk.ImmovableObject, "Immovable Object", "You suffer less knockback."),
        new(Perk.MoreParticleBlades, "More Particle Blades", "Weapon crates hold laser sabers more often."),
    };

    public static PerkInfo Info(Perk p) => All[(int)p];
}

public sealed partial class Sim
{
    public const int WavesPerLevel = 5;
    public const int WaveStartLives = 3;
    public const int PerkPickTimeout = 60 * 30; // nobody picking for 30 s takes the highlighted card

    public int MaxLives => WaveStartLives + Spiders.Sum(s => s.Has(Perk.SpiderStorage) ? 1 : 0);
    public bool AnyHas(Perk p) => Spiders.Exists(s => s.Has(p));

    // Bullet time from Adrenaline / Blademaster: while it runs, bugs and their shots only
    // move on every other tick.
    public int SlowMo { get; private set; }
    private bool BugsFrozenThisTick => SlowMo > 0 && (Tick & 1) == 0;

    private void StartPerkChoice()
    {
        SetPhase(Phase.PerkChoice);
        foreach (var s in Spiders)
        {
            var pool = Perks.All.Select(i => i.Perk).Where(p => p == Perk.Nothing || !s.Has(p)).ToList();
            int hand = s.Has(Perk.Picky) ? 4 : 3;
            s.Offer.Clear();
            while (s.Offer.Count < hand && pool.Count > 0)
            {
                int k = _rng.Range(pool.Count);
                s.Offer.Add(pool[k]);
                pool.RemoveAt(k);
            }
            s.Cursor = 0;
            s.Picked = false;
            s.BotThink = 30 + _rng.Range(60);
        }
    }

    // Test hook: jump straight to the card pick.
    internal void DebugStartPerkChoice() => StartPerkChoice();

    private void UpdatePerkChoice(ReadOnlySpan<SpiderInput> humanInputs)
    {
        bool timeout = PhaseTimer >= PerkPickTimeout;
        foreach (var s in Spiders)
        {
            SpiderInput inp = s.IsBot ? default : s.Index < humanInputs.Length ? humanInputs[s.Index] : default;
            Buttons pressed = inp.Buttons & ~s.Prev;
            s.Prev = inp.Buttons;
            if (s.Picked || s.Offer.Count == 0) continue;

            if (s.IsBot)
            {
                if (--s.BotThink <= 0) { s.Cursor = _rng.Range(s.Offer.Count); s.Picked = true; }
            }
            else
            {
                if ((pressed & Buttons.Left) != 0) s.Cursor = (s.Cursor + s.Offer.Count - 1) % s.Offer.Count;
                if ((pressed & Buttons.Right) != 0) s.Cursor = (s.Cursor + 1) % s.Offer.Count;
                if ((pressed & (Buttons.Jump | Buttons.Fire)) != 0 || timeout) s.Picked = true;
            }
            if (s.Picked) Emit(EventKind.PerkPicked, s.Pos, s.Index);
        }

        if (!Spiders.TrueForAll(s => s.Picked || s.Offer.Count == 0)) return;

        foreach (var s in Spiders)
        {
            if (s.Offer.Count > 0) s.Perks |= 1UL << (int)s.Offer[s.Cursor];
            s.Offer.Clear();
        }
        // Next arena, one life back, and the waves keep counting up.
        Lives = System.Math.Min(Lives + 1, MaxLives);
        LoadLevel((LevelIndex + 1) % LevelList.Count, keepProgress: true);
    }

    // Applied whenever a spider (re)spawns.
    private void GrantSpawnShield(Spider s)
    {
        if (s.Has(Perk.SafetyBubble) || (s.Has(Perk.PositiveEncouragement) && _rng.Chance(35)))
            s.Shield = true;
    }

    private void SpawnFriendlyWasps()
    {
        foreach (var s in Spiders)
        {
            if (!s.Has(Perk.Beeplomacy)) continue;
            var w = SpawnEnemy(EnemyKind.Wasp, s.Pos - V2.Of(0, 24));
            w.Friendly = true;
            w.Hp = 4;
        }
    }

    // Last Chance: a burst that hurts every bug (and rival) nearby.
    private void Explode(V2 at, int byIndex, int team)
    {
        Fx r = Fx.FromInt(44);
        foreach (var e in Enemies)
            if (!e.Friendly && e.Alive && (e.Pos - at).WithinRadius(r)) HurtEnemy(e, 5, byIndex);
        foreach (var o in Spiders)
            if (o.Alive && o.Team != team && (o.Pos - at).WithinRadius(r)) Kill(o, byIndex);
        Emit(EventKind.Explosion, at, byIndex);
    }
}
