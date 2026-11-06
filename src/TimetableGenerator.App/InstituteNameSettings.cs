namespace TimetableGenerator.App;

internal static class InstituteNameSettings
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimetableGenerator");
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "institute-name.txt");

    public static string Load()
    {
        if (!File.Exists(SettingsPath)) return string.Empty;
        return File.ReadAllText(SettingsPath).Trim();
    }

    public static void Save(string instituteName)
    {
        Directory.CreateDirectory(SettingsDirectory);
        File.WriteAllText(SettingsPath, instituteName.Trim());
    }
}
