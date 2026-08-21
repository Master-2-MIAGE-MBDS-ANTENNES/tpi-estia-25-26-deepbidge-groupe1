using System;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace DeepBridge.Desktop.Presentation.Converters;

/// <summary>
/// Binds a nullable bool to a group of three RadioButtons ("true"/"false"/"unknown" as
/// ConverterParameter), so a tri-state clinical field reads as three labelled positions instead
/// of one checkbox whose dash for "unknown" is easy to miss.
/// </summary>
public sealed class NullableBoolRadioConverter : IValueConverter
{
    public static readonly NullableBoolRadioConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Equals((bool?)value, Parse(parameter));

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? (object?)Parse(parameter) : BindingOperations.DoNothing;

    private static bool? Parse(object? parameter) => (parameter as string) switch
    {
        "true" => true,
        "false" => false,
        _ => null,
    };
}
