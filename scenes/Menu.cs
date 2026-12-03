using Godot;
using ArcadeCore.Core;
using SpiderCore;

namespace SpiderBros;

// Title menu. A CPU-only versus match plays behind it as an attract mode.
public partial class Menu : Node2D
{
    private Sim _demo = null!;
    private WorldView _view = null!;
    private BackgroundView _bg = null!;
    private Camera2D _camera = null!;
    private double _accum;

    private VBoxContainer _setup = null!;
    private Control _modsRow = null!;
    private OptionButton _mods = null!;
    private Control _setupPanel = null!, _joinPanel = null!, _controlsPanel = null!;
    private Label _setupTitle = null!, _setupBlurb = null!;
    private OptionButton _players = null!, _level = null!, _bots = null!, _teams = null!, _rounds = null!;
    private Control _botsRow = null!, _teamsRow = null!, _roundsRow = null!, _playersRow = null!;
    private LineEdit _address = null!;
    private GameMode _mode;

    public override void _Ready()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        BuildDemo();
        BuildUi();
    }

    // --- attract mode -------------------------------------------------------------------

    private void BuildDemo()
    {
        var bgLayer = new CanvasLayer { Layer = -10 };
        AddChild(bgLayer);
        _bg = new BackgroundView();
        bgLayer.AddChild(_bg);
        _view = new WorldView();
        AddChild(_view);
        _camera = new Camera2D();
        AddChild(_camera);
        _camera.MakeCurrent();
        RestartDemo();
    }

    private void RestartDemo()
    {
        var cfg = new MatchConfig
        {
            Mode = GameMode.Versus, Humans = 0, Bots = 4, Teams = new byte[] { 0, 1, 2, 3 },
            LevelIndex = (int)(Time.GetTicksMsec() / 1000 % 2), RoundsToWin = 3, Seed = (uint)Time.GetTicksUsec(),
        };
        _demo = new Sim(cfg);
        _view.Sim = _demo;
        _bg.Theme = WorldView.ThemeFor(_demo.Level.Name);
    }

    private int _frame;

    public override void _Process(double delta)
    {
        // Same screenshot hook as the game scene: -- --autoshot=menu.png
        if (++_frame == 200)
            foreach (string arg in OS.GetCmdlineUserArgs())
                if (arg.StartsWith("--autoshot="))
                {
                    GetViewport().GetTexture().GetImage().SavePng(arg["--autoshot=".Length..]);
                    GetTree().Quit();
                }
        _accum = Math.Min(_accum + delta, 0.1);
        while (_accum >= NetConfig.TickSeconds)
        {
            _accum -= NetConfig.TickSeconds;
            _demo.Step(ReadOnlySpan<SpiderInput>.Empty);
            _view.OnEvents(_demo.Events);
        }
        if (_demo.Phase == Phase.Won && _demo.PhaseTimer > 120) RestartDemo();

        var lvl = _demo.Level;
        Vector2 vp = GetViewportRect().Size;
        Vector2 size = new(lvl.Width * Level.TileSize, lvl.Height * Level.TileSize);
        float z = Mathf.Max(vp.X / size.X, vp.Y / size.Y);
        _camera.Zoom = new Vector2(z, z);
        _camera.Position = size / 2;
        _view.VisibleWorld = new Rect2(Vector2.Zero, size);
        _bg.CameraPos = _camera.Position;
    }

    // --- UI -----------------------------------------------------------------------------

    private void BuildUi()
    {
        var layer = new CanvasLayer { Layer = 10 };
        AddChild(layer);
        var root = new Control();
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);

        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.25f), MouseFilter = Control.MouseFilterEnum.Ignore };
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(shade);
        root.AddChild(new Vignette());

        var left = new VBoxContainer();
        left.Position = new Vector2(70, 60);
        left.AddThemeConstantOverride("separation", 10);
        root.AddChild(left);

        var title = new Label { Text = "SPIDER BROS" };
        title.LabelSettings = new LabelSettings { FontSize = 76, OutlineSize = 12, OutlineColor = new Color(0.25f, 0.02f, 0.02f), FontColor = new Color(0.86f, 0.83f, 0.76f), ShadowColor = new Color(0, 0, 0, 0.8f), ShadowOffset = new Vector2(4, 4), ShadowSize = 6 };
        left.AddChild(title);
        var tag = new Label { Text = "Eight legs. Two brothers. One war beneath the grass." };
        tag.LabelSettings = new LabelSettings { FontSize = 20, OutlineSize = 5, OutlineColor = Colors.Black, FontColor = new Color(0.62f, 0.62f, 0.64f) };
        left.AddChild(tag);
        left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        AddMenuButton(left, "Story", () => OpenSetup(GameMode.Story)).GrabFocus();
        AddMenuButton(left, "Waves", () => OpenSetup(GameMode.Waves));
        AddMenuButton(left, "Versus", () => OpenSetup(GameMode.Versus));
        AddMenuButton(left, "Parkour", () => OpenSetup(GameMode.Parkour));
        AddMenuButton(left, "Join online game", () => ShowPanel(_joinPanel));
        AddMenuButton(left, "Controls", () => ShowPanel(_controlsPanel));
        AddMenuButton(left, "Quit", () => GetTree().Quit());

        _setupPanel = MakePanel(root, out _setup);
        _setupTitle = AddText(_setup, "", 34);
        _setupBlurb = AddText(_setup, "", 18);
        _setupBlurb.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _setupBlurb.CustomMinimumSize = new Vector2(440, 0);
        _playersRow = AddOption(_setup, "Players", out _players, "1 player", "2 players (same screen)");
        AddOption(_setup, "Level", out _level);
        _botsRow = AddOption(_setup, "CPU spiders", out _bots, "0", "1", "2", "3");
        _teamsRow = AddOption(_setup, "Teams", out _teams, "Every spider for itself", "People vs CPU", "2 vs 2");
        _roundsRow = AddOption(_setup, "Rounds to win", out _rounds, "3", "5", "7");
        _modsRow = AddOption(_setup, "Modifiers", out _mods, "None", "Fair Weapons", "One Shot", "Invading AI", "All three");
        _bots.Selected = 1;
        _rounds.Selected = 1;
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        _setup.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        _setup.AddChild(buttons);
        AddMenuButton(buttons, "Play", PlayLocal);
        AddMenuButton(buttons, "Host online", HostOnline);

        _joinPanel = MakePanel(root, out var join);
        AddText(join, "Join online game", 34);
        AddText(join, "Enter the host's address (shown on their screen). Same network, port " + NetConfig.DefaultPort + ".", 18)
            .AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _address = new LineEdit { Text = GameManager.Instance.JoinAddress, CustomMinimumSize = new Vector2(300, 44) };
        _address.AddThemeFontSizeOverride("font_size", 22);
        join.AddChild(_address);
        AddMenuButton(join, "Join", () => GameManager.Instance.StartJoin(_address.Text.Trim()));

        _controlsPanel = MakePanel(root, out var controls);
        AddText(controls, "Controls", 34);
        AddText(controls,
            "Keyboard + mouse\n" +
            "  A / D  move     W / S  climb, reel silk in/out\n" +
            "  Space  jump     Mouse  aim\n" +
            "  Left click  weapon     Right click  web (hold to swing)\n" +
            "  Q / middle click  throw weapon (hold empty-handed to call it back)\n\n" +
            "Gamepad\n" +
            "  Left stick  move     A  jump     Right stick  aim\n" +
            "  RT / RB  weapon     LT / LB  web     Y  throw / recall\n\n" +
            "Player 2 without a gamepad\n" +
            "  Arrows  move + aim     Enter  jump\n" +
            "  Right Shift  weapon     Right Ctrl  web     /  throw / recall\n\n" +
            "Tips: spiders stick to walls and ceilings. Land on bugs to squash them.\n" +
            "The shotgun kicks hard: aim down and fire to rocket-jump. Blades bat shots back.\n" +
            "Explosions spare nobody, yourself included.", 18);

        ShowPanel(null);
    }

    private static Button AddMenuButton(Container parent, string text, Action onPressed)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(260, 46), Alignment = HorizontalAlignment.Left };
        b.AddThemeFontSizeOverride("font_size", 24);
        b.Pressed += onPressed;
        parent.AddChild(b);
        return b;
    }

    private static Label AddText(Container parent, string text, int size)
    {
        var l = new Label { Text = text };
        l.LabelSettings = new LabelSettings { FontSize = size, OutlineSize = Mathf.Max(3, size / 7), OutlineColor = Colors.Black };
        parent.AddChild(l);
        return l;
    }

    private static Control AddOption(Container parent, string label, out OptionButton option, params string[] items)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        var l = AddText(row, label, 20);
        l.CustomMinimumSize = new Vector2(170, 0);
        option = new OptionButton { CustomMinimumSize = new Vector2(280, 40) };
        option.AddThemeFontSizeOverride("font_size", 18);
        foreach (var it in items) option.AddItem(it);
        row.AddChild(option);
        parent.AddChild(row);
        return row;
    }

    private static Control MakePanel(Control root, out VBoxContainer content)
    {
        var panel = new PanelContainer();
        var style = new StyleBoxFlat { BgColor = new Color(0.02f, 0.02f, 0.03f, 0.88f), BorderColor = new Color(0.35f, 0.38f, 0.42f, 0.35f), BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1, ContentMarginLeft = 28, ContentMarginRight = 28, ContentMarginTop = 22, ContentMarginBottom = 22 };
        style.SetCornerRadiusAll(12);
        panel.AddThemeStyleboxOverride("panel", style);
        panel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        panel.GrowHorizontal = Control.GrowDirection.Begin;
        panel.Position = new Vector2(-60, 110);
        content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 12);
        panel.AddChild(content);
        root.AddChild(panel);
        return panel;
    }

    private void ShowPanel(Control? which)
    {
        foreach (var p in new[] { _setupPanel, _joinPanel, _controlsPanel }) p.Visible = p == which;
    }

    private void OpenSetup(GameMode mode)
    {
        _mode = mode;
        _setupTitle.Text = mode.ToString();
        _setupBlurb.Text = mode switch
        {
            GameMode.Story => "Take back Princess Lacewing from Baron Vespa's hive. Solo or co-op, with lives and checkpoints.",
            GameMode.Waves => "Hold out against endless waves of bugs with 3 shared lives. Every 5 waves: pick a perk and move to a new arena.",
            GameMode.Versus => "Spider vs spider. Team up with friends, or take on the CPU.",
            GameMode.Parkour => "No bugs, just you and the clock. Climb, swing, and don't touch the spikes.",
            _ => "",
        };
        _level.Clear();
        foreach (var def in Levels.For(mode)) _level.AddItem(def.Title);
        _botsRow.Visible = _teamsRow.Visible = _roundsRow.Visible = _modsRow.Visible = mode == GameMode.Versus;
        ShowPanel(_setupPanel);
    }

    private MatchConfig BuildConfig(int humans)
    {
        var cfg = new MatchConfig
        {
            Mode = _mode,
            Humans = humans,
            LevelIndex = Mathf.Max(0, _level.Selected),
            Seed = (uint)(Time.GetTicksUsec() & 0xFFFFFF),
        };
        if (_mode == GameMode.Versus)
        {
            cfg.Bots = Mathf.Max(_bots.Selected, humans == 1 ? 1 : 0);
            cfg.Bots = Math.Min(cfg.Bots, 4 - humans);
            cfg.RoundsToWin = 3 + _rounds.Selected * 2;
            cfg.Modifiers = _mods.Selected switch
            {
                1 => VersusModifier.FairWeapons,
                2 => VersusModifier.OneShot,
                3 => VersusModifier.InvadingAI,
                4 => VersusModifier.FairWeapons | VersusModifier.OneShot | VersusModifier.InvadingAI,
                _ => VersusModifier.None,
            };
            int n = cfg.SpiderCount;
            cfg.Teams = _teams.Selected switch
            {
                1 => Enumerable.Range(0, 4).Select(i => (byte)(i < humans ? 0 : 1)).ToArray(),
                2 => new byte[] { 0, 1, 0, 1 },
                _ => new byte[] { 0, 1, 2, 3 },
            };
            if (n == 2 && _teams.Selected == 2) cfg.Teams = new byte[] { 0, 1, 0, 1 };
        }
        return cfg;
    }

    private void PlayLocal() => GameManager.Instance.StartLocal(BuildConfig(_players.Selected + 1));
    private void HostOnline() => GameManager.Instance.StartHost(BuildConfig(2));

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape }) ShowPanel(null);
    }
}
