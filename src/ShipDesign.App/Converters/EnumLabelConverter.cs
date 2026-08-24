using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;
using ShipDesign.Core.Procedural;

namespace ShipDesign.App.Converters;

/// <summary>Maps the procedural generator's enum values to French labels for the segmented
/// button-group pickers, since WPF's default ListBox display just calls ToString().</summary>
public sealed class EnumLabelConverter : IValueConverter
{
    private static readonly Dictionary<object, string> Labels = new()
    {
        [HullClass.Fighter] = "Chasseur",
        [HullClass.Corvette] = "Corvette",
        [HullClass.Freighter] = "Cargo",
        [HullClass.Cruiser] = "Croiseur",

        [WingStyle.None] = "Aucune",
        [WingStyle.Swept] = "Flèche",
        [WingStyle.Delta] = "Delta",
        [WingStyle.TwinFin] = "Ailerons",
        [WingStyle.Cross] = "Croix",
        [WingStyle.Panel] = "Panneaux",

        [EngineStyle.Standard] = "Standard",
        [EngineStyle.Ring] = "Anneau",
        [EngineStyle.Bank] = "Banc",

        [CockpitStyle.Bubble] = "Bulle",
        [CockpitStyle.FlatCanopy] = "Verrière",
        [CockpitStyle.SidePod] = "Nacelle latérale",
        [CockpitStyle.None] = "Aucun",

        [HullShape.Dart] = "Dard",
        [HullShape.Wedge] = "Coin",
        [HullShape.Spindle] = "Fuseau",
        [HullShape.Slab] = "Bloc",
        [HullShape.Hammerhead] = "Marteau",
        [HullShape.Saucer] = "Soucoupe",
        [HullShape.Ring] = "Anneau",
        [HullShape.Fork] = "Fourche",
        [HullShape.Cube] = "Cube",
        [HullShape.Sphere] = "Sphère",
        [HullShape.SlottedDisc] = "Disque fendu",
        [HullShape.Custom] = "Libre",

        [HullArrangement.Parallel] = "Parallèles",
        [HullArrangement.Composite] = "Soucoupe + ingénierie",

        [HullMount.Widest] = "Auto",
        [HullMount.Primary] = "Coque avant",
        [HullMount.Secondary] = "Coque arrière",

        [NacelleStyle.Thruster] = "Propulseur",
        [NacelleStyle.Warp] = "Warp",
    };

    /// <summary>The same label, for a caller that has an enum value rather than a binding. The
    /// table is the only place these words are written, and a second copy of "Marteau" living in a
    /// view model is a second copy that can fall out of step with the picker.</summary>
    public static string Label(object value) =>
        Labels.TryGetValue(value, out var label) ? label : value.ToString() ?? "";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null ? Label(value) : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
