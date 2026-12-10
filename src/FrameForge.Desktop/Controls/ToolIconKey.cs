using System.Globalization;
using Avalonia.Data.Converters;
using FrameForge.Desktop.Design;

namespace FrameForge.Desktop.Controls;

/// <summary>Convertit un nom d'outil (diagnostic) ou un identifiant de service en clé d'icône de marque.</summary>
public sealed class ToolIconKey : IValueConverter
{
    public static readonly ToolIconKey Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text ? BrandIconData.ToolKey(text) ?? (BrandIconData.Find(text) is not null ? text : null) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Première lettre en majuscule, pour les pastilles sans logo.</summary>
public sealed class InitialMark : IValueConverter
{
    public static readonly InitialMark Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string { Length: > 0 } text ? text[..1].ToUpperInvariant() : "?";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
