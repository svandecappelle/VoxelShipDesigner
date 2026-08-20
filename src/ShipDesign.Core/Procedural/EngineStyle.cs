namespace ShipDesign.Core.Procedural;

public enum EngineStyle
{
    Standard,
    Ring,

    /// <summary>
    /// One wide slot across the whole stern instead of a row of separate bells.
    ///
    /// Not a cosmetic variant of the others: a bank has no count. Round nozzles read as engines
    /// because you can see there are several of them; a bank reads as one because it spans the
    /// hull, and giving it a number would be describing something that is not there.
    /// </summary>
    Bank
}
