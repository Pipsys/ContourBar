using System;
using System.Globalization;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace ContourBar
{
    internal enum TaskbarBackdrop
    {
        System = 0,
        Translucent = 1,
        Blur = 2,
        Opaque = 3,
        Clear = 4,
        Acrylic = 5
    }

    internal static class UserSettings
    {
        internal const int DefaultRadius = 14;
        internal const int MaxRadius = 20;
        internal const int MinHeight = 36;
        internal const int DefaultHeight = 40;
        internal const int MaxHeight = 48;

        private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupEntry = "ContourBar";
        private const string PreferenceKey = @"Software\ContourBar";
        private const string StartupConfigured = "StartupConfigured";
        private const int StartupCommandLimit = 260;

        private static readonly string DirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContourBar");
        private static readonly string RadiusPath = Path.Combine(DirectoryPath, "radius.txt");
        private static readonly string HeightPath = Path.Combine(DirectoryPath, "height.txt");
        private static readonly string BackdropPath = Path.Combine(DirectoryPath, "backdrop.txt");
        private static readonly string ShapePath = Path.Combine(DirectoryPath, "standard-shape.txt");
        private static readonly string MaximizedPath = Path.Combine(DirectoryPath, "normal-when-maximized.txt");
        private static readonly string LanguagePath = Path.Combine(DirectoryPath, "language.txt");

        internal static int LoadRadius()
        {
            return LoadNumber(RadiusPath, 0, MaxRadius, DefaultRadius);
        }

        internal static int LoadHeight()
        {
            return LoadNumber(HeightPath, MinHeight, MaxHeight, DefaultHeight);
        }

        internal static TaskbarBackdrop LoadBackdrop()
        {
            return (TaskbarBackdrop)LoadNumber(BackdropPath, (int)TaskbarBackdrop.System,
                (int)TaskbarBackdrop.Acrylic, (int)TaskbarBackdrop.System);
        }

        internal static bool LoadStandardShape()
        {
            return LoadNumber(ShapePath, 0, 1, 0) == 1;
        }

        internal static bool LoadNormalWhenMaximized()
        {
            return LoadNumber(MaximizedPath, 0, 1, 0) == 1;
        }

        internal static UiLanguage LoadLanguage()
        {
            return (UiLanguage)LoadNumber(LanguagePath, (int)UiLanguage.System, (int)UiLanguage.English, (int)UiLanguage.System);
        }

        private static int LoadNumber(string path, int minimum, int maximum, int fallback)
        {
            try
            {
                int value;
                if (int.TryParse(File.ReadAllText(path), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                    && value >= minimum && value <= maximum)
                    return value;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return fallback;
        }

        internal static bool InitializeStartup(string executable, out bool enabled)
        {
            enabled = false;
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(StartupKey))
                using (RegistryKey preferences = Registry.CurrentUser.OpenSubKey(PreferenceKey))
                {
                    string registered = run == null ? null : run.GetValue(StartupEntry) as string;
                    enabled = !string.IsNullOrEmpty(registered);
                    bool configured = preferences != null && Equals(preferences.GetValue(StartupConfigured), 1);
                    // Once configured, removing the Run entry is also an opt-out.
                    if (configured && (!enabled || string.Equals(registered, StartupCommand(executable), StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }

            if (!SaveStartup(executable, true))
                return false;
            enabled = true;
            return true;
        }

        internal static bool SaveStartup(string executable, bool enabled)
        {
            string command = StartupCommand(executable);
            if (enabled && command.Length > StartupCommandLimit)
                return false;

            try
            {
                using (RegistryKey run = enabled ? Registry.CurrentUser.CreateSubKey(StartupKey) : Registry.CurrentUser.OpenSubKey(StartupKey, true))
                using (RegistryKey preferences = Registry.CurrentUser.CreateSubKey(PreferenceKey))
                {
                    if (preferences == null || (enabled && run == null))
                        return false;
                    if (!Equals(preferences.GetValue(StartupConfigured), 1))
                        preferences.SetValue(StartupConfigured, 1, RegistryValueKind.DWord);
                    if (enabled)
                    {
                        if (!string.Equals(run.GetValue(StartupEntry) as string, command, StringComparison.OrdinalIgnoreCase))
                            run.SetValue(StartupEntry, command, RegistryValueKind.String);
                    }
                    else if (run != null)
                        run.DeleteValue(StartupEntry, false);
                }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }

        private static string StartupCommand(string executable)
        {
            return "\"" + executable + "\" --background";
        }

        internal static bool SaveRadius(int radius)
        {
            return SaveNumber(RadiusPath, radius);
        }

        internal static bool SaveHeight(int height)
        {
            return SaveNumber(HeightPath, height);
        }

        internal static bool SaveBackdrop(TaskbarBackdrop backdrop)
        {
            return SaveNumber(BackdropPath, (int)backdrop);
        }

        internal static bool SaveStandardShape(bool standard)
        {
            return SaveNumber(ShapePath, standard ? 1 : 0);
        }

        internal static bool SaveNormalWhenMaximized(bool enabled)
        {
            return SaveNumber(MaximizedPath, enabled ? 1 : 0);
        }

        internal static void SaveLanguage(UiLanguage language)
        {
            SaveNumber(LanguagePath, (int)language);
        }

        private static bool SaveNumber(string path, int value)
        {
            string pending = Path.Combine(DirectoryPath, Path.GetRandomFileName());
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                File.WriteAllText(pending, value.ToString(CultureInfo.InvariantCulture));
                if (File.Exists(path))
                    File.Replace(pending, path, null);
                else
                    File.Move(pending, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                try { File.Delete(pending); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
