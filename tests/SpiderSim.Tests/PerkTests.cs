namespace SpiderSim.Tests;

public class PerkTests
{
    private static SpiderInput In(Buttons b, int ax = 127, int ay = 0) =>
        new() { Buttons = b, AimX = (sbyte)ax, AimY = (sbyte)ay };

    private static void Run(Sim sim, int ticks, params SpiderInput[] inputs)
    {
        for (int i = 0; i < ticks; i++) sim.Step(inputs);
    }

    private static Sim Waves(int humans = 1, int bots = 0) =>
        new(new MatchConfig { Mode = GameMode.Waves, Humans = humans, Bots = bots });

    [Test]
    public void PickingACardGrantsThePerkAndMovesToTheNextArena()
    {
        var sim = Waves();
        Run(sim, 10, default(SpiderInput));
        sim.DebugStartPerkChoice();
        Assert.That(sim.Phase, Is.EqualTo(Phase.PerkChoice));
        var s = sim.Spiders[0];
        Assert.That(s.Offer, Has.Count.EqualTo(3));
        Perk wanted = s.Offer[1];

        sim.Step(new[] { In(Buttons.Right) });
        sim.Step(new[] { default(SpiderInput) });
        sim.Step(new[] { In(Buttons.Jump) });

        Assert.That(s.Has(wanted) || wanted == Perk.Nothing, Is.True);
        Assert.That(sim.LevelIndex, Is.EqualTo(1));
        Assert.That(sim.Phase, Is.EqualTo(Phase.Intermission));
        Assert.That(sim.Lives, Is.EqualTo(Sim.WaveStartLives)); // already full: capped
    }

    [Test]
    public void PickyDealsFourCardsAndOwnedPerksAreNotOfferedAgain()
    {
        var sim = Waves();
        var s = sim.Spiders[0];
        s.Perks = 1UL << (int)Perk.Picky;
        sim.DebugStartPerkChoice();
        Assert.That(s.Offer, Has.Count.EqualTo(4));
        Assert.That(s.Offer, Does.Not.Contain(Perk.Picky));
    }

    [Test]
    public void BotsPickOnTheirOwnAndHumansTimeOut()
    {
        var sim = Waves(humans: 1, bots: 1);
        sim.DebugStartPerkChoice();
        Run(sim, 200, default(SpiderInput));
        Assert.That(sim.Spiders[1].Picked, Is.True);
        Assert.That(sim.Phase, Is.EqualTo(Phase.PerkChoice)); // still waiting on the human
        Run(sim, Sim.PerkPickTimeout, default(SpiderInput));
        Assert.That(sim.Phase, Is.Not.EqualTo(Phase.PerkChoice));
    }

    [Test]
    public void ArenasCycleBackToTheFirst()
    {
        var sim = Waves();
        int count = sim.LevelList.Count;
        Assert.That(count, Is.GreaterThanOrEqualTo(3));
        for (int i = 0; i < count; i++)
        {
            sim.DebugStartPerkChoice();
            Run(sim, 2, In(Buttons.Jump));
            Run(sim, 2, default(SpiderInput));
        }
        Assert.That(sim.LevelIndex, Is.EqualTo(0));
    }

    [Test]
    public void SafetyBubbleShieldAbsorbsOneHit()
    {
        var sim = Waves();
        var s = sim.Spiders[0];
        s.Perks = 1UL << (int)Perk.SafetyBubble;
        sim.DebugStartPerkChoice();
        Run(sim, 3, In(Buttons.Jump)); // pick anything; next arena respawns us with a shield
        Assert.That(s.Shield, Is.True);
        Run(sim, 120, default(SpiderInput)); // let spawn invulnerability wear off
        // Walk into the spikes-free void? Simplest hazard: drop below the map.
        s.Pos = new V2(s.Pos.X, sim.Level.PixelHeight + Fx.FromInt(40));
        Run(sim, 1, default(SpiderInput));
        Assert.That(s.Alive, Is.True);
        Assert.That(s.Shield, Is.False);
    }

    [Test]
    public void StrongLegsJumpHigher()
    {
        Fx Peak(bool strong)
        {
            var sim = new Sim(new MatchConfig { Mode = GameMode.Story });
            if (strong) sim.Spiders[0].Perks = 1UL << (int)Perk.StrongLegs;
            Run(sim, 60, default(SpiderInput));
            Fx ground = sim.Spiders[0].Pos.Y, top = ground;
            sim.Step(new[] { In(Buttons.Jump) });
            for (int i = 0; i < 40; i++) { sim.Step(new[] { In(Buttons.Jump) }); top = Fx.Min(top, sim.Spiders[0].Pos.Y); }
            return ground - top;
        }
        Assert.That(Peak(true), Is.GreaterThan(Peak(false) + Fx.FromInt(10)));
    }

    [Test]
    public void EveryPerkHasAnEntryInItsOwnSlot()
    {
        foreach (Perk p in Enum.GetValues<Perk>())
            Assert.That(Perks.Info(p).Perk, Is.EqualTo(p));
    }

    [Test]
    public void WavesWithEveryPerkStayDeterministic()
    {
        uint Hash(ulong seed)
        {
            var sim = new Sim(new MatchConfig { Mode = GameMode.Waves, Humans = 1, Bots = 1 });
            foreach (var s in sim.Spiders) s.Perks = ~0UL;
            var r = new Rng(seed);
            uint h = 0;
            for (int t = 0; t < 4000; t++)
            {
                var inp = new SpiderInput { Buttons = (Buttons)(r.Next() & 0x7F), AimX = (sbyte)(r.Range(255) - 127), AimY = (sbyte)(r.Range(255) - 127) };
                sim.Step(new[] { inp });
                h = ArcadeCore.Core.Determinism.Hash(BitConverter.GetBytes(h).Concat(sim.Digest()).ToArray());
            }
            return h;
        }
        Assert.That(Hash(7), Is.EqualTo(Hash(7)));
    }
}
