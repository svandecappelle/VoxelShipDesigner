namespace ShipDesign.Core.Procedural;

public enum CockpitStyle
{
    Bubble,
    FlatCanopy,

    /// <summary>
    /// A cockpit carried out on a boom from one flank, rather than set into the hull's nose.
    ///
    /// The first thing in this generator that is not the same on both sides. Everything else is
    /// written once and mirrored, which is the right default -- a ship with one wing is a mistake,
    /// not a design -- but it makes a whole family of hulls unreachable, and the most famous
    /// freighter in the genre is one of them. Built on the starboard side by convention, so a design
    /// is reproducible rather than depending on which side the code happened to pick.
    /// </summary>
    SidePod,

    None
}
