using Godot;
using ArcadeCore.Core;
using SpiderCore;

namespace SpiderBros;

// The play scene: owns the Sim, feeds it inputs (locally at a fixed 60 Hz, or through the
// lockstep manager online), and drives the camera, world view and HUD.
public partial class Game : Node2D, IGameScene
{
    public string GameId => "spiderbros";
    public int LocalPlayerIndex { get; set; }

    private enum Stage { Cards, Connecting, Running, Epilogue }

    private Sim? _sim;
    private MatchConfig _cfg = null!;
    private LockstepManager? _net;
    private Stage _stage;
    private bool _paused;
    private double _accum;

    private Camera2D _camera = null!;
    private WorldView _view = null!;
    private BackgroundView _bg = null!;
    private Hud _hud = null!;
    private Control _crosshair = null!;
    private ColorRect _slowTint = null!;

    private readonly Queue<string> _cards = new();
    private PlayerControls _kbm = new(ControlDevice.KeyboardMouse);
    private PlayerControls? _p1Pad, _p2;
    private int _shownLevel = -1;
    private Stage _afterCards = Stage.Running;
    private bool _readySent;

    // Debug / screenshot hooks: godot-mono --path . -- --mode=versus --demo --autoshot=out.png
    private string? _autoShot;
    private bool _debugPerkPick, _debugAcid;
    private WeaponKind _debugArm;
    private int _autoShotFrame = 240, _frame;

    public override void _Ready()
    {
        AddChild(new ControlsTracker());

        var bgLayer = new CanvasLayer { Layer = -10 };
        AddChild(bgLayer);
        _bg = new BackgroundView();
        bgLayer.AddChild(_bg);

        _view = new WorldView();
        AddChild(_view);

        _camera = new Camera2D { Zoom = new Vector2(3, 3) };
        AddChild(_camera);
        _camera.MakeCurrent();

        var hudLayer = new CanvasLayer { Layer = 10 };
        AddChild(hudLayer);
        hudLayer.AddChild(new Vignette());
        // Bullet time (Adrenaline / Blademaster): a cold tint over the world.
        _slowTint = new ColorRect { Color = new Color(0.3f, 0.6f, 1f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _slowTint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hudLayer.AddChild(_slowTint);
        _hud = new Hud();
        hudLayer.AddChild(_hud);
        _crosshair = new Crosshair();
        hudLayer.AddChild(_crosshair);

        var gm = GameManager.Instance;
        _cfg = gm.Config;
        ParseDebugArgs();
        SetupDevices();

        switch (gm.NetRole)
        {
            case NetRole.None:
                StartSim(_cfg);
                QueueIntroCards();
                _stage = _cards.Count > 0 ? Stage.Cards : Stage.Running;
                break;

            case NetRole.Host:
                _net = new LockstepManager(this, 0);
                _net.Lobby.LocalSettings = _cfg.Encode();
                WireNet();
                if (_net.StartHost(gm.Port) != Error.Ok) { Fail("Couldn't open port " + gm.Port); return; }
                StartSim(_cfg);
                QueueIntroCards();
                _afterCards = Stage.Connecting;
                _stage = _cards.Count > 0 ? Stage.Cards : Stage.Connecting;
                break;

            case NetRole.Guest:
                _net = new LockstepManager(this, 1);
                WireNet();
                if (_net.StartGuest(gm.JoinAddress, gm.Port) != Error.Ok) { Fail("Couldn't reach " + gm.JoinAddress); return; }
                _stage = Stage.Connecting; // the sim is built once the host's match config arrives
                break;
        }
    }

    private void StartSim(MatchConfig cfg)
    {
        _cfg = cfg;
        _sim = new Sim(cfg);
        if (_debugPerkPick) _sim.DebugStartPerkChoice();
        if (_debugAcid) _sim.DebugAcidNow();
        _view.Sim = _sim;
        _bg.Theme = WorldView.ThemeFor(_sim.Level.Name);
        _shownLevel = -1;
        SnapCamera();
    }

    private void QueueIntroCards()
    {
        if (_sim == null || _cfg.Mode != GameMode.Story) return;
        if (_cfg.LevelIndex == 0 && !GameManager.Instance.PrologueSeen)
        {
            foreach (var line in Levels.Prologue) _cards.Enqueue(line);
            GameManager.Instance.PrologueSeen = true;
        }
    }

    private void SetupDevices()
    {
        var pads = Input.GetConnectedJoypads();
        if (_cfg.Humans >= 2 && GameManager.Instance.NetRole == NetRole.None)
        {
            if (pads.Count >= 2) { _p1Pad = new PlayerControls(ControlDevice.Gamepad, pads[0]); _p2 = new PlayerControls(ControlDevice.Gamepad, pads[1]); }
            else if (pads.Count == 1) _p2 = new PlayerControls(ControlDevice.Gamepad, pads[0]);
            else _p2 = new PlayerControls(ControlDevice.KeyboardArrows);
        }
        else if (pads.Count >= 1) _p1Pad = new PlayerControls(ControlDevice.Gamepad, pads[0]);
    }

    private void WireNet()
    {
        _net!.OnFailed += err => CallDeferred(nameof(Fail), err switch
        {
            NetError.Desync => "Out of sync with the other player :(",
            NetError.OpponentDisconnected => "The other player left.",
            _ => "Connection lost.",
        });
    }

    private void Fail(string message)
    {
        _stage = Stage.Connecting;
        _net?.Dispose();
        _net = null;
        _hud.SetBanner("Disconnected", message, new Color(1f, 0.5f, 0.4f));
        _hud.SetHint("Esc: back to menu");
    }

    // --- per frame ----------------------------------------------------------------------

    public override void _Process(double delta)
    {
        _frame++;
        if (_autoShot != null && _frame == _autoShotFrame) { SaveShot(); return; }

        if (_net != null) PumpNet(delta);
        else if (_stage == Stage.Running && !_paused && _sim != null) StepLocal(delta);

        if (_sim != null)
        {
            UpdateCamera(delta);
            _hud.UpdateFrom(_sim);
            float targetTint = _sim.SlowMo > 0 ? 0.12f : 0f;
            _slowTint.Color = _slowTint.Color with { A = Mathf.Lerp(_slowTint.Color.A, targetTint, (float)Math.Min(1, delta * 8)) };
            UpdateBanners();
        }
        _crosshair.Visible = _stage == Stage.Running && !_paused && _p1PadInactive;
        Input.MouseMode = _crosshair.Visible ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
    }

    private bool _p1PadInactive => !ControlsTracker.LastWasPad || _p1Pad == null;

    private void StepLocal(double delta)
    {
        _accum = Math.Min(_accum + delta, 0.1);
        Span<SpiderInput> inputs = stackalloc SpiderInput[2];
        while (_accum >= NetConfig.TickSeconds)
        {
            _accum -= NetConfig.TickSeconds;
            inputs[0] = ReadPlayer1(0);
            inputs[1] = _p2 != null ? _p2.Read(Vector2.Zero) : default;
            if (_debugArm != WeaponKind.None) // debug only: keep everyone holding one weapon
                foreach (var sp in _sim!.Spiders)
                    if (sp.Alive && sp.Weapon == WeaponKind.None) _sim.DebugArm(sp, _debugArm);
            _sim!.Step(inputs[.._cfg.Humans]);
            _view.OnEvents(_sim.Events);
        }
    }

    private SpiderInput ReadPlayer1(int spiderIndex)
    {
        Vector2 mouseAim = Vector2.Zero;
        if (_sim != null && spiderIndex < _sim.Spiders.Count)
            mouseAim = _view.GetGlobalMousePosition() - _sim.Spiders[spiderIndex].Pos.ToGodot();
        if (_p1Pad != null && ControlsTracker.LastWasPad) return _p1Pad.Read(Vector2.Zero);
        return _kbm.Read(mouseAim);
    }

    private void PumpNet(double delta)
    {
        var net = _net!;
        // Guest: adopt the host's match config as soon as its hello arrives.
        if (_sim == null && net.Lobby.GuestJoined)
        {
            var cfg = MatchConfig.Decode(net.Lobby.RemoteSettings);
            if (cfg == null) { Fail("The host is running a different version."); return; }
            StartSim(cfg);
            QueueIntroCards();
            _afterCards = Stage.Connecting;
            _stage = _cards.Count > 0 ? Stage.Cards : Stage.Connecting;
        }

        if (_stage == Stage.Connecting && _sim != null && !_readySent)
        {
            net.SetReady();
            _readySent = true;
        }
        if (net.State == LockstepManager.Phase.Running) _stage = _stage == Stage.Epilogue ? Stage.Epilogue : Stage.Running;
        net.Update(delta);
    }

    // --- IGameScene (lockstep) ----------------------------------------------------------

    public byte[] SerializeLocalInput() =>
        _stage == Stage.Running ? ReadPlayer1(LocalPlayerIndex).Encode() : Array.Empty<byte>();

    public byte[] StepSim(PlayerInput p0, PlayerInput p1, uint tick)
    {
        if (_sim == null) return Array.Empty<byte>();
        Span<SpiderInput> inputs = stackalloc SpiderInput[2];
        inputs[0] = SpiderInput.Decode(p0.Payload);
        inputs[1] = SpiderInput.Decode(p1.Payload);
        _sim.Step(inputs);
        _view.OnEvents(_sim.Events);
        return _sim.Digest();
    }

    // --- input outside of gameplay ------------------------------------------------------

    public override void _UnhandledInput(InputEvent e)
    {
        bool confirm = e.IsPressed() && !e.IsEcho() && (
            (e is InputEventKey k && k.PhysicalKeycode is Key.Space or Key.Enter or Key.KpEnter) ||
            (e is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left) ||
            (e is InputEventJoypadButton jb && jb.ButtonIndex is JoyButton.A or JoyButton.Start));
        bool back = e.IsPressed() && !e.IsEcho() && (
            (e is InputEventKey k2 && k2.PhysicalKeycode == Key.Escape) ||
            (e is InputEventJoypadButton jb2 && jb2.ButtonIndex == JoyButton.Back));
        bool quit = e is InputEventKey kq && kq.Pressed && kq.PhysicalKeycode == Key.Q;

        if (_stage is Stage.Cards or Stage.Epilogue)
        {
            if (confirm) AdvanceCard();
            else if (back) Leave();
            return;
        }

        if (back)
        {
            if (_net != null || _sim == null || _stage == Stage.Connecting) { Leave(); return; }
            _paused = !_paused;
            return;
        }
        if (_paused && quit) { Leave(); return; }

        // End-of-match: retry locally.
        if (confirm && _net == null && _sim != null && IsFinished(_sim))
        {
            if (_cfg.Mode == GameMode.Story) Leave();
            else StartSim(_cfg);
        }
    }

    private static bool IsFinished(Sim sim) =>
        sim.Phase == Phase.Won || (sim.Phase == Phase.GameOver && sim.Mode != GameMode.Story);

    private void AdvanceCard()
    {
        if (_cards.Count > 0) _cards.Dequeue();
        if (_cards.Count > 0) return;
        if (_stage == Stage.Epilogue) { Leave(); return; }
        _stage = _afterCards;
    }

    private void Leave()
    {
        _net?.Dispose();
        _net = null;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GameManager.Instance.BackToMenu();
    }

    public override void _ExitTree() => _net?.Dispose();

    // --- banners and cards --------------------------------------------------------------

    private void UpdateBanners()
    {
        var sim = _sim!;
        string hint = "";
        _hud.SetCard(_cards.Count > 0 ? _cards.Peek() : "");

        if (_stage == Stage.Cards || _stage == Stage.Epilogue)
        {
            _hud.SetBanner(_stage == Stage.Epilogue ? "" : sim.Mode == GameMode.Story && _cfg.LevelIndex == 0 ? "SPIDER BROS" : "");
            _hud.SetHint("Jump / click: continue    Esc: menu");
            return;
        }

        if (_stage == Stage.Connecting && _net != null)
        {
            string sub = GameManager.Instance.NetRole == NetRole.Host
                ? $"Hosting on {LocalAddresses()}  port {GameManager.Instance.Port}\nWaiting for player 2..."
                : $"Connecting to {GameManager.Instance.JoinAddress}...";
            if (_net.Session.IsConnected) sub = "Connected! Starting...";
            _hud.SetBanner("Online", sub);
            _hud.SetHint("Esc: cancel");
            return;
        }

        // Level intro card for the first few seconds of each story level.
        if (sim.Mode == GameMode.Story && sim.Phase == Phase.Playing && _shownLevel != sim.LevelIndex)
        {
            _shownLevel = sim.LevelIndex;
            _bg.Theme = WorldView.ThemeFor(sim.Level.Name);
            _levelCardUntil = Time.GetTicksMsec() + 6500;
        }
        if (sim.Mode != GameMode.Story) _bg.Theme = WorldView.ThemeFor(sim.Level.Name);
        if (sim.Mode == GameMode.Story && Time.GetTicksMsec() < _levelCardUntil && sim.Phase == Phase.Playing && _cards.Count == 0)
            _hud.SetCard(string.Join("\n", sim.Def.Story));

        string banner = "", subText = "";
        Color? color = null;
        switch (sim.Phase)
        {
            case Phase.Playing:
                if (sim.Mode == GameMode.Story && sim.PhaseTimer < 150) banner = sim.Def.Title;
                if (sim.Mode == GameMode.Waves && sim.PhaseTimer < 90) banner = $"WAVE {sim.Wave}";
                if (sim.Mode == GameMode.Versus && sim.PhaseTimer < 60) banner = "FIGHT!";
                if (sim.Mode == GameMode.Parkour && sim.PhaseTimer < 90) banner = "GO!";
                break;
            case Phase.Intermission when sim.Mode == GameMode.Waves:
                if (sim.Wave % Sim.WavesPerLevel == 0)
                {
                    // Fresh arena (start of a run, or just after a perk pick).
                    banner = sim.Def.Title.ToUpper();
                    subText = sim.Wave == 0 ? "Grab a weapon from a crate!" : $"Level {sim.Wave / Sim.WavesPerLevel + 1}  -  one life restored";
                }
                else
                {
                    banner = $"WAVE {sim.Wave} CLEARED";
                    int left = Sim.WavesPerLevel - sim.Wave % Sim.WavesPerLevel;
                    subText = $"{left} more wave{(left > 1 ? "s" : "")} until the next perk";
                }
                color = new Color(0.6f, 1f, 0.8f);
                break;
            case Phase.PerkChoice:
                break; // the PerkPicker overlay takes the screen
            case Phase.Intermission when sim.Mode == GameMode.Versus:
                banner = sim.RoundWinner < 0 ? "DRAW!" : $"{Hud.TeamName(sim.RoundWinner).ToUpper()} TAKES THE ROUND";
                color = sim.RoundWinner < 0 ? null : WorldView.PlayerColor(sim.RoundWinner).Lightened(0.3f);
                break;
            case Phase.Clear:
                banner = "LEVEL CLEAR!";
                color = new Color(1f, 0.95f, 0.5f);
                if (sim.LevelIndex + 1 < sim.LevelList.Count)
                    subText = "Next: " + sim.LevelList[sim.LevelIndex + 1].Title;
                break;
            case Phase.GameOver:
                banner = "GAME OVER";
                color = new Color(1f, 0.4f, 0.35f);
                subText = sim.Mode == GameMode.Waves ? $"You survived to wave {sim.Wave}   -   score {sim.Score}" : "Back to the start of the level...";
                if (sim.Mode == GameMode.Waves) hint = _net == null ? "Jump: try again    Esc: menu" : "Esc: menu";
                break;
            case Phase.Won:
                switch (sim.Mode)
                {
                    case GameMode.Story:
                        if (_stage != Stage.Epilogue)
                        {
                            foreach (var line in Levels.Epilogue) _cards.Enqueue(line);
                            _stage = Stage.Epilogue;
                        }
                        break;
                    case GameMode.Versus:
                        banner = $"{Hud.TeamName(sim.RoundWinner).ToUpper()} WINS!";
                        color = WorldView.PlayerColor(sim.RoundWinner).Lightened(0.3f);
                        break;
                    case GameMode.Parkour:
                        banner = "FINISHED!";
                        subText = Hud.FormatTime(sim.ParkourTicks);
                        color = new Color(0.6f, 1f, 1f);
                        break;
                }
                if (sim.Mode != GameMode.Story) hint = _net == null ? "Jump: play again    Esc: menu" : "Esc: menu";
                break;
        }
        if (_paused)
        {
            banner = "PAUSED";
            subText = "";
            hint = "Esc: resume    Q: quit to menu";
            color = null;
        }
        _hud.SetBanner(banner, subText, color);
        _hud.SetHint(hint);
    }

    private ulong _levelCardUntil;

    private static string LocalAddresses()
    {
        var addrs = IP.GetLocalAddresses()
            .Where(a => a.Contains('.') && !a.StartsWith("127.") && !a.StartsWith("169.254."))
            .ToArray();
        return addrs.Length > 0 ? string.Join(" / ", addrs) : "this machine";
    }

    // --- camera -------------------------------------------------------------------------

    private (Vector2 center, Vector2 extent) Framing()
    {
        var sim = _sim!;
        Vector2 min = new(float.MaxValue, float.MaxValue), max = new(float.MinValue, float.MinValue);
        bool any = false;
        foreach (var s in sim.Spiders)
        {
            // Follow the people; in a CPU-only demo, follow everyone.
            if (!s.Alive || (s.IsBot && _cfg.Humans > 0)) continue;
            Vector2 p = s.Pos.ToGodot();
            min = min.Min(p);
            max = max.Max(p);
            any = true;
        }
        if (!any)
        {
            foreach (var s in sim.Spiders) { Vector2 p = s.Pos.ToGodot(); min = min.Min(p); max = max.Max(p); }
        }
        return ((min + max) * 0.5f, max - min);
    }

    private Vector2 TargetZoom(Vector2 extent)
    {
        Vector2 vp = GetViewportRect().Size;
        bool arena = _cfg.Mode is GameMode.Waves or GameMode.Versus;
        var level = _sim!.Level;
        // Side-scrollers: show the full height of short levels (caves read as caves).
        float baseZoom = arena ? 2.0f
            : level.Height <= 22 ? Mathf.Min(3f, vp.Y / (level.Height * Level.TileSize)) : 2.6f;
        Vector2 need = extent + new Vector2(160, 120);
        float z = Mathf.Min(baseZoom, Mathf.Min(vp.X / need.X, vp.Y / need.Y));
        // Arenas: never zoom out past the point where the whole arena fits.
        var lvl = _sim!.Level;
        float fitAll = Mathf.Min(vp.X / (lvl.Width * Level.TileSize), vp.Y / (lvl.Height * Level.TileSize));
        z = Mathf.Max(z, Mathf.Max(arena ? fitAll : 1.6f, 1.2f));
        return new Vector2(z, z);
    }

    private void SnapCamera()
    {
        var (c, ext) = Framing();
        _camera.Zoom = TargetZoom(ext);
        _camera.Position = ClampToLevel(c, _camera.Zoom);
    }

    private void UpdateCamera(double delta)
    {
        var (c, ext) = Framing();
        float t = 1f - Mathf.Exp(-(float)delta * 6f);
        _camera.Zoom = _camera.Zoom.Lerp(TargetZoom(ext), t * 0.5f);
        _camera.Position = _camera.Position.Lerp(ClampToLevel(c, _camera.Zoom), t);
        _camera.Offset = _view.Shake;

        Vector2 half = GetViewportRect().Size / _camera.Zoom / 2f;
        _view.VisibleWorld = new Rect2(_camera.Position - half, half * 2f);
        _bg.CameraPos = _camera.Position;
    }

    private Vector2 ClampToLevel(Vector2 p, Vector2 zoom)
    {
        var lvl = _sim!.Level;
        Vector2 half = GetViewportRect().Size / zoom / 2f;
        float w = lvl.Width * Level.TileSize, h = lvl.Height * Level.TileSize;
        float x = w <= half.X * 2 ? w / 2 : Mathf.Clamp(p.X, half.X, w - half.X);
        float y = h <= half.Y * 2 ? h / 2 : Mathf.Clamp(p.Y, half.Y, h - half.Y);
        return new Vector2(x, y);
    }

    // --- debug --------------------------------------------------------------------------

    private void ParseDebugArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            string[] kv = arg.TrimStart('-').Split('=', 2);
            string val = kv.Length > 1 ? kv[1] : "";
            switch (kv[0])
            {
                case "mode": _cfg.Mode = Enum.Parse<GameMode>(val, ignoreCase: true); break;
                case "level": _cfg.LevelIndex = int.Parse(val); break;
                case "humans": _cfg.Humans = int.Parse(val); break;
                case "bots": _cfg.Bots = int.Parse(val); break;
                case "demo": _cfg.Humans = 0; _cfg.Bots = 4; _cfg.Teams = new byte[] { 0, 1, 2, 3 }; GameManager.Instance.PrologueSeen = true; break;
                case "autoshot": _autoShot = val; GameManager.Instance.PrologueSeen = true; break;
                case "frames": _autoShotFrame = int.Parse(val); break;
                case "net" when val == "host": GameManager.Instance.NetRole = NetRole.Host; _cfg.Humans = 2; break;
                case "net" when val == "join": GameManager.Instance.NetRole = NetRole.Guest; break;
                case "addr": GameManager.Instance.JoinAddress = val; break;
                case "perkpick": _debugPerkPick = true; break;
                case "arm": _debugArm = Enum.Parse<WeaponKind>(val, ignoreCase: true); break;
                case "acid": _debugAcid = true; break;
            }
        }
    }

    private void SaveShot()
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(_autoShot!);
        GD.Print($"saved {_autoShot} tick={_sim?.Tick} net={_net?.State.ToString() ?? "local"} phase={_sim?.Phase} scores={string.Join(",", _sim?.TeamScores ?? Array.Empty<int>())}");
        GetTree().Quit();
    }
}

// Mouse crosshair (the OS cursor is hidden while playing with keyboard + mouse).
public partial class Crosshair : Control
{
    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;
    public override void _Process(double delta) { Position = GetViewport().GetMousePosition(); QueueRedraw(); }
    public override void _Draw()
    {
        var c = new Color(1, 1, 1, 0.9f);
        DrawArc(Vector2.Zero, 9, 0, Mathf.Tau, 24, c, 2f);
        DrawLine(new Vector2(-14, 0), new Vector2(-5, 0), c, 2f);
        DrawLine(new Vector2(5, 0), new Vector2(14, 0), c, 2f);
        DrawLine(new Vector2(0, -14), new Vector2(0, -5), c, 2f);
        DrawLine(new Vector2(0, 5), new Vector2(0, 14), c, 2f);
    }
}
