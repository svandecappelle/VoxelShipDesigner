namespace ShipDesign.Core.Procedural;

public enum WingStyle
{
    None,
    Swept,
    Delta,
    TwinFin,

    /// <summary>
    /// Four arms in an X, two rising outboard and two falling. Unlike every other style here the
    /// wings are not a horizontal plane, which is the whole point: the silhouette from ahead is a
    /// cross rather than a line, and that is what reads as a snubfighter rather than an aircraft.
    /// </summary>
    Cross,

    /// <summary>
    /// Two flat plates standing on edge, one either side, carried out on short struts.
    ///
    /// Every other style here builds a surface the ship flies on, lying in or near the horizontal.
    /// This one is a wall: the plates are vertical, they face fore and aft rather than up, and they
    /// are held clear of the hull rather than growing out of it. That is a TIE fighter, and it was
    /// not reachable from any combination of the others -- a fin rises out of the deck and a wing
    /// with sixty degrees of dihedral is still a tilted wing, not a panel standing beside the ship.
    /// </summary>
    Panel,
}
