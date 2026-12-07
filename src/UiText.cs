using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace ContourBar
{
    internal enum UiLanguage { System, Russian, English }

    internal enum TextId
    {
        None, Language, WindowsDefault, SettingsTitle, GitHubTip, GitHubUnavailable, EnableAppearance, StartWithWindows, StartupFailed,
        Appearance, Shape, StandardShape, NormalWhenMaximized, Radius, Height, Pixels, Backdrop, SystemBackdrop,
        Opaque, Clear, Translucent, Blur, Acrylic,
        Close, Reset, Welcome, WelcomeDescription, ShapeDescription, BackdropDescription, Continue, Exit, SettingsMenu,
        HelperExited, HelperTimeout, HelperAccess, HelperFiles, HelperLaunch, ExternalHelper, UnsupportedArchitecture,
        MissingVisualCpp, MissingFrameworks, MissingBackdropFiles, InvalidBackdropArchive
    }

    internal static class UiText
    {
        private const int PrimaryLanguageMask = 0x03FF;
        private const int RussianPrimaryLanguage = 0x19;
        private static readonly UiLanguage WindowsLanguage = (GetUserDefaultUILanguage() & PrimaryLanguageMask) == RussianPrimaryLanguage
            ? UiLanguage.Russian : UiLanguage.English;

        private static readonly Dictionary<TextId, Translation> Strings = new Dictionary<TextId, Translation>
        {
            { TextId.None, new Translation("", "") },
            { TextId.Language, new Translation("Язык", "Language") },
            { TextId.WindowsDefault, new Translation("Как в Windows", "Windows default") },
            { TextId.SettingsTitle, new Translation("Настройки ContourBar", "ContourBar Settings") },
            { TextId.GitHubTip, new Translation("Открыть репозиторий ContourBar на GitHub", "Open the ContourBar repository on GitHub") },
            { TextId.GitHubUnavailable, new Translation("Не удалось открыть GitHub в браузере.", "Could not open GitHub in the browser.") },
            { TextId.EnableAppearance, new Translation("Включить оформление", "Enable taskbar styling") },
            { TextId.StartWithWindows, new Translation("Запускать вместе с Windows", "Start with Windows") },
            { TextId.StartupFailed, new Translation("Не удалось изменить настройку автозагрузки Windows.", "Could not change the Windows startup setting.") },
            { TextId.Appearance, new Translation("Оформление панели задач", "Taskbar styling") },
            { TextId.Shape, new Translation("Форма панели", "Taskbar shape") },
            { TextId.StandardShape, new Translation("Стандартная форма панели", "Standard taskbar shape") },
            { TextId.NormalWhenMaximized, new Translation("Обычная панель при развёрнутом окне", "Use the normal taskbar for maximized windows") },
            { TextId.Radius, new Translation("Радиус скругления", "Corner radius") },
            { TextId.Height, new Translation("Высота панели", "Taskbar height") },
            { TextId.Pixels, new Translation("{0} пкс", "{0} px") },
            { TextId.Backdrop, new Translation("Фон панели", "Taskbar background") },
            { TextId.SystemBackdrop, new Translation("Обычный", "Normal") },
            { TextId.Opaque, new Translation("Непрозрачный", "Opaque") },
            { TextId.Clear, new Translation("Прозрачный", "Transparent") },
            { TextId.Translucent, new Translation("Полупрозрачный", "Translucent") },
            { TextId.Blur, new Translation("Размытый", "Blur") },
            { TextId.Acrylic, new Translation("Акриловый", "Acrylic") },
            { TextId.Close, new Translation("Закрыть", "Close") },
            { TextId.Reset, new Translation("По умолчанию", "Reset to defaults") },
            { TextId.Welcome, new Translation("Добро пожаловать в ContourBar", "Welcome to ContourBar") },
            { TextId.WelcomeDescription, new Translation("Настройте внешний вид панели задач Windows 11.", "Customize the look of your Windows 11 taskbar.") },
            { TextId.ShapeDescription, new Translation("Настройте скругление, высоту и ширину панели задач.", "Adjust the corner radius, height, and width of your taskbar.") },
            { TextId.BackdropDescription, new Translation("Настройте фон панели или выберите стандартное оформление Windows.", "Customize the taskbar background or use the default Windows appearance.") },
            { TextId.Continue, new Translation("Продолжить", "Continue") },
            { TextId.Exit, new Translation("Выйти", "Exit") },
            { TextId.SettingsMenu, new Translation("Настройки…", "Settings…") },
            { TextId.HelperExited, new Translation("Модуль фона завершился. Выберите режим повторно.", "The background module exited. Select the mode again.") },
            { TextId.HelperTimeout, new Translation("Модуль фона не запустился.", "The background module did not start.") },
            { TextId.HelperAccess, new Translation("Нет доступа к файлам модуля фона.", "Access to the background module files was denied.") },
            { TextId.HelperFiles, new Translation("Не удалось открыть файлы модуля фона.", "Could not open the background module files.") },
            { TextId.HelperLaunch, new Translation("Не удалось запустить модуль фона.", "Could not launch the background module.") },
            { TextId.ExternalHelper, new Translation("Фоном управляет уже запущенный TranslucentTB.", "TranslucentTB is already running and manages the background.") },
            { TextId.UnsupportedArchitecture, new Translation("Эффекты фона доступны на Windows x64 и ARM64.", "Background effects are available on x64 and ARM64 Windows.") },
            { TextId.MissingVisualCpp, new Translation("Для эффектов фона нужен Microsoft Visual C++ v14.", "Background effects require Microsoft Visual C++ v14.") },
            { TextId.MissingFrameworks, new Translation("Для эффектов фона нужны VCLibs и WinUI. Ссылки в README.", "Background effects require VCLibs and WinUI. See the README for links.") },
            { TextId.MissingBackdropFiles, new Translation("Файлы фона отсутствуют. Распакуйте архив целиком.", "Background files are missing. Extract the entire archive.") },
            { TextId.InvalidBackdropArchive, new Translation("Архив модуля фона повреждён.", "The background module archive is damaged.") }
        };

        private static UiLanguage preference = UserSettings.LoadLanguage();
        internal static UiLanguage Preference { get { return preference; } }
        internal static event Action LanguageChanged;

        internal static void SetLanguage(UiLanguage value)
        {
            if (preference == value)
                return;
            UserSettings.SaveLanguage(value);
            preference = value;
            if (LanguageChanged != null)
                LanguageChanged();
        }

        internal static string Get(TextId id)
        {
            return Get(id, preference == UiLanguage.System ? WindowsLanguage : preference);
        }

        internal static string Get(TextId id, UiLanguage language)
        {
            Translation entry = Strings[id];
            return language == UiLanguage.Russian ? entry.Russian : entry.English;
        }

        [DllImport("kernel32.dll")]
        private static extern ushort GetUserDefaultUILanguage();

        private struct Translation
        {
            internal readonly string Russian, English;

            internal Translation(string russian, string english)
            {
                Russian = russian;
                English = english;
            }
        }
    }
}
