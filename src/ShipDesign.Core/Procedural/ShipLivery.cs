namespace ShipDesign.Core.Procedural;

/// <summary>
/// A complete paint scheme: the four colours the ship is built from, under one name.
///
/// The counterpart to <see cref="ShipSilhouette"/>, and deliberately separate from it. A silhouette
/// does not repaint the ship -- the livery belongs to the user, and a preset that reshaped a hull
/// *and* recoloured it would be a reset button wearing a different label. That leaves the reverse
/// gap: picking the four colours of a Klingon ship one swatch at a time, from a palette that was
/// mostly greys and blues, with nothing to say which four go together.
/// </summary>
public sealed record ShipLivery(
    string Name,
    string Summary,
    ShipColor Hull,
    ShipColor Accent,
    ShipColor EngineGlow,
    ShipColor CockpitTint)
{
    /// <summary>Applies the four colours and nothing else. The mirror of
    /// <see cref="ShipSilhouette.ApplyTo"/>, which touches everything *but* these four.</summary>
    public void ApplyTo(ShipParameters target)
    {
        target.HullColor = Hull;
        target.AccentColor = Accent;
        target.EngineGlowColor = EngineGlow;
        target.CockpitTintColor = CockpitTint;
    }

    private static ShipLivery Of(string name, string summary, uint hull, uint accent, uint glow, uint cockpit) =>
        new(name, summary, Rgb(hull), Rgb(accent), Rgb(glow), Rgb(cockpit));

    private static ShipColor Rgb(uint packed) =>
        ShipColor.FromBytes((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);

    public static IReadOnlyList<ShipLivery> All { get; } = new[]
    {
        Of("Flotte", "Coque presque blanche, marquages bleus, tuyères cyan : le style de référence",
            0xD2D9DE, 0x2F66AD, 0x62D0FA, 0x22303D),

        Of("Borg", "Blindage vert-de-gris très sombre, points lumineux verts",
            0x3C423A, 0x232823, 0x7CFF7A, 0x141810),

        Of("Klingon", "Vert militaire et rouille, feux orange",
            0x6E7A63, 0x8A3A2E, 0xE8613C, 0x1A2018),

        Of("Romulien", "Vert-de-gris pâle, marquages vert profond, propulsion émeraude",
            0x8A9686, 0x2E7D5B, 0x6EE8A8, 0x16241C),

        Of("Impérial", "Gris clair uniforme, panneaux ardoise, moteurs bleus",
            0xB9BEC2, 0x5A6068, 0x4FA8E8, 0x1A1E22),

        Of("Rebelle", "Coque sable délavée, bandes rouges, réacteurs orange",
            0xC9BFA8, 0xA8402E, 0xF0913C, 0x2A2018),

        Of("Corsaire", "Gris violacé sombre, marquages pourpres",
            0x4A4550, 0x8E4FC0, 0xC77BF5, 0x1A1420),

        Of("Minier", "Ocre et brun, feux ambrés : une coque de travail",
            0xA8845A, 0x6B4A2A, 0xF5C542, 0x2A2218),

        Of("Furtif", "Presque noir, sans contraste, lueur bleue étouffée",
            0x2A2E33, 0x1A1D21, 0x3A6E8A, 0x101214),

        Of("Secours", "Blanc, croix rouge, éclairage chaud",
            0xEDEFF0, 0xC8362E, 0xF5EAC0, 0x26303A),
    };
}

/// <summary>
/// The swatches offered for each of the four colours.
///
/// One list used to serve all four, which meant three quarters of it was noise wherever it was
/// shown: near-black is a canopy tint and never a hull, a vivid cyan is an exhaust and never
/// plating, and neither list had a green or a red in it at all. Splitting them costs nothing and
/// makes every swatch on screen a plausible answer to the question above it.
/// </summary>
public static class ShipPalette
{
    private static ShipColor Rgb(uint packed) =>
        ShipColor.FromBytes((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);

    private static IReadOnlyList<ShipColor> From(params uint[] packed) =>
        packed.Select(Rgb).ToArray();

    /// <summary>Plating: what a hull is actually painted. Desaturated, and spanning white to
    /// near-black, because the hull is most of the ship's area and a saturated one reads as a toy.</summary>
    public static IReadOnlyList<ShipColor> Hull { get; } = From(
        0xF0F2F3, 0xD2D9DE, 0xB9BEC2, 0x9BA6AE,
        0x6E7B86, 0x4A5560, 0x2E353D, 0x1C2126,
        0xC9BFA8, 0xA8845A, 0x8A7A5C, 0x5C5344,
        0x8A9686, 0x6E7A63, 0x3C423A, 0x2A2E33,
        0x7C8494, 0x4A4550, 0x6B4A3A, 0x8A4A42);

    /// <summary>Markings: saturated enough to read as a deliberate stripe against the plating,
    /// dark enough not to glow.</summary>
    public static IReadOnlyList<ShipColor> Accent { get; } = From(
        0x2F66AD, 0x1B4174, 0x2B7FB8, 0x2E7D5B,
        0x3F8F4A, 0x6B8F2E, 0xB89A2E, 0xE8A03C,
        0xC8632E, 0xA8402E, 0x8A2E3C, 0xB03A6E,
        0x8E4FC0, 0x5A4FB0, 0x2E8A8A, 0x5A6068,
        0x232823, 0x6B4A2A, 0x8A3A2E, 0xD0D6DA);

    /// <summary>Exhausts and lit ports. These are real emitters in the path tracer, so the list is
    /// deliberately bright and saturated: a dark one does not read as a lamp, it reads as a
    /// smudge.</summary>
    public static IReadOnlyList<ShipColor> EngineGlow { get; } = From(
        0x62D0FA, 0x2B9ED6, 0x4FA8E8, 0x7AC8FF,
        0x7CFF7A, 0x6EE8A8, 0xA8F53C, 0xF5F0A0,
        0xF5C542, 0xE89A3C, 0xF0913C, 0xE8613C,
        0xFA5A4A, 0xF54A8A, 0xC77BF5, 0x9A7AFF,
        0x3A6E8A, 0xFFFFFF, 0xFFE8C0, 0x8AFFF0);

    /// <summary>Canopy glass. Near-black with a tint, because glass reads as glass by being darker
    /// than everything around it -- a pale canopy is a hole in the hull.</summary>
    public static IReadOnlyList<ShipColor> CockpitTint { get; } = From(
        0x22303D, 0x1A1E22, 0x101214, 0x2A2018,
        0x16241C, 0x1A2018, 0x1A1420, 0x26303A,
        0x2E2A24, 0x14180F, 0x203040, 0x30242A);
}
