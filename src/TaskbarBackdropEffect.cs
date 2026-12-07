using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace ContourBar
{
    internal sealed class TaskbarBackdropEffect : IDisposable
    {
        private const string Release = "TranslucentTB-2026.4";
        private const string RunnerName = "TranslucentTB";
        private readonly int sessionId = Process.GetCurrentProcess().SessionId;
        private readonly Action<string> report;
        private readonly string architecture;
        private readonly string runtimeDirectory, executable, configuration;
        private Process runner;
        private Stopwatch starting;
        private TaskbarBackdrop requested;
        private TaskbarBackdrop? written;
        private bool requestedShowLine = true;
        private bool writtenShowLine;
        private bool attempted;
        private bool stopping;
        private string status;

        internal bool NeedsCleanup { get { return stopping; } }

        internal TaskbarBackdropEffect(Action<string> report)
        {
            this.report = report;
            string machine = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432")
                ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
            if (string.Equals(machine, "ARM64", StringComparison.OrdinalIgnoreCase))
                architecture = "arm64";
            else if (string.Equals(machine, "AMD64", StringComparison.OrdinalIgnoreCase))
                architecture = "x64";

            runtimeDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ContourBar", Release, architecture ?? "unsupported", sessionId.ToString());
            executable = Path.Combine(runtimeDirectory, RunnerName + ".exe");
            configuration = Path.Combine(runtimeDirectory, "settings.json");
        }

        internal void Update(TaskbarBackdrop mode, bool includesTopEdge = false)
        {
            bool showLine = mode == TaskbarBackdrop.System && !includesTopEdge;
            if (requested != mode || requestedShowLine != showLine)
            {
                requested = mode;
                requestedShowLine = showLine;
                attempted = false;
                Report(null);
            }

            try
            {
                if (runner != null && runner.HasExited)
                {
                    bool wasStopping = stopping;
                    ReleaseRunner();
                    if (!showLine && !wasStopping)
                        Report("Модуль фона завершился. Выберите режим повторно.");
                }

                if (runner == null)
                {
                    if (attempted)
                        return;
                    attempted = true;
                    if (!Connect(mode, showLine))
                        return;
                }

                if (showLine || stopping)
                {
                    // The helper may still be starting. Keep observing it until graceful shutdown completes.
                    stopping = true;
                    try
                    {
                        if (written != TaskbarBackdrop.System || !writtenShowLine)
                            WriteConfiguration(TaskbarBackdrop.System, true);
                    }
                    finally { SendClose(FindRunnerWindow(runner.Id)); }
                    return;
                }

                if (written != mode || writtenShowLine != showLine)
                    WriteConfiguration(mode, showLine);

                if (starting != null)
                {
                    if (FindRunnerWindow(runner.Id) != IntPtr.Zero)
                    {
                        starting = null;
                        Report(null);
                    }
                    else if (starting.ElapsedMilliseconds > 15000)
                        Report("Модуль фона не запустился.");
                }
            }
            catch (UnauthorizedAccessException)
            {
                Report("Нет доступа к файлам модуля фона.");
            }
            catch (IOException)
            {
                Report("Не удалось открыть файлы модуля фона.");
            }
            catch (Win32Exception)
            {
                Report("Не удалось запустить модуль фона.");
            }
        }

        private bool Connect(TaskbarBackdrop mode, bool showLine)
        {
            bool independentRunner = false;
            foreach (Process process in Process.GetProcessesByName(RunnerName))
            {
                if (IsOwnProcess(process))
                {
                    runner = process;
                    written = null;
                }
                else
                {
                    independentRunner |= IsCurrentSession(process);
                    process.Dispose();
                }
            }
            if (runner != null)
                return true;
            if (showLine)
                return false;
            if (independentRunner)
            {
                Report("Фоном управляет уже запущенный TranslucentTB.");
                return false;
            }
            if (architecture == null)
            {
                Report("Эффекты фона доступны на Windows x64 и ARM64.");
                return false;
            }
            if (!File.Exists(Path.Combine(Environment.SystemDirectory, "msvcp140.dll")) ||
                !File.Exists(Path.Combine(Environment.SystemDirectory, "msvcp140_atomic_wait.dll")) ||
                !File.Exists(Path.Combine(Environment.SystemDirectory, "vcruntime140.dll")) ||
                !File.Exists(Path.Combine(Environment.SystemDirectory, "vcruntime140_1.dll")))
            {
                Report("Для эффектов фона нужен Microsoft Visual C++ v14.");
                return false;
            }
            if (!HasFramework("Microsoft.VCLibs.140.00_8wekyb3d8bbwe", new Version(14, 0, 33519, 0)) ||
                !HasFramework("Microsoft.UI.Xaml.2.8_8wekyb3d8bbwe", new Version(8, 2501, 31001, 0)))
            {
                Report("Для эффектов фона нужны VCLibs и WinUI. Ссылки в README.");
                return false;
            }
            if (!PrepareRunner())
                return false;

            WriteConfiguration(mode, showLine);
            runner = Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = runtimeDirectory,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (runner == null)
            {
                Report("Не удалось запустить модуль фона.");
                return false;
            }
            starting = Stopwatch.StartNew();
            return true;
        }

        private bool HasFramework(string family, Version minimum)
        {
            const int InsufficientBuffer = 122;
            uint count = 0, characters = 0;
            if (GetPackagesByPackageFamily(family, ref count, null, ref characters, IntPtr.Zero) != InsufficientBuffer || count == 0)
                return false;

            var names = new IntPtr[count];
            IntPtr buffer = Marshal.AllocHGlobal(checked((int)characters * sizeof(char)));
            try
            {
                if (GetPackagesByPackageFamily(family, ref count, names, ref characters, buffer) != 0)
                    return false;
                for (int i = 0; i < count; i++)
                {
                    string[] parts = Marshal.PtrToStringUni(names[i]).Split('_');
                    Version version;
                    if (parts.Length == 5 && parts[2] == architecture &&
                        Version.TryParse(parts[1], out version) && version >= minimum)
                        return true;
                }
                return false;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private bool IsOwnProcess(Process candidate)
        {
            if (!IsCurrentSession(candidate))
                return false;
            try
            {
                return string.Equals(candidate.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase);
            }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        private bool IsCurrentSession(Process candidate)
        {
            try { return !candidate.HasExited && candidate.SessionId == sessionId; }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return false; }
        }

        private bool PrepareRunner()
        {
            if (File.Exists(executable))
                return true;

            string archive = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vendor", Release,
                "TranslucentTB-portable-" + architecture + ".zip");
            if (!File.Exists(archive))
            {
                Report("Файлы фона отсутствуют. Распакуйте архив целиком.");
                return false;
            }
            string expected = architecture == "arm64"
                ? "1D35F909FAD8D6619E0A42A78E221F92F84E98299AD4C0840293EF0343B12F22"
                : "7C0007CC1A1A1F6A3124FEE3551FC3653A301D3162AEBA78ED9ECF4CDD16AEA3";
            using (var file = File.OpenRead(archive))
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                if (hash != expected)
                {
                    Report("Архив модуля фона повреждён.");
                    return false;
                }
            }

            string staging = runtimeDirectory + "." + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(staging);
            ZipFile.ExtractToDirectory(archive, staging);
            Directory.Move(staging, runtimeDirectory);
            return File.Exists(executable);
        }

        private void WriteConfiguration(TaskbarBackdrop mode, bool showLine)
        {
            string accent = "normal";
            string color = "#00000000";
            if (mode == TaskbarBackdrop.Translucent)
            {
                accent = "clear";
                color = "#60606050";
            }
            else if (mode == TaskbarBackdrop.Blur)
            {
                accent = "blur";
                color = "#30303018";
            }

            string json = "{\n" +
                "  \"desktop_appearance\": {\"accent\":\"" + accent + "\",\"color\":\"" + color +
                "\",\"show_line\":" + (showLine ? "true" : "false") +
                ",\"show_peek\":true,\"blur_radius\":16.0},\n" +
                "  \"visible_window_appearance\": {\"enabled\":false},\n" +
                "  \"maximized_window_appearance\": {\"enabled\":false},\n" +
                "  \"start_opened_appearance\": {\"enabled\":false},\n" +
                "  \"search_opened_appearance\": {\"enabled\":false},\n" +
                "  \"task_view_opened_appearance\": {\"enabled\":false},\n" +
                "  \"battery_saver_appearance\": {\"enabled\":false},\n" +
                "  \"hide_tray\": true, \"disable_saving\": true, \"use_xaml_context_menu\": false\n}";
            string pending = configuration + ".tmp";
            File.WriteAllText(pending, json);
            if (File.Exists(configuration))
                File.Replace(pending, configuration, null);
            else
                File.Move(pending, configuration);
            written = mode;
            writtenShowLine = showLine;
        }

        private void Report(string message)
        {
            if (message == status)
                return;
            status = message;
            report(message);
        }

        public void Dispose()
        {
            if (runner == null)
                return;
            try
            {
                if (runner.HasExited)
                    return;
                try { WriteConfiguration(TaskbarBackdrop.System, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }

                IntPtr window = FindRunnerWindow(runner.Id);
                for (int i = 0; i < 20 && window == IntPtr.Zero && !runner.HasExited; i++)
                {
                    Thread.Sleep(40);
                    window = FindRunnerWindow(runner.Id);
                }
                if (SendClose(window))
                    runner.WaitForExit(2300);
            }
            finally { ReleaseRunner(); }
        }

        private void ReleaseRunner()
        {
            runner.Dispose();
            runner = null;
            starting = null;
            written = null;
            stopping = false;
        }

        private static bool SendClose(IntPtr window)
        {
            const uint Close = 0x0010;
            return window != IntPtr.Zero && PostMessage(window, Close, IntPtr.Zero, IntPtr.Zero);
        }

        private static IntPtr FindRunnerWindow(int processId)
        {
            IntPtr window = IntPtr.Zero;
            while ((window = Native.FindWindowEx(IntPtr.Zero, window, "TrayWindow", null)) != IntPtr.Zero)
            {
                uint owner;
                Native.GetWindowThreadProcessId(window, out owner);
                if (owner == processId)
                    return window;
            }
            return IntPtr.Zero;
        }

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr parameter, IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetPackagesByPackageFamily(string family, ref uint count,
            [Out] IntPtr[] names, ref uint bufferLength, IntPtr buffer);
    }
}
