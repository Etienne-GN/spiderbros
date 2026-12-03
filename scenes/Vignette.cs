using Godot;

namespace SpiderBros;

// Full-screen radial darkening toward the edges, for a heavier, moodier frame.
public partial class Vignette : TextureRect
{
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        StretchMode = StretchModeEnum.Scale;
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0, 0, 0, 0));
        gradient.SetOffset(0, 0.45f);
        gradient.SetColor(1, new Color(0, 0, 0, 0.78f));
        gradient.SetOffset(1, 1.0f);
        Texture = new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1.05f, 1.05f),
            Width = 256,
            Height = 256,
        };
    }
}
