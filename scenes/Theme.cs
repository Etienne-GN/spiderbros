using Godot;

namespace SpiderBros;

// Dark ambiance, vibrant color: deep saturated night skies, colored fog, strong colored rim
// light on terrain and bioluminescent growths. Dark values everywhere except the light
// sources, so the mood stays heavy while the palette stays alive.
public sealed record LevelTheme(
    Color SkyTop, Color SkyBottom, Color Fog,
    Color FarSilhouette, Color NearSilhouette,
    Color Soil, Color SoilDeep, Color Rim, Color Moss,
    Color Thorn, Color Branch, Color Mote,
    Color Glow, Color Glow2)
{
    public static LevelTheme For(string levelName) => levelName switch
    {
        "Story2" => Log,
        "Story3" or "Arena3" => Hive,
        "Arena2" or "Parkour2" => Roots,
        _ => Garden,
    };

    // Moonlit garden: deep teal and cyan, with magenta thorns and glowing fungi.
    public static readonly LevelTheme Garden = new(
        SkyTop: new(0.010f, 0.020f, 0.070f), SkyBottom: new(0.030f, 0.170f, 0.240f), Fog: new(0.15f, 0.65f, 0.70f, 0.10f),
        FarSilhouette: new(0.020f, 0.090f, 0.130f), NearSilhouette: new(0.008f, 0.035f, 0.055f),
        Soil: new(0.050f, 0.060f, 0.085f), SoilDeep: new(0.018f, 0.022f, 0.035f), Rim: new(0.30f, 0.95f, 0.95f), Moss: new(0.05f, 0.32f, 0.30f),
        Thorn: new(0.70f, 0.18f, 0.50f), Branch: new(0.16f, 0.09f, 0.13f), Mote: new(0.45f, 1.00f, 0.85f),
        Glow: new(0.30f, 1.00f, 0.80f), Glow2: new(1.00f, 0.30f, 0.75f));

    // Inside the log: black and ember red, glowing orange rot.
    public static readonly LevelTheme Log = new(
        SkyTop: new(0.020f, 0.005f, 0.005f), SkyBottom: new(0.190f, 0.045f, 0.020f), Fog: new(0.90f, 0.30f, 0.08f, 0.08f),
        FarSilhouette: new(0.090f, 0.025f, 0.012f), NearSilhouette: new(0.035f, 0.010f, 0.006f),
        Soil: new(0.085f, 0.040f, 0.030f), SoilDeep: new(0.030f, 0.014f, 0.012f), Rim: new(1.00f, 0.45f, 0.15f), Moss: new(0.35f, 0.14f, 0.04f),
        Thorn: new(0.80f, 0.30f, 0.10f), Branch: new(0.20f, 0.08f, 0.05f), Mote: new(1.00f, 0.55f, 0.15f),
        Glow: new(1.00f, 0.50f, 0.10f), Glow2: new(1.00f, 0.20f, 0.10f));

    // The Hive: molten amber light, black wax.
    public static readonly LevelTheme Hive = new(
        SkyTop: new(0.040f, 0.012f, 0.000f), SkyBottom: new(0.400f, 0.150f, 0.000f), Fog: new(1.00f, 0.55f, 0.05f, 0.09f),
        FarSilhouette: new(0.180f, 0.065f, 0.000f), NearSilhouette: new(0.070f, 0.025f, 0.000f),
        Soil: new(0.110f, 0.055f, 0.012f), SoilDeep: new(0.040f, 0.018f, 0.004f), Rim: new(1.00f, 0.72f, 0.12f), Moss: new(0.45f, 0.25f, 0.02f),
        Thorn: new(0.90f, 0.45f, 0.05f), Branch: new(0.22f, 0.10f, 0.02f), Mote: new(1.00f, 0.80f, 0.25f),
        Glow: new(1.00f, 0.80f, 0.20f), Glow2: new(1.00f, 0.45f, 0.05f));

    // Tangled roots: violet night, electric purple light.
    public static readonly LevelTheme Roots = new(
        SkyTop: new(0.020f, 0.000f, 0.060f), SkyBottom: new(0.190f, 0.040f, 0.300f), Fog: new(0.70f, 0.30f, 1.00f, 0.09f),
        FarSilhouette: new(0.080f, 0.020f, 0.140f), NearSilhouette: new(0.030f, 0.008f, 0.055f),
        Soil: new(0.065f, 0.045f, 0.090f), SoilDeep: new(0.022f, 0.014f, 0.035f), Rim: new(0.85f, 0.45f, 1.00f), Moss: new(0.25f, 0.10f, 0.35f),
        Thorn: new(0.40f, 0.80f, 1.00f), Branch: new(0.14f, 0.07f, 0.16f), Mote: new(0.80f, 0.55f, 1.00f),
        Glow: new(0.85f, 0.35f, 1.00f), Glow2: new(0.35f, 0.85f, 1.00f));
}
