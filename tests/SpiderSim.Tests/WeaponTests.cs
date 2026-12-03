namespace SpiderSim.Tests;

public class WeaponTests
{
    private static SpiderInput In(Buttons b, int ax = 127, int ay = 0) =>
        new() { Buttons = b, AimX = (sbyte)ax, AimY = (sbyte)ay };

    private static void Run(Sim sim, int ticks, params SpiderInput[] inputs)
    {
        for (int i = 0; i < ticks; i++) sim.Step(inputs);
    }

    private static readonly SpiderInput[] Idle = { default, default };

    // Two people, two teams, settled on the floor with spawn protection worn off.
    private static Sim Duel(VersusModifier mods = VersusModifier.None, int level = 0)
    {
        var sim = new Sim(new MatchConfig { Mode = GameMode.Versus, Humans = 2, LevelIndex = level, Modifiers = mods });
        Run(sim, 90, Idle);
        return sim;
    }

    private static ulong Bit(Perk p) => 1UL << (int)p;

    [Test]
    public void EveryGunFiresAndRunsDry()
    {
        foreach (WeaponKind k in Enum.GetValues<WeaponKind>())
        {
            if (k == WeaponKind.None || Weapons.IsBlade(k)) continue;
            var sim = Duel();
            var s = sim.Spiders[0];
            sim.DebugArm(s, k);
            int start = s.Ammo;
            Assert.That(start, Is.EqualTo(Weapons.BaseAmmo(k)), k.ToString());
            for (int t = 0; t < 2000 && s.Weapon == k; t++)
                sim.Step(new[] { In(t % 2 == 0 ? Buttons.Fire : Buttons.None, 0, -127), default });
            Assert.That(s.Weapon, Is.EqualTo(WeaponKind.None), $"{k} should be spent");
        }
    }

    [Test]
    public void RocketBlowsUpABugAtRange()
    {
        var sim = Duel();
        var s = sim.Spiders[0];
        sim.DebugArm(s, WeaponKind.RocketLauncher);
        var ant = sim.DebugSpawnEnemy(EnemyKind.Ant, s.Pos + V2.Of(60, 0));
        sim.Step(new[] { In(Buttons.Fire), default });
        Run(sim, 30, Idle);
        Assert.That(ant.Alive, Is.False);
        Assert.That(s.Alive, Is.True, "60 px away is outside the lethal core");
    }

    [Test]
    public void ExplosionsKillRivalsAndAreCredited()
    {
        var sim = Duel();
        var (a, b) = (sim.Spiders[0], sim.Spiders[1]);
        b.Pos = a.Pos + V2.Of(50, 0);
        sim.DebugArm(a, WeaponKind.RocketLauncher);
        sim.Step(new[] { In(Buttons.Fire), default });
        Run(sim, 30, Idle);
        Assert.That(b.Alive, Is.False);
        Assert.That(a.Kills, Is.EqualTo(1));
    }

    private static Projectile PlantMine(Sim sim, V2 at)
    {
        var m = new Projectile { Kind = ProjKind.Mine, Pos = at, Stuck = true, Life = 5000, Owner = 0, Team = 0 };
        sim.Projectiles.Add(m);
        Run(sim, 50, Idle); // arm
        return m;
    }

    [Test]
    public void MinesGoOffUnderfootUnlessYouHaveLightLegs()
    {
        var sim = Duel();
        var b = sim.Spiders[1];
        var m = PlantMine(sim, b.Pos + V2.Of(40, 0));
        b.Pos = m.Pos;
        sim.Step(Idle);
        Assert.That(b.Alive, Is.False);

        sim = Duel();
        b = sim.Spiders[1];
        b.Perks = Bit(Perk.LightLegs);
        m = PlantMine(sim, b.Pos + V2.Of(40, 0));
        b.Pos = m.Pos;
        Run(sim, 5, Idle);
        Assert.That(b.Alive, Is.True);
        Assert.That(m.Alive, Is.True);
    }

    [Test]
    public void ReflectiveBeamsMakeRailShotsBounce()
    {
        bool Bounced(bool reflective)
        {
            var sim = Duel();
            var s = sim.Spiders[0];
            if (reflective) s.Perks = Bit(Perk.ReflectiveBeams);
            sim.DebugArm(s, WeaponKind.Railvolver);
            sim.Step(new[] { In(Buttons.Fire, -127, 0), default });
            for (int t = 0; t < 60; t++)
            {
                sim.Step(Idle);
                if (sim.Projectiles.Exists(p => p.Kind == ProjKind.Rail && p.Vel.X > Fx.Zero)) return true;
            }
            return false;
        }
        Assert.That(Bounced(false), Is.False);
        Assert.That(Bounced(true), Is.True);
    }

    [Test]
    public void LaserChargesThenBeamsLongerWithBeamingTechnology()
    {
        foreach (bool tech in new[] { false, true })
        {
            var sim = Duel();
            var s = sim.Spiders[0];
            if (tech) s.Perks = Bit(Perk.BeamingTechnology);
            sim.DebugArm(s, WeaponKind.LaserCannon);
            sim.Step(new[] { In(Buttons.Fire), default });
            Assert.That(s.Charge, Is.GreaterThan(0));
            int beamTicks = 0;
            for (int t = 0; t < 200; t++) { sim.Step(Idle); if (s.BeamTimer > 0) beamTicks++; }
            Assert.That(beamTicks, Is.EqualTo(tech ? 80 : 45));
            Assert.That(s.Ammo, Is.EqualTo(Weapons.BaseAmmo(WeaponKind.LaserCannon) - 1));
        }
    }

    [Test]
    public void BeamKillsARivalInItsPath()
    {
        var sim = Duel();
        var (a, b) = (sim.Spiders[0], sim.Spiders[1]);
        b.Pos = a.Pos + V2.Of(80, 0);
        sim.DebugArm(a, WeaponKind.LaserCannon);
        sim.Step(new[] { In(Buttons.Fire), default });
        Run(sim, 40, new[] { In(Buttons.None), default });
        Assert.That(b.Alive, Is.False);
    }

    [Test]
    public void ThrownWeaponComesBackWhenYouHoldThrow()
    {
        var sim = Duel();
        var s = sim.Spiders[0];
        sim.DebugArm(s, WeaponKind.Blaster);
        sim.Step(new[] { In(Buttons.Throw), default });
        Assert.That(s.Weapon, Is.EqualTo(WeaponKind.None));
        Assert.That(sim.Drops, Has.Count.EqualTo(1));
        Run(sim, 30, Idle);
        Run(sim, 120, new[] { In(Buttons.Throw), default });
        Assert.That(s.Weapon, Is.EqualTo(WeaponKind.Blaster));
        Assert.That(s.Ammo, Is.EqualTo(30));
        Assert.That(sim.Drops, Is.Empty);
    }

    [Test]
    public void VacuumRecallsFromFarAway()
    {
        foreach (bool vacuum in new[] { false, true })
        {
            var sim = Duel();
            var s = sim.Spiders[0];
            if (vacuum) s.Perks = Bit(Perk.Vacuum);
            sim.DebugArm(s, WeaponKind.Saber);
            sim.Step(new[] { In(Buttons.Throw), default });
            sim.Drops[0].Pos = s.Pos + V2.Of(400, -40);
            sim.Step(new[] { In(Buttons.None), default });
            sim.Step(new[] { In(Buttons.Throw), default });
            Assert.That(sim.Drops[0].Returning, Is.EqualTo(vacuum));
        }
    }

    [Test]
    public void ThrownBladeCutsDownARival()
    {
        var sim = Duel();
        var (a, b) = (sim.Spiders[0], sim.Spiders[1]);
        b.Pos = a.Pos + V2.Of(40, 0);
        sim.DebugArm(a, WeaponKind.Saber);
        sim.Step(new[] { In(Buttons.Throw), default });
        Run(sim, 15, Idle);
        Assert.That(b.Alive, Is.False);
    }

    [Test]
    public void BladesWearOutWithUse()
    {
        var sim = Duel();
        var s = sim.Spiders[0];
        sim.DebugArm(s, WeaponKind.Saber);
        s.Ammo = 1;
        sim.DebugSpawnEnemy(EnemyKind.Wasp, s.Pos + V2.Of(12, 0));
        sim.Step(new[] { In(Buttons.None), default });
        Assert.That(s.Weapon, Is.EqualTo(WeaponKind.None));
    }

    [Test]
    public void OneShotAndFairWeaponsShapeTheRound()
    {
        var sim = Duel(VersusModifier.OneShot);
        Assert.That(sim.MaxAmmo(sim.Spiders[0], WeaponKind.Blaster), Is.EqualTo(1));

        sim = new Sim(new MatchConfig { Mode = GameMode.Versus, Humans = 1, Bots = 3, Modifiers = VersusModifier.FairWeapons });
        var first = sim.Spiders[0].Weapon;
        Assert.That(first, Is.Not.EqualTo(WeaponKind.None));
        Assert.That(sim.Spiders.TrueForAll(s => s.Weapon == first), Is.True);

        // Outside versus the modifiers do nothing.
        var waves = new Sim(new MatchConfig { Mode = GameMode.Waves, Modifiers = VersusModifier.OneShot });
        Assert.That(waves.MaxAmmo(waves.Spiders[0], WeaponKind.Blaster), Is.EqualTo(30));
    }

    [Test]
    public void InvadingAIBringsBugsIntoVersus()
    {
        var sim = Duel(VersusModifier.InvadingAI);
        bool sawBug = false;
        for (int t = 0; t < 900 && !sawBug; t++) { sim.Step(Idle); sawBug = sim.Enemies.Count > 0; }
        Assert.That(sawBug, Is.True);
    }

    [Test]
    public void TheAcidRisesAndEndsAStalledRound()
    {
        var sim = Duel();
        Run(sim, Sim.DeathZoneStart, Idle);
        Run(sim, 10, Idle);
        Assert.That(sim.DeathZoneActive, Is.True);
        for (int t = 0; t < 60 * 60 && sim.Phase == Phase.Playing; t++) sim.Step(Idle);
        Assert.That(sim.Phase, Is.EqualTo(Phase.Intermission));
    }

    [Test]
    public void InsulationShrugsOffSpikesForAMoment()
    {
        int TicksToDie(bool insulated)
        {
            var sim = new Sim(new MatchConfig { Mode = GameMode.Story }); // spike trench at columns 61-66
            var s = sim.Spiders[0];
            if (insulated) s.Perks = Bit(Perk.Insulation);
            Run(sim, 70, default(SpiderInput));
            s.Pos = Level.CellCenter(63, 14);
            for (int t = 0; t < 300; t++)
            {
                sim.Step(new[] { default(SpiderInput) });
                if (!s.Alive) return t;
            }
            return 999;
        }
        int bare = TicksToDie(false), insulated = TicksToDie(true);
        Assert.That(bare, Is.LessThan(20));
        Assert.That(insulated, Is.GreaterThan(bare + 30));
    }

    [Test]
    public void ConfigCarriesVersusModifiers()
    {
        var cfg = new MatchConfig { Mode = GameMode.Versus, Modifiers = VersusModifier.OneShot | VersusModifier.InvadingAI };
        Assert.That(MatchConfig.Decode(cfg.Encode())!.Modifiers, Is.EqualTo(cfg.Modifiers));
    }

    [Test]
    public void FullArsenalChaosStaysDeterministic()
    {
        uint Hash(GameMode mode)
        {
            var sim = new Sim(new MatchConfig
            {
                Mode = mode, Humans = 1, Bots = 2, Seed = 99,
                Modifiers = VersusModifier.InvadingAI,
            });
            foreach (var s in sim.Spiders) s.Perks = ~0UL & ~Bit(Perk.LightLegs);
            var r = new Rng(3);
            uint h = 0;
            for (int t = 0; t < 5000; t++)
            {
                if (t % 300 == 0) sim.DebugArm(sim.Spiders[0], (WeaponKind)(1 + t / 300 % 13));
                var inp = new SpiderInput { Buttons = (Buttons)(r.Next() & 0xFF), AimX = (sbyte)(r.Range(255) - 127), AimY = (sbyte)(r.Range(255) - 127) };
                sim.Step(new[] { inp });
                h = ArcadeCore.Core.Determinism.Hash(BitConverter.GetBytes(h).Concat(sim.Digest()).ToArray());
            }
            return h;
        }
        Assert.That(Hash(GameMode.Versus), Is.EqualTo(Hash(GameMode.Versus)));
        Assert.That(Hash(GameMode.Waves), Is.EqualTo(Hash(GameMode.Waves)));
    }
}
