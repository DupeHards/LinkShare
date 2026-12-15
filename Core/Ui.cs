using System.Globalization;
using System.Runtime.InteropServices;

namespace LinkShare.Core;

public static class Ui
{
    [DllImport("kernel32")]
    static extern ushort GetUserDefaultUILanguage();

    public static string Preference { get; private set; } = "auto";
    public static bool English { get; private set; }
    public static string Pick(string french, string english) => English ? english : french;

    public static string ReadPreference(string folder)
    {
        string path = Path.Combine(folder,"language.txt");
        string code = File.Exists(path) ? File.ReadAllText(path).Trim() : "auto";
        return code is "en" or "fr" ? code : "auto";
    }

    public static bool UseEnglish(string preference, string windowsLanguage) =>
        preference == "en" || (preference != "fr" &&
            !windowsLanguage.Split('-')[0].Equals("fr", StringComparison.OrdinalIgnoreCase));

    public static void Load(string folder)
    {
        Preference = ReadPreference(folder);
        string windows;
        try { windows = CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).Name; }
        catch (CultureNotFoundException) { windows = CultureInfo.CurrentUICulture.Name; }
        English = UseEnglish(Preference,windows);
        var language = CultureInfo.GetCultureInfo(English ? "en-US" : "fr-FR");
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = language;
    }

    public static void Save(string folder,string code)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,"language.txt"),code);
        Load(folder);
    }
}
