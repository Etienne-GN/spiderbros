using Godot;
using SpiderCore;

namespace SpiderBros;

// The card pick between levels in Waves: one row of cards per spider, each player moves
// their own highlight (left/right) and takes a card with jump or weapon.
public partial class PerkPicker : Control
{
    public Sim? Sim { get; set; }

    private const float CardW = 250, CardH = 112, Gap = 18, RowGap = 26;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Visible = Sim?.Phase == Phase.PerkChoice;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        if (Sim is not { Phase: Phase.PerkChoice } sim) return;
        var font = ThemeDB.FallbackFont;
        Vector2 size = Size;
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0, 0.6f));

        int rows = sim.Spiders.Count;
        float totalH = rows * (CardH + 30) + (rows - 1) * RowGap;
        float y = Mathf.Max(90, (size.Y - totalH) / 2);
        float t = (float)Time.GetTicksMsec() / 1000f;

        string title = $"LEVEL {Math.Max(1, sim.Wave / Sim.WavesPerLevel)} CLEARED - CHOOSE A PERK";
        DrawString(font, new Vector2(0, y - 40), title, HorizontalAlignment.Center, size.X, 34, new Color(0.9f, 0.88f, 0.82f));

        foreach (var s in sim.Spiders)
        {
            Color pc = WorldView.PlayerColor(s.Index);
            string who = s.IsBot ? $"CPU {s.Index + 1}" : WorldView.PlayerNames[s.Index];
            int n = s.Offer.Count;
            float rowW = n * CardW + (n - 1) * Gap;
            float x0 = (size.X - rowW) / 2;
            DrawString(font, new Vector2(x0, y + 18), who + (s.Picked ? "  -  ready" : ""), HorizontalAlignment.Left, -1, 20, pc);

            for (int i = 0; i < n; i++)
            {
                var info = Perks.Info(s.Offer[i]);
                var r = new Rect2(x0 + i * (CardW + Gap), y + 28, CardW, CardH);
                bool sel = i == s.Cursor;
                bool dim = s.Picked && !sel;
                float lift = sel && !s.Picked ? -4 - Mathf.Sin(t * 4f) * 2f : 0;
                r.Position += new Vector2(0, lift);

                DrawRect(r, new Color(0.05f, 0.05f, 0.07f, dim ? 0.5f : 0.95f));
                if (sel) DrawRect(r.Grow(3), pc with { A = 0.25f }, false, 6f);
                DrawRect(r, sel ? pc : new Color(0.3f, 0.32f, 0.36f), false, sel ? 2.5f : 1f);
                var text = dim ? new Color(0.5f, 0.5f, 0.5f) : new Color(0.92f, 0.9f, 0.85f);
                int nameSize = 20;
                while (nameSize > 13 && font.GetStringSize(info.Name, HorizontalAlignment.Left, -1, nameSize).X > CardW - 24) nameSize--;
                DrawString(font, r.Position + new Vector2(12, 30), info.Name, HorizontalAlignment.Left, CardW - 24, nameSize, sel ? pc.Lightened(0.35f) : text);
                DrawMultilineString(font, r.Position + new Vector2(12, 56), info.Description, HorizontalAlignment.Left, CardW - 24, 15, 3, text with { A = 0.85f });
            }
            y += CardH + 30 + RowGap;
        }

        string hint = "Left / right: browse    Jump or weapon: take the card";
        DrawString(font, new Vector2(0, size.Y - 30), hint, HorizontalAlignment.Center, size.X, 16, new Color(1, 1, 1, 0.7f));
    }
}
