using System;
using System.Globalization;
using System.IO;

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

        private static readonly string DirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContourBar");
        private static readonly string RadiusPath = Path.Combine(DirectoryPath, "radius.txt");
        private static readonly string HeightPath = Path.Combine(DirectoryPath, "height.txt");
        private static readonly string BackdropPath = Path.Combine(DirectoryPath, "backdrop.txt");
        private static readonly string ShapePath = Path.Combine(DirectoryPath, "standard-shape.txt");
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
