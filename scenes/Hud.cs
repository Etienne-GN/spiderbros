using Godot;
using SpiderCore;

namespace SpiderBros;

// Screen-space text: mode status, per-player weapon, big center banners, story cards.
public partial class Hud : Control
{
    private Label _status = null!, _players = null!, _banner = null!, _sub = null!, _card = null!, _hint = null!;
    private PanelContainer _cardPanel = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        _status = MakeLabel(22, HorizontalAlignment.Left);
        _status.Position = new Vector2(20, 14);

        _players = MakeLabel(18, HorizontalAlignment.Right);
        _players.AnchorLeft = _players.AnchorRight = 1f;
        _players.OffsetLeft = _players.OffsetRight = -20;
        _players.OffsetTop = 14;
        _players.GrowHorizontal = GrowDirection.Begin;

        _banner = MakeLabel(64, HorizontalAlignment.Center);
        Stretch(_banner, 0.42f);

        _sub = MakeLabel(26, HorizontalAlignment.Center);
        Stretch(_sub, 0.52f);

        // Story cards: a dark panel centered near the top, clear of the action below.
        var cardArea = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        cardArea.AnchorLeft = 0; cardArea.AnchorRight = 1; cardArea.AnchorTop = 0; cardArea.AnchorBottom = 0;
        cardArea.OffsetTop = 92; cardArea.OffsetBottom = 200;
        AddChild(cardArea);
        _cardPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat { BgColor = new Color(0.01f, 0.01f, 0.02f, 0.8f), BorderColor = new Color(0.35f, 0.38f, 0.42f, 0.4f), BorderWidthTop = 1, BorderWidthBottom = 1, ContentMarginLeft = 28, ContentMarginRight = 28, ContentMarginTop = 16, ContentMarginBottom = 16 };
        style.SetCornerRadiusAll(10);
        _cardPanel.AddThemeStyleboxOverride("panel", style);
        cardArea.AddChild(_cardPanel);
        _card = MakeLabel(24, HorizontalAlignment.Center, parent: _cardPanel);
        _card.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _card.CustomMinimumSize = new Vector2(820, 0);

        _hint = MakeLabel(16, HorizontalAlignment.Center);
        Stretch(_hint, 1f);
        _hint.OffsetTop = -36;
        _hint.Modulate = new Color(1, 1, 1, 0.75f);

        _picker = new PerkPicker();
        AddChild(_picker);
    }

    private PerkPicker _picker = null!;

    // Full-width label at a vertical fraction of the screen, text centered.
    private static void Stretch(Label l, float y)
    {
        l.AnchorLeft = 0; l.AnchorRight = 1;
        l.AnchorTop = l.AnchorBottom = y;
        l.OffsetLeft = l.OffsetRight = 0;
        l.GrowVertical = GrowDirection.Begin;
    }

    private Label MakeLabel(int size, HorizontalAlignment align, Control? parent = null)
    {
        var l = new Label
        {
            HorizontalAlignment = align,
            MouseFilter = MouseFilterEnum.Ignore,
            LabelSettings = new LabelSettings { FontSize = size, OutlineSize = Mathf.Max(4, size / 6), OutlineColor = new Color(0, 0, 0, 0.9f), FontColor = new Color(0.86f, 0.85f, 0.82f) },
        };
        (parent ?? this).AddChild(l);
        return l;
    }

    public void SetBanner(string text, string sub = "", Color? color = null)
    {
        _banner.Text = text;
        _sub.Text = sub;
        _banner.LabelSettings.FontColor = color ?? new Color(0.88f, 0.86f, 0.82f);
    }

    public void SetCard(string text) { _card.Text = text; _cardPanel.Visible = text.Length > 0; }
    public void SetHint(string text) => _hint.Text = text;

    public void UpdateFrom(Sim sim)
    {
        _picker.Sim = sim;
        string status = sim.Mode switch
        {
            GameMode.Story => $"{sim.Def.Title}\nLives {sim.Lives}    Score {sim.Score}",
            GameMode.Waves => $"{sim.Def.Title}  -  Wave {sim.Wave}    Bugs left {sim.Enemies.Count(e => !e.Friendly)}\nLives {sim.Lives}/{sim.MaxLives}    Score {sim.Score}",
            GameMode.Versus => VersusLine(sim),
            GameMode.Parkour => $"{sim.Def.Title}\n{FormatTime(sim.ParkourTicks)}",
            _ => "",
        };
        _status.Text = status;

        var lines = new List<string>();
        foreach (var s in sim.Spiders)
        {
            string who = s.IsBot ? $"CPU {s.Index + 1}" : WorldView.PlayerNames[s.Index];
            string weapon = s.Weapon switch
            {
                WeaponKind.Blaster => $"Blaster {s.Ammo}",
                WeaponKind.Shotgun => $"Shotgun {s.Ammo}",
                WeaponKind.Saber => "Laser saber",
                _ => "unarmed",
            };
            if (!s.Alive) weapon = "down";
            if (s.Shield && s.Alive) weapon += "  [shield]";
            if (sim.Mode == GameMode.Versus) weapon += $"  ({s.Kills} KO)";
            int perks = System.Numerics.BitOperations.PopCount(s.Perks);
            if (perks > 0) weapon += $"  +{perks} perk{(perks > 1 ? "s" : "")}";
            lines.Add($"{who}: {weapon}");
        }
        _players.Text = string.Join("\n", lines);
    }

    private static string VersusLine(Sim sim)
    {
        var parts = new List<string>();
        var teams = sim.Spiders.Select(s => s.Team).Distinct().OrderBy(t => t);
        foreach (int t in teams) parts.Add($"{TeamName(t)} {sim.TeamScores[t]}");
        return $"{string.Join("  -  ", parts)}\nFirst to {sim.Config.RoundsToWin}";
    }

    public static string TeamName(int team) => team switch { 0 => "Red", 1 => "Blue", 2 => "Green", _ => "Yellow" };

    public static string FormatTime(int ticks)
    {
        int cs = ticks * 100 / 60;
        return $"{cs / 6000}:{cs / 100 % 60:00}.{cs % 100:00}";
    }
}
