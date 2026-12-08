using System.Globalization;

namespace Asdamir.Web.UI.Services;

/// <summary>
/// How a package component turns a text key into words: the host's <see cref="IComponentLocalizer"/> answers,
/// and when the host registers none, has no row, or answers the key itself (ApiComponentLocalizer does for a
/// missing row), the component's English text is used. One place, so every component treats a missing row
/// the same way.
/// </summary>
internal static class ComponentText
{
    /// <summary>The host's text for <paramref name="key"/>, or <paramref name="english"/> when it has none.</summary>
    /// <param name="localizer">The host's component localizer, or null when it registers none.</param>
    /// <param name="key">The text key (seeded in the three cultures).</param>
    /// <param name="english">The component's own English text.</param>
    public static string Resolve(IComponentLocalizer? localizer, string key, string english)
    {
        var value = localizer?[key];
        return string.IsNullOrEmpty(value) || value == key ? english : value;
    }

    /// <summary>
    /// Fills <paramref name="format"/>'s placeholders; a translation with a broken placeholder falls back to
    /// <paramref name="englishFormat"/> instead of throwing while the component renders.
    /// </summary>
    /// <param name="format">The resolved text, a composite format string.</param>
    /// <param name="englishFormat">The component's English format, known to be valid.</param>
    /// <param name="args">The values to fill in.</param>
    public static string Format(string format, string englishFormat, params object[] args)
    {
        try { return string.Format(CultureInfo.CurrentCulture, format, args); }
        catch (FormatException) { return string.Format(CultureInfo.CurrentCulture, englishFormat, args); }
    }
}
