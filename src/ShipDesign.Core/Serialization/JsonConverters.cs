using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ShipDesign.Core.Procedural;

namespace ShipDesign.Core.Serialization;

/// <summary>
/// Writes a <see cref="ShipColor"/> as <c>#RRGGBB</c>.
///
/// The struct is three floats, and letting the serializer take them literally would put
/// <c>{"R":0.8235294,"G":0.8509804,"B":0.87058824}</c> in the file. A design file is small enough
/// and edited by hand often enough that being able to read the livery at a glance, and change it
/// with the same hex you would paste into any other tool, is worth the conversion.
/// </summary>
public sealed class ShipColorJsonConverter : JsonConverter<ShipColor>
{
    private readonly List<string> _warnings;

    public ShipColorJsonConverter(List<string> warnings) => _warnings = warnings;

    public override ShipColor Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;

        if (text is not null && TryParse(text, out var colour))
            return colour;

        // A malformed colour costs one setting, not the whole file. The user is told rather than
        // quietly given a different ship from the one they saved.
        _warnings.Add($"Couleur illisible « {text ?? reader.TokenType.ToString()} » : valeur par défaut retenue.");
        return ShipColor.HullDefault;
    }

    public override void Write(Utf8JsonWriter writer, ShipColor value, JsonSerializerOptions options)
    {
        static int Byte(float channel) =>
            Math.Clamp((int)MathF.Round(channel * 255f), 0, 255);

        writer.WriteStringValue($"#{Byte(value.R):X2}{Byte(value.G):X2}{Byte(value.B):X2}");
    }

    private static bool TryParse(string text, out ShipColor colour)
    {
        colour = default;
        var hex = text.Trim().TrimStart('#');
        if (hex.Length != 6) return false;

        if (!byte.TryParse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            return false;

        colour = ShipColor.FromBytes(r, g, b);
        return true;
    }
}

/// <summary>
/// Writes a <see cref="HullProfile"/> as a plain array of numbers, <c>[0.1, 0.42, ...]</c>.
///
/// The class is a wrapper around one float array, and left to itself the serializer would write
/// <c>{"Stations":[...]}</c> -- a level of nesting that says nothing, in the one part of the file a
/// person is most likely to want to nudge by hand. An array is also what the reader accepts, so a
/// curve can be typed into a design file directly.
///
/// Everything else the format needs -- clamping to 0..1, dropping a NaN, a list too short to be a
/// curve -- is already the constructor's job, so a malformed profile costs its own shape and
/// nothing more.
/// </summary>
public sealed class HullProfileJsonConverter : JsonConverter<HullProfile>
{
    private readonly List<string> _warnings;

    public HullProfileJsonConverter(List<string> warnings) => _warnings = warnings;

    public override HullProfile? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            _warnings.Add($"Profil de coque illisible ({reader.TokenType}) : forme par défaut retenue.");
            return null;
        }

        var stations = new List<float>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetSingle(out var value))
            {
                stations.Add(value);
                continue;
            }

            // One bad station is not a bad curve: it becomes a zero and the rest is kept, which is
            // visible on screen and fixable, where refusing the array would silently give back a
            // dart and leave nothing to fix.
            _warnings.Add($"Point de profil illisible ({reader.TokenType}) : ramené à 0.");
            stations.Add(0f);
            reader.Skip();
        }

        if (stations.Count >= HullProfile.MinStationCount)
            return new HullProfile(stations);

        _warnings.Add($"Profil de coque à {stations.Count} point(s) : il en faut au moins " +
                      $"{HullProfile.MinStationCount}, forme par défaut retenue.");
        return null;
    }

    public override void Write(Utf8JsonWriter writer, HullProfile value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var station in value.Stations)
            writer.WriteNumberValue(MathF.Round(station, 4));
        writer.WriteEndArray();
    }
}

/// <summary>
/// Writes a <see cref="ShipEditLayer"/> as runs of voxels grouped by material.
///
/// <code>
/// "Edits": {
///   "Mirror": true,
///   "Voxels": {
///     "Hull": ["0,21..32,40", "12,4,30..46"],
///     "Removed": ["5,9,12..14"]
///   }
/// }
/// </code>
///
/// One entry per voxel would be the obvious format and would put tens of thousands of three-number
/// objects in a file whose whole point is that a person can read it. Sculpting runs along an axis --
/// a mast up, a spar aft, a row of ports across -- so runs collapse most of that, and what is left
/// still says where each piece is. Grouping by material rather than tagging every voxel does the
/// same for the other half of the line.
///
/// The range may be on any one of the three coordinates, which is what makes a mast one entry
/// rather than twelve; the first version only ranged the last of them, and a vertical stroke came
/// out as a column of near-identical lines. Its separator is <c>..</c> and not <c>-</c>, which would
/// be ambiguous the moment a coordinate is negative -- and half the ship is at negative X.
///
/// Reading is bounded. A run is two integers out of a text file, and <c>0,0,-2000000000..2000000000</c>
/// is a four-billion-entry dictionary; the cap turns a corrupt file into a warning rather than into
/// an out-of-memory on load.
/// </summary>
public sealed class ShipEditLayerJsonConverter : JsonConverter<ShipEditLayer>
{
    private readonly List<string> _warnings;

    public ShipEditLayerJsonConverter(List<string> warnings) => _warnings = warnings;

    /// <summary>Most voxels a layer may be read as. Well above any plausible sculpt -- a whole
    /// default ship is about thirty thousand -- and far below what would exhaust memory.</summary>
    public const int MaxEdits = 2_000_000;

    /// <summary>The key a cleared voxel is written under. Not a material, so it cannot collide with
    /// one, and named for what it does rather than for the null it is stored as.</summary>
    private const string RemovedKey = "Removed";

    private const string VoxelsKey = "Voxels";

    /// <summary>
    /// Reads the layer.
    ///
    /// Parsed into an element first rather than walked token by token. A converter must leave the
    /// reader on exactly the last token of its own value, and this one has three nested loops and
    /// several ways to stop early -- an unknown material, a malformed run, the cap -- every one of
    /// which is a chance to miscount and fail the whole load with "read too much or not enough".
    /// Handing that bookkeeping to the parser costs one allocation on a path that touches the disk
    /// anyway.
    /// </summary>
    public override ShipEditLayer? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var element = JsonElement.ParseValue(ref reader);

        if (element.ValueKind != JsonValueKind.Object)
        {
            _warnings.Add($"Calque d'édition illisible ({element.ValueKind}) : ignoré.");
            return null;
        }

        var mirror = !(element.TryGetProperty(nameof(ShipEditLayer.Mirror), out var flag)
                       && flag.ValueKind == JsonValueKind.False);

        var reference = element.TryGetProperty(nameof(ShipEditLayer.Reference), out var anchors)
            ? ReadAnchors(anchors)
            : null;

        var edits = new List<ShipEdit>();

        if (element.TryGetProperty(VoxelsKey, out var voxels) && voxels.ValueKind != JsonValueKind.Object)
            _warnings.Add($"Calque d'édition : « {VoxelsKey} » n'est pas un objet ({voxels.ValueKind}), ignoré.");
        else if (voxels.ValueKind == JsonValueKind.Object)
            ReadGroups(voxels, edits);

        // A layer that came back empty but unmirrored is still a layer: someone turned the mirror
        // off and then undid everything, and reading that as "no layer at all" would quietly turn
        // the mirror back on under their next stroke.
        return edits.Count == 0 && mirror && reference is null
            ? null
            : new ShipEditLayer(edits, mirror, reference);
    }

    private void ReadGroups(JsonElement voxels, List<ShipEdit> edits)
    {
        foreach (var group in voxels.EnumerateObject())
        {
            VoxelMaterial? material = null;

            if (!string.Equals(group.Name, RemovedKey, StringComparison.OrdinalIgnoreCase))
            {
                // Same reasoning as the enum converter: a material this version has never heard of
                // costs its own voxels and not the design.
                if (!Enum.TryParse<VoxelMaterial>(group.Name, ignoreCase: true, out var parsed))
                {
                    _warnings.Add($"Calque d'édition : matériau « {group.Name} » inconnu, ses voxels sont ignorés.");
                    continue;
                }

                material = parsed;
            }

            if (group.Value.ValueKind != JsonValueKind.Array)
            {
                _warnings.Add($"Calque d'édition : « {group.Name} » n'est pas une liste, ignoré.");
                continue;
            }

            foreach (var entry in group.Value.EnumerateArray())
            {
                if (edits.Count >= MaxEdits)
                {
                    _warnings.Add($"Calque d'édition tronqué à {MaxEdits:N0} voxels.");
                    return;
                }

                if (entry.ValueKind != JsonValueKind.String)
                {
                    _warnings.Add($"Calque d'édition : entrée illisible dans « {group.Name} » ({entry.ValueKind}).");
                    continue;
                }

                if (!TryReadRun(entry.GetString(), material, edits, out var reason))
                    _warnings.Add($"Calque d'édition : {reason}");
            }
        }
    }

    /// <summary>
    /// The anchors the coordinates were written against, if the file names all eight.
    ///
    /// All of them or none: a partial set would leave some edits anchored and others not, which is
    /// a sculpt that half follows the ship -- worse to look at than one that does not follow it at
    /// all, and much harder to explain.
    /// </summary>
    private ShipAnchors? ReadAnchors(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            _warnings.Add($"Calque d'édition : ancrage illisible ({element.ValueKind}), " +
                          "les retouches sont prises à la lettre.");
            return null;
        }

        var points = new ShipAnchor[ShipAnchors.Count];

        for (var i = 0; i < ShipAnchors.Count; i++)
        {
            if (!element.TryGetProperty(ShipAnchors.Names[i], out var value) ||
                value.ValueKind != JsonValueKind.String ||
                !TryReadPoint(value.GetString(), out points[i]))
            {
                _warnings.Add($"Calque d'édition : ancre « {ShipAnchors.Names[i]} » absente ou illisible, " +
                              "les retouches sont prises à la lettre.");
                return null;
            }
        }

        return new ShipAnchors(points[0], points[1], points[2], points[3],
                               points[4], points[5], points[6], points[7]);
    }

    private static bool TryReadPoint(string? text, out ShipAnchor point)
    {
        point = default;

        var fields = (text ?? "").Split(',');
        if (fields.Length != 3) return false;

        if (!int.TryParse(fields[0].Trim(), out var x) ||
            !int.TryParse(fields[1].Trim(), out var y) ||
            !int.TryParse(fields[2].Trim(), out var z))
            return false;

        point = new ShipAnchor(x, y, z);
        return true;
    }

    /// <summary>Parses <c>x,y,z</c> with a <c>..</c> range on at most one of the three, and appends
    /// the voxels it describes.</summary>
    private static bool TryReadRun(string? text, VoxelMaterial? material, List<ShipEdit> into, out string reason)
    {
        reason = "";

        var fields = (text ?? "").Split(',');
        if (fields.Length != 3)
        {
            reason = $"« {text} » n'est pas « x,y,z ».";
            return false;
        }

        var from = new int[3];
        var to = new int[3];
        var ranged = -1;

        for (var axis = 0; axis < 3; axis++)
        {
            var field = fields[axis].Trim();
            var separator = field.IndexOf("..", StringComparison.Ordinal);

            if (separator < 0)
            {
                if (!int.TryParse(field, out var value))
                {
                    reason = $"« {text} » : coordonnée illisible.";
                    return false;
                }

                from[axis] = to[axis] = value;
                continue;
            }

            if (ranged >= 0)
            {
                // Two ranges would describe a rectangle, which is a different thing from a run and
                // not what the writer ever produces. Refused rather than guessed at.
                reason = $"« {text} » : une seule plage par entrée.";
                return false;
            }

            if (!int.TryParse(field[..separator].Trim(), out var low) ||
                !int.TryParse(field[(separator + 2)..].Trim(), out var high))
            {
                reason = $"« {text} » : plage illisible.";
                return false;
            }

            ranged = axis;
            from[axis] = Math.Min(low, high);
            to[axis] = Math.Max(low, high);
        }

        if (ranged < 0)
        {
            into.Add(new ShipEdit(from[0], from[1], from[2], material));
            return true;
        }

        // Clamped against the same cap the caller enforces between entries, so a single absurd
        // range cannot get past a check that only happens once an entry is finished.
        // The start is captured before the loop: `from` is the array being walked, and reading the
        // ranged coordinate back out of it after writing to it makes the run accelerate away.
        var start = from[ranged];
        var length = Math.Min((long)to[ranged] - start + 1, MaxEdits - into.Count);

        for (var i = 0L; i < length; i++)
        {
            from[ranged] = (int)(start + i);
            into.Add(new ShipEdit(from[0], from[1], from[2], material));
        }

        return true;
    }

    public override void Write(Utf8JsonWriter writer, ShipEditLayer value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteBoolean(nameof(ShipEditLayer.Mirror), value.Mirror);

        if (value.Reference is { } reference)
        {
            writer.WriteStartObject(nameof(ShipEditLayer.Reference));
            for (var i = 0; i < ShipAnchors.Count; i++)
                writer.WriteString(ShipAnchors.Names[i], $"{reference[i].X},{reference[i].Y},{reference[i].Z}");
            writer.WriteEndObject();
        }

        writer.WriteStartObject(VoxelsKey);

        // Cleared voxels last, materials in name order ahead of them: the file is read top to
        // bottom, and what was added is more interesting than what was taken away.
        var groups = value.Edits
            .GroupBy(edit => edit.Value)
            .OrderBy(group => group.Key is null ? 1 : 0)
            .ThenBy(group => group.Key.ToString(), StringComparer.Ordinal);

        foreach (var group in groups)
        {
            writer.WriteStartArray(group.Key?.ToString() ?? RemovedKey);

            foreach (var run in Runs(group.Select(edit => edit.Key)))
                writer.WriteStringValue(run);

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>
    /// Packs a set of voxels into runs, longest of the three axes first.
    ///
    /// Greedy, and deliberately not optimal: covering a solid block with the fewest runs is a
    /// set-cover problem, and the difference between the greedy answer and the best one is a few
    /// lines in a file. What matters is that all three axes are tried, since a mast, a spar and a
    /// row of ports are the same gesture along different axes and only one of them was collapsing.
    ///
    /// Started from the sorted order, so the same layer always writes the same bytes -- a design
    /// that diffed against itself would make the format's readability argument hollow.
    /// </summary>
    private static IEnumerable<string> Runs(IEnumerable<(int X, int Y, int Z)> voxels)
    {
        var remaining = new HashSet<(int X, int Y, int Z)>(voxels);

        var ordered = remaining
            .OrderBy(voxel => voxel.X).ThenBy(voxel => voxel.Y).ThenBy(voxel => voxel.Z)
            .ToList();

        foreach (var start in ordered)
        {
            if (!remaining.Contains(start)) continue;

            var best = 1;
            var bestAxis = 2;

            for (var axis = 0; axis < 3; axis++)
            {
                var length = 1;
                while (remaining.Contains(Step(start, axis, length))) length++;

                if (length <= best) continue;

                best = length;
                bestAxis = axis;
            }

            for (var i = 0; i < best; i++)
                remaining.Remove(Step(start, bestAxis, i));

            var end = Step(start, bestAxis, best - 1);

            yield return bestAxis switch
            {
                0 when best > 1 => $"{start.X}..{end.X},{start.Y},{start.Z}",
                1 when best > 1 => $"{start.X},{start.Y}..{end.Y},{start.Z}",
                _ when best > 1 => $"{start.X},{start.Y},{start.Z}..{end.Z}",
                _ => $"{start.X},{start.Y},{start.Z}",
            };
        }
    }

    private static (int X, int Y, int Z) Step((int X, int Y, int Z) voxel, int axis, int by) => axis switch
    {
        0 => (voxel.X + by, voxel.Y, voxel.Z),
        1 => (voxel.X, voxel.Y + by, voxel.Z),
        _ => (voxel.X, voxel.Y, voxel.Z + by),
    };
}

/// <summary>
/// Reads and writes enums by name, and survives a name it has never seen.
///
/// Two separate reasons, both of which would otherwise bite silently. Writing enums as numbers ties
/// every saved file to the current declaration order, so inserting a hull shape in the middle of the
/// list would quietly turn every saved dart into a wedge. And the built-in string converter throws
/// on an unknown name, which would make one hull shape added by a later version enough to stop an
/// entire design from opening -- when everything else in the file is still perfectly readable.
/// </summary>
public sealed class ToleratingEnumConverter : JsonConverterFactory
{
    private readonly List<string> _warnings;

    public ToleratingEnumConverter(List<string> warnings) => _warnings = warnings;

    public override bool CanConvert(Type type) => type.IsEnum;

    public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(Inner<>).MakeGenericType(type), _warnings)!;

    private sealed class Inner<T> : JsonConverter<T> where T : struct, Enum
    {
        private readonly List<string> _warnings;

        public Inner(List<string> warnings) => _warnings = warnings;

        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            // Numbers are still accepted on the way in, so a file written by hand or by an older
            // tool is not rejected for having done the obvious thing.
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number) &&
                Enum.IsDefined(typeof(T), number))
                return (T)Enum.ToObject(typeof(T), number);

            var name = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            if (name is not null && Enum.TryParse<T>(name, ignoreCase: true, out var value))
                return value;

            var fallback = default(T);
            _warnings.Add(
                $"{typeof(T).Name} : valeur « {name ?? reader.TokenType.ToString()} » inconnue, " +
                $"remplacée par {fallback}.");
            return fallback;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }
}
