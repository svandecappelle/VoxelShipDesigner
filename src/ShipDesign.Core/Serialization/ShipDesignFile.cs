using System.Text.Json;
using System.Text.Json.Serialization;
using ShipDesign.Core.Procedural;

namespace ShipDesign.Core.Serialization;

/// <summary>
/// Reads and writes design files.
///
/// A design is the parameters, not the ship: a couple of kilobytes of JSON rather than the megabytes
/// of geometry they produce. Everything downstream is deterministic from them and the seed, so the
/// file that rebuilds a ship exactly is also the file a person can read, diff and edit by hand --
/// which a saved mesh could never be.
/// </summary>
public static class ShipDesignFile
{
    /// <summary>The extension the file dialogs offer. Doubled up so the file still announces itself
    /// as JSON to editors and tools that key off the last suffix.</summary>
    public const string Extension = ".ship.json";

    public const string DialogFilter = "Design ShipDesign (*.ship.json)|*.ship.json|JSON (*.json)|*.json";

    public sealed record LoadResult(ShipDesignDocument Document, IReadOnlyList<string> Warnings)
    {
        public ShipParameters Parameters => Document.Parameters;
    }

    public static string ToJson(ShipParameters parameters, string? designation = null)
    {
        var document = new ShipDesignDocument
        {
            Format = ShipDesignDocument.CurrentFormat,
            Version = ShipDesignDocument.VersionFor(parameters),
            Designation = designation,
            Saved = DateTime.UtcNow.ToString("O"),

            // Snapshotted, so a save started while the user keeps dragging a slider writes one
            // coherent ship rather than half of one setting and half of the next.
            Parameters = parameters.Clone(),
        };

        return JsonSerializer.Serialize(document, Options(new List<string>()));
    }

    public static void Save(ShipParameters parameters, string path, string? designation = null)
    {
        // Written whole and then moved into place. A save interrupted halfway -- a full disk, a
        // crash -- would otherwise leave a truncated file where a good one used to be, and the
        // design it replaced is not recoverable from anywhere else.
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, ToJson(parameters, designation));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Reads a design. Throws only when the file is not a design at all; anything it can make sense
    /// of is loaded, with what it had to change reported in the warnings.
    /// </summary>
    public static LoadResult FromJson(string json)
    {
        var warnings = new List<string>();

        var document = JsonSerializer.Deserialize<ShipDesignDocument>(json, Options(warnings))
            ?? throw new InvalidDataException("Le fichier est vide.");

        if (document.Format != ShipDesignDocument.CurrentFormat)
            throw new InvalidDataException(document.Format is null
                ? "Ce fichier n'est pas un design ShipDesign."
                : $"Ce fichier n'est pas un design ShipDesign (format « {document.Format} »).");

        // A newer file is read rather than refused: unknown properties were already dropped by the
        // deserialiser, so what remains is a valid design missing whatever this version cannot
        // express. Saying so is better than either failing or pretending nothing was lost.
        if (document.Version > ShipDesignDocument.CurrentVersion)
            warnings.Add(
                $"Fichier en version {document.Version}, cette application lit la version " +
                $"{ShipDesignDocument.CurrentVersion} : les réglages plus récents ont été ignorés.");

        document.Parameters ??= new ShipParameters();

        foreach (var adjustment in ShipParameterLimits.Clamp(document.Parameters))
            warnings.Add($"Valeur hors limites, ramenée dans la plage : {adjustment}.");

        return new LoadResult(document, warnings);
    }

    public static LoadResult Load(string path) => FromJson(File.ReadAllText(path));

    /// <summary>
    /// The serializer settings, built per call because the converters collect warnings into a list
    /// belonging to that one operation. Sharing a static instance across loads would need the
    /// converters to find their list some other way, and cross-thread at that.
    /// </summary>
    private static JsonSerializerOptions Options(List<string> warnings) => new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,

        // Missing properties keep their defaults and unknown ones are dropped, which together are
        // what let a file survive a version of the application it was not written by.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,

        // JSON has no literal for NaN or infinity, so the only way one reaches a file is as the
        // named string. Accepting it and letting the range check neutralise it costs one setting;
        // refusing it throws away the entire design over a single field.
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,

        Converters =
        {
            new ShipColorJsonConverter(warnings),
            new HullProfileJsonConverter(warnings),
            new ShipEditLayerJsonConverter(warnings),
            new ToleratingEnumConverter(warnings),
        },

        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}
