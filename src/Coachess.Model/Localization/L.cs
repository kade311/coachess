using System.Globalization;

namespace Coachess.Model.Localization;

/// <summary>
/// Translates user-facing texts. Texts are written in English in the source code
/// (as interpolated strings); <see cref="Bosnian.Texts"/> holds the Bosnian versions,
/// keyed by the composite format of the English text (e.g. "Payment of {0:0.00} {1}").
/// </summary>
public static class L
{
    public const string English = "en";
    public const string BosnianCode = "bs";

    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo BosnianCulture = CultureInfo.GetCultureInfo("bs-Latn-BA");

    /// <summary>Language of the current request (set from the Accept-Language header).</summary>
    public static string Current => IsBosnian(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ? BosnianCode : English;

    public static bool IsBosnian(string? language) =>
        language is not null && (language.StartsWith("bs", StringComparison.OrdinalIgnoreCase)
                                 || language.StartsWith("hr", StringComparison.OrdinalIgnoreCase)
                                 || language.StartsWith("sr", StringComparison.OrdinalIgnoreCase));

    public static CultureInfo Culture(string? language) => IsBosnian(language) ? BosnianCulture : EnglishCulture;

    /// <summary>Translates into the language of the current request.</summary>
    public static string T(FormattableString text) => For(Current, text);

    /// <summary>Translates into the given language ("en" or "bs").</summary>
    public static string For(string? language, FormattableString text)
    {
        var format = text.Format;
        if (IsBosnian(language) && Bosnian.Texts.TryGetValue(format, out var translated))
        {
            format = translated;
        }

        // Arguments that are themselves texts to translate (FormattableString) are translated into the same language.
        var args = text.GetArguments().Select(a => a is FormattableString inner ? For(language, inner) : a).ToArray();
        return string.Format(Culture(language), format, args);
    }

    /// <summary>Translates a fixed text (no placeholders), e.g. a validation message from an attribute.</summary>
    public static string Text(string english, string? language = null) =>
        IsBosnian(language ?? Current) && Bosnian.Texts.TryGetValue(english, out var translated) ? translated : english;

    /// <summary>Both language versions of a text, e.g. for notifications that are shown later.</summary>
    public static LocalizedText Both(FormattableString text) => new(For(English, text), For(BosnianCode, text));
}

public readonly record struct LocalizedText(string En, string Bs)
{
    public string In(string? language) => L.IsBosnian(language) ? Bs : En;
}
