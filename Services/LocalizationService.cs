using System.Collections;
using System.Globalization;
using System.Windows;

namespace Floaty.Services;

public static class LocalizationService
{
    private const string DictionaryPath = "/Floaty;component/Resources/Languages/Strings.{0}.xaml";
    private static readonly IReadOnlyDictionary<string, string> HeadlessStrings = new Dictionary<string, string>
    {
        ["Error_FileNotFound"] = "Datei oder Ordner nicht gefunden.",
        ["Error_UnsupportedFile"] = "Dateiformat wird nicht unterstützt.",
        ["Error_SomeFilesOpen"] = "Einige Dateien konnten nicht geöffnet werden:"
    };
    private static volatile IReadOnlyDictionary<string, string> _currentStrings = HeadlessStrings;

    public static string CurrentLanguage { get; private set; } = "de";

    public static void SetLanguage(string? language)
    {
        var languageCode = language?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true
            ? "en"
            : "de";
        var app = Application.Current
            ?? throw new InvalidOperationException("Die Anwendung wurde noch nicht initialisiert.");
        var dictionaries = app.Resources.MergedDictionaries;
        for (var index = dictionaries.Count - 1; index >= 0; index--)
        {
            if (dictionaries[index].Source?.OriginalString.Contains(
                    "Strings.",
                    StringComparison.OrdinalIgnoreCase) == true)
            {
                dictionaries.RemoveAt(index);
            }
        }

        var languageDictionary = new ResourceDictionary
        {
            Source = new Uri(string.Format(
                CultureInfo.InvariantCulture,
                DictionaryPath,
                languageCode),
                UriKind.Relative)
        };
        dictionaries.Add(languageDictionary);

        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in languageDictionary)
        {
            if (entry.Key is string key && entry.Value is string value)
                strings.Add(key, value);
        }

        CurrentLanguage = languageCode;
        _currentStrings = strings;
        var culture = CultureInfo.GetCultureInfo(languageCode);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    public static string GetString(string key)
    {
        if (_currentStrings.TryGetValue(key, out var currentValue))
            return currentValue;

        var app = Application.Current;
        if (app is null)
        {
            if (HeadlessStrings.TryGetValue(key, out var headlessValue))
                return headlessValue;

            throw new InvalidOperationException("Die Anwendung wurde noch nicht initialisiert.");
        }

        foreach (var dictionary in app.Resources.MergedDictionaries.Reverse())
        {
            if (dictionary.Contains(key) && dictionary[key] is string value)
                return value;
        }

        throw new KeyNotFoundException(
            $"Der Lokalisierungsschlüssel '{key}' fehlt für die Sprache '{CurrentLanguage}'.");
    }

    public static string Format(string key, params object?[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, GetString(key), arguments);
}
