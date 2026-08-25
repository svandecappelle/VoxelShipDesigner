using System.Reflection;

namespace ShipDesign.Core.Procedural;

/// <summary>
/// The range each numeric parameter is allowed to take.
///
/// These existed already, spread across the sliders in the parameter panels, which was fine while
/// the only way to set a value was to drag one. A design file is a text file: it can be hand
/// edited, written by an older version, or simply corrupt, and nothing about arriving through a
/// file says a length is a sane length. That matters more than tidiness here, because the voxel
/// grid is allocated from the length and beam -- a design claiming a length of ten thousand does
/// not produce a silly ship, it produces an out-of-memory exception on load.
///
/// The table is the authority and the sliders are checked against it by the headless probe, rather
/// than the other way round, so the two cannot drift apart unnoticed.
/// </summary>
public static class ShipParameterLimits
{
    public readonly record struct Range(double Min, double Max)
    {
        public double Clamp(double value) => Math.Clamp(value, Min, Max);
    }

    /// <summary>Every parameter the user can move continuously, by property name.</summary>
    public static readonly IReadOnlyDictionary<string, Range> All = new Dictionary<string, Range>
    {
        [nameof(ShipParameters.Length)] = new(4, 90),
        [nameof(ShipParameters.Beam)] = new(0.6, 18),
        [nameof(ShipParameters.Depth)] = new(0.3, 12),
        [nameof(ShipParameters.Taper)] = new(0, 1),
        [nameof(ShipParameters.KeelFlatness)] = new(0, 1),
        [nameof(ShipParameters.Decks)] = new(1, 12),

        [nameof(ShipParameters.HullCount)] = new(1, 3),
        [nameof(ShipParameters.HullSpacing)] = new(0.1, 6),
        [nameof(ShipParameters.PrimaryHullFraction)] = new(0.2, 0.8),
        [nameof(ShipParameters.PrimaryHullBreadth)] = new(0.3, 1.5),
        [nameof(ShipParameters.SecondaryHullDrop)] = new(0.2, 4),
        [nameof(ShipParameters.SecondaryHullLength)] = new(0.25, 1),
        [nameof(ShipParameters.SecondaryHullBreadth)] = new(0.3, 1.5),
        [nameof(ShipParameters.NeckLength)] = new(0, 0.4),

        [nameof(ShipParameters.WheelSpokes)] = new(0, 12),
        [nameof(ShipParameters.WheelHubSize)] = new(0.2, 3),

        [nameof(ShipParameters.WingSpan)] = new(0.5, 36),
        [nameof(ShipParameters.WingSweepDegrees)] = new(-30, 85),
        [nameof(ShipParameters.WingDihedralDegrees)] = new(-60, 60),
        [nameof(ShipParameters.WingChord)] = new(0.2, 3),
        [nameof(ShipParameters.WingTaper)] = new(0, 1),
        [nameof(ShipParameters.WingThickness)] = new(0.2, 3),
        [nameof(ShipParameters.WingHeight)] = new(0.2, 4),
        [nameof(ShipParameters.WingPosition)] = new(0.3, 0.8),
        [nameof(ShipParameters.CannonSize)] = new(0.2, 4),
        [nameof(ShipParameters.CannonLength)] = new(0.2, 5),

        [nameof(ShipParameters.EngineCount)] = new(0, 10),

        [nameof(ShipParameters.CockpitSize)] = new(0.15, 4),
        [nameof(ShipParameters.CockpitBoom)] = new(0.2, 4),
        [nameof(ShipParameters.CockpitPosition)] = new(0.08, 0.9),

        [nameof(ShipParameters.DiscTerracing)] = new(0, 1),
        [nameof(ShipParameters.DiscRim)] = new(0, 1.5),
        [nameof(ShipParameters.DiscHub)] = new(0, 2.5),

        [nameof(ShipParameters.GreebleDensity)] = new(0, 1),
        [nameof(ShipParameters.Encrustation)] = new(0, 1),
        [nameof(ShipParameters.TurretCount)] = new(0, 24),

        [nameof(ShipParameters.SuperstructureSize)] = new(0.15, 5),
        [nameof(ShipParameters.TowerPosition)] = new(0.08, 0.95),
        [nameof(ShipParameters.SpineHeight)] = new(0.1, 4),

        [nameof(ShipParameters.NacelleWidth)] = new(0.1, 4),
        [nameof(ShipParameters.NacelleLength)] = new(0.1, 4),
        [nameof(ShipParameters.NacelleSpacing)] = new(0.05, 6),
        [nameof(ShipParameters.NacelleRise)] = new(-4, 4),
        [nameof(ShipParameters.NacelleSweep)] = new(0, 0.95),
        [nameof(ShipParameters.PylonChord)] = new(0.2, 6),

        // Not a slider, and deliberately not open. Any integer is a valid seed, but the value is fed
        // to Random, and a file carrying int.MinValue would abort on the negation inside it.
        [nameof(ShipParameters.Seed)] = new(0, 999_999_999),
    };

    /// <summary>
    /// Brings every numeric parameter inside its range, reporting each one it had to move.
    ///
    /// Reflective for the same reason <see cref="ShipParameters.Clone"/> is: a parameter added later
    /// is covered without anyone remembering this file exists. The probe asserts that no numeric
    /// property is missing from the table, so the reflection cannot quietly skip one either.
    /// </summary>
    public static IReadOnlyList<string> Clamp(ShipParameters p)
    {
        var adjusted = new List<string>();

        foreach (var property in typeof(ShipParameters).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite || !All.TryGetValue(property.Name, out var range)) continue;

            if (property.PropertyType == typeof(float))
            {
                var value = (float)property.GetValue(p)!;

                // Caught here rather than by the clamp: neither comparison in Math.Clamp is true for
                // a NaN, so it would pass straight through and only fail much later, deep in the
                // grower, as a grid with no size.
                var fixedValue = float.IsFinite(value) ? (float)range.Clamp(value) : (float)range.Min;
                if (fixedValue.Equals(value)) continue;

                property.SetValue(p, fixedValue);
                adjusted.Add($"{property.Name} {Describe(value)} → {fixedValue:0.###}");
            }
            else if (property.PropertyType == typeof(int))
            {
                var value = (int)property.GetValue(p)!;
                var fixedValue = (int)range.Clamp(value);
                if (fixedValue == value) continue;

                property.SetValue(p, fixedValue);
                adjusted.Add($"{property.Name} {value} → {fixedValue}");
            }
        }

        return adjusted;
    }

    private static string Describe(float value) =>
        float.IsNaN(value) ? "NaN" : float.IsInfinity(value) ? "infini" : value.ToString("0.###");

    /// <summary>Names of every numeric parameter, so a test can prove the table covers them all.</summary>
    public static IEnumerable<string> NumericParameterNames() =>
        typeof(ShipParameters).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && (p.PropertyType == typeof(float) || p.PropertyType == typeof(int)))
            .Select(p => p.Name);
}
