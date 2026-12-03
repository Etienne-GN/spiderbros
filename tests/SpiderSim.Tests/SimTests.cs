using ArcadeCore.Core;

namespace SpiderSim.Tests;

public class SimTests
{
    private static SpiderInput In(Buttons b, int ax = 127, int ay = 0) =>
        new() { Buttons = b, AimX = (sbyte)ax, AimY = (sbyte)ay };

    private static Sim Story(int humans = 1) => new(new MatchConfig { Mode = GameMode.Story, Humans = humans });

    private static void Run(Sim sim, int ticks, params SpiderInput[] inputs)
    {
        for (int i = 0; i < ticks; i++) sim.Step(inputs);
    }

    [Test]
    public void SpiderFallsAndLandsOnGround()
    {
        var sim = Story();
        Run(sim, 60, default(SpiderInput));
        var s = sim.Spiders[0];
        Assert.That(s.Alive, Is.True);
        Assert.That(s.Surface, Is.EqualTo(Surface.Floor));
        Assert.That(s.Vel.Y, Is.EqualTo(Fx.Zero));
    }

    [Test]
    public void JumpLeavesTheGroundAndComesBack()
    {
        var sim = Story();
        Run(sim, 60, default(SpiderInput));
        Fx groundY = sim.Spiders[0].Pos.Y;
        sim.Step(new[] { In(Buttons.Jump) });
        Run(sim, 10, In(Buttons.Jump));
        Assert.That(sim.Spiders[0].Pos.Y, Is.LessThan(groundY - Fx.FromInt(20)));
        Run(sim, 80, default(SpiderInput));
        Assert.That(sim.Spiders[0].Pos.Y, Is.EqualTo(groundY));
    }

    [Test]
    public void RunningRightMovesRight()
    {
        var sim = Story();
        Run(sim, 30, default(SpiderInput));
        Fx x0 = sim.Spiders[0].Pos.X;
        Run(sim, 30, In(Buttons.Right));
        Assert.That(sim.Spiders[0].Pos.X, Is.GreaterThan(x0 + Fx.FromInt(40)));
    }

    [Test]
    public void PushingIntoAWallClimbsIt()
    {
        // A one-column test map: floor plus a tall wall on the right.
        var sim = Story();
        Run(sim, 30, default(SpiderInput));
        // Walk left into the map's left boundary wall (column -1 is solid) and keep pushing.
        Run(sim, 60, In(Buttons.Left));
        var s = sim.Spiders[0];
        Assert.That(s.Surface, Is.EqualTo(Surface.WallLeft));
        Fx y = s.Pos.Y;
        Run(sim, 20, In(Buttons.Left));
        Assert.That(s.Pos.Y, Is.LessThan(y - Fx.FromInt(10)));
    }

    [Test]
    public void WebAnchorsToCeilingAndHoldsSpiderOnRope()
    {
        var sim = new Sim(new MatchConfig { Mode = GameMode.Story, LevelIndex = 1 }); // the log has a low ceiling
        Run(sim, 30, default(SpiderInput));
        var straightUp = In(Buttons.Web, 0, -127);
        Run(sim, 25, straightUp);
        var s = sim.Spiders[0];
        Assert.That(s.Web, Is.EqualTo(WebState.Anchored));
        Run(sim, 60, straightUp);
        Assert.That((s.Pos - s.WebPos).Length, Is.LessThanOrEqualTo(s.RopeLen + Fx.One));
        Run(sim, 1, default(SpiderInput));
        Assert.That(s.Web, Is.EqualTo(WebState.None));
    }

    [Test]
    public void InputRoundTrips()
    {
        var a = In(Buttons.Left | Buttons.Fire | Buttons.Web, -100, 55);
        var b = SpiderInput.Decode(a.Encode());
        Assert.That(b.Buttons, Is.EqualTo(a.Buttons));
        Assert.That(b.AimX, Is.EqualTo(a.AimX));
        Assert.That(b.AimY, Is.EqualTo(a.AimY));
        Assert.That(SpiderInput.Decode(Array.Empty<byte>()).Buttons, Is.EqualTo(Buttons.None));
    }

    [Test]
    public void MatchConfigRoundTrips()
    {
        var c = new MatchConfig { Mode = GameMode.Versus, Humans = 2, Bots = 2, Teams = new byte[] { 0, 1, 0, 1 }, LevelIndex = 1, RoundsToWin = 3, Seed = 0xABCDEF };
        var d = MatchConfig.Decode(c.Encode())!;
        Assert.That(d.Mode, Is.EqualTo(c.Mode));
        Assert.That(d.Humans, Is.EqualTo(2));
        Assert.That(d.Bots, Is.EqualTo(2));
        Assert.That(d.Teams, Is.EqualTo(c.Teams));
        Assert.That(d.LevelIndex, Is.EqualTo(1));
        Assert.That(d.RoundsToWin, Is.EqualTo(3));
        Assert.That(d.Seed, Is.EqualTo(c.Seed));
    }

    [Test]
    public void AllLevelsParseWithWhatTheirModeNeeds()
    {
        foreach (var def in Levels.Story.Concat(Levels.Parkour))
            Assert.That(new Level(def.Name, def.Rows).Spawns.Any(s => s.Kind == SpawnKind.Goal), def.Name + " needs a goal");
        foreach (var def in Levels.Arenas)
            Assert.That(new Level(def.Name, def.Rows).Spawns.Any(s => s.Kind == SpawnKind.Portal), def.Name + " needs portals");
    }

    // Pseudo-random but reproducible human input, to shake the sim hard.
    private static SpiderInput Noise(Rng r) => new()
    {
        Buttons = (Buttons)(r.Next() & 0x7F),
        AimX = (sbyte)(r.Range(255) - 127),
        AimY = (sbyte)(r.Range(255) - 127),
    };

    private static uint RollingHash(MatchConfig cfg, int ticks, ulong inputSeed)
    {
        var sim = new Sim(cfg);
        var r = new Rng(inputSeed);
        uint h = 0;
        var inputs = new SpiderInput[2];
        for (int t = 0; t < ticks; t++)
        {
            inputs[0] = Noise(r);
            inputs[1] = Noise(r);
            sim.Step(inputs);
            h = Determinism.Hash(BitConverter.GetBytes(h).Concat(sim.Digest()).ToArray());
        }
        return h;
    }

    [TestCase(GameMode.Story, 2, 0)]
    [TestCase(GameMode.Waves, 2, 0)]
    [TestCase(GameMode.Versus, 2, 2)]
    [TestCase(GameMode.Parkour, 2, 0)]
    public void SameInputsGiveIdenticalState(GameMode mode, int humans, int bots)
    {
        var cfg = new MatchConfig { Mode = mode, Humans = humans, Bots = bots, Teams = new byte[] { 0, 1, 0, 1 } };
        uint a = RollingHash(cfg, 3000, 42);
        uint b = RollingHash(cfg, 3000, 42);
        uint c = RollingHash(cfg, 3000, 43);
        Assert.That(a, Is.EqualTo(b));
        Assert.That(a, Is.Not.EqualTo(c));
    }

    [Test]
    public void WavesSpawnAndBotsFightInVersus()
    {
        var waves = new Sim(new MatchConfig { Mode = GameMode.Waves });
        Run(waves, 400, default(SpiderInput));
        Assert.That(waves.Wave, Is.EqualTo(1));
        Assert.That(waves.Enemies.Count, Is.GreaterThan(0));

        // Four CPU spiders, 2v2, for a long time: rounds must get decided.
        var vs = new Sim(new MatchConfig { Mode = GameMode.Versus, Humans = 0, Bots = 4, Teams = new byte[] { 0, 1, 0, 1 } });
        for (int i = 0; i < 60 * 60 * 5 && vs.Phase != Phase.Won; i++) vs.Step(ReadOnlySpan<SpiderInput>.Empty);
        Assert.That(vs.TeamScores.Sum(), Is.GreaterThan(0), "bots never won a round in 5 minutes");
    }
}
