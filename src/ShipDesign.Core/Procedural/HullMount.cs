namespace ShipDesign.Core.Procedural;

/// <summary>
/// Which hull the nacelle pylons spring from.
///
/// On a composite ship this is what separates a plausible Starfleet layout from a wrong one: the
/// pylons belong on the engineering hull, well aft and below, not on the saucer. Defaulting to the
/// widest hull -- which is what the generator did before there was a choice -- puts them on the
/// saucer's rim, where they read as ordinary wing pods.
/// </summary>
/// <summary>
/// Which hull a side-mounted structure springs from. Named for the question rather than for the
/// first thing that asked it: wings need exactly this choice too, and on a composite ship the
/// answer matters more for them than for the pods -- a bird of prey's wings grow from the after
/// body, and springing them from the primary hull instead attaches them to a command head the size
/// of a lifeboat.
///
/// Only the type is renamed. Saved designs record property names and enum member names, neither of
/// which moves, so every existing file still reads.
/// </summary>
public enum HullMount
{
    /// <summary>Whichever hull reaches furthest outboard at that slice.</summary>
    Widest,

    /// <summary>The forward or centreline hull.</summary>
    Primary,

    /// <summary>The aft or outboard hull -- the engineering hull on a composite ship.</summary>
    Secondary,
}
