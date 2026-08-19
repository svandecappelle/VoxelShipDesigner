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
