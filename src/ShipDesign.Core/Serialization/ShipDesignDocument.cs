using ShipDesign.Core.Procedural;

namespace ShipDesign.Core.Serialization;

/// <summary>
/// What a saved design file contains.
///
/// The parameters are wrapped rather than written at the top level so the file has somewhere to
/// carry its own version and provenance. A bare dump of <see cref="ShipParameters"/> would be
/// smaller and would leave a reader with no way to tell a design file from any other JSON, and no
/// way to change the format later without guessing at what it was reading.
/// </summary>
public sealed class ShipDesignDocument
{
    /// <summary>
    /// Marks the file as ours. Checked on load, because opening the wrong JSON and getting a ship
    /// built entirely from defaults is far more confusing than being told the file is not a design.
    ///
    /// Deliberately left null rather than defaulted: a default here would be filled in for any JSON
    /// that simply does not have the property, and the check would then pass for every object on
    /// disk. The writer sets it explicitly instead.
    /// </summary>
    public string? Format { get; set; }

    /// <summary>Bumped only for a change a reader cannot absorb on its own. Adding a parameter is
    /// not one: a file written before it existed simply leaves it at its default, and a file written
    /// after it is dropped by an older reader that has never heard of it.
    ///
    /// A hand-edited ship is the first change that does not fit that rule. An older reader drops the
    /// edit layer exactly as it drops any unknown property, and what it then builds is a different
    /// ship from the one that was saved -- not a slightly plainer one, a wrong one, and silently so.
    /// Hence <see cref="VersionFor"/>: the version says what a reader must understand to reproduce
    /// this particular file, so a design carrying no sculpt is still written as version 1 and still
    /// opens without a word anywhere.
    ///
    /// Defaulted to the parameters-only version rather than the current one: a file with no version
    /// at all predates the field, and reading it as the newest would claim it carries things it
    /// cannot.</summary>
    public int Version { get; set; } = ParametersOnlyVersion;

    /// <summary>The ship's name at the time it was saved, kept so a file is recognisable in a folder
    /// listing rather than only after being opened.</summary>
    public string? Designation { get; set; }

    /// <summary>When it was saved, in ISO 8601. Purely informational.</summary>
    public string? Saved { get; set; }

    public ShipParameters Parameters { get; set; } = new();

    public const string CurrentFormat = "shipdesign.design";

    /// <summary>Highest version this build writes, and the highest it can promise to reproduce.</summary>
    public const int CurrentVersion = 2;

    /// <summary>A design that is nothing but parameters. Every reader that has ever existed can
    /// rebuild one of these, so nothing that does not need a newer reader is written above it.</summary>
    public const int ParametersOnlyVersion = 1;

    /// <summary>The lowest version that can reproduce these parameters exactly.</summary>
    public static int VersionFor(ShipParameters parameters) =>
        parameters.Edits is { IsEmpty: false } || parameters.Imported is { IsEmpty: false }
            ? 2
            : ParametersOnlyVersion;
}
