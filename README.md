# ContourBar

ContourBar is an open-source Windows 11 taskbar customizer written in C# with WinForms, UI Automation, and Win32.

- Fit the taskbar around its visible buttons or keep the standard full-width layout.
- Adjust corner radius and visible height independently of the background.
- Temporarily use the full-width taskbar and Windows background while the active window is maximized.
- Choose a normal Windows background, opaque black, full transparency, a translucent tint, blur, or acrylic. Effects apply to the background layer while the icons stay at full opacity.
- Open settings from the notification area. The interface follows the Windows light or dark app theme.
- Start ContourBar in the notification area when you sign in to Windows. This is on by default and can be turned off in settings.
- Choose English, Russian, or the Windows default in the welcome screen or settings.

[Русская инструкция по использованию](src/README.md)

## Build on Windows

Clone the repository and run these commands from its root in Windows PowerShell:

```powershell
.\src\Restore-Dependencies.ps1
.\src\Build.ps1 -OutputDirectory .\dist\ContourBar
```

The build uses the .NET Framework compiler included with Windows. The restore script downloads the pinned TranslucentTB portable archives and corresponding source and checks their SHA-256 hashes. It does not install or execute them.

Launch `dist\ContourBar\ContourBar.exe`. Keep its adjacent `vendor` directory with it. The background module may also need the Visual C++ and WinUI frameworks listed in the [runtime guide](src/README.md#запуск-в-windows-sandbox).

## Test in Windows Sandbox

After restoring dependencies, run `.\Start-Sandbox.ps1` from the repository root. This starts the compact-layout validation in Windows Sandbox with the source mounted read-only. Build logs and validation results go to `sandbox-results/`. The visual backdrop validator additionally requires the runtime frameworks in the guest.

The compact layout has been exercised on Windows 11 26H2 (26300.10075) and in Windows Sandbox on Windows 11 24H2 (26100.10075). GitHub Actions checks that the project builds on Windows.

## Contributing and licensing

See [CONTRIBUTING.md](CONTRIBUTING.md) for issue and pull request guidelines. ContourBar's own code is distributed under the [MIT License](LICENSE).

TranslucentTB runs as a separate process and keeps its [GPL-3.0 license and corresponding source](src/vendor/TranslucentTB-2026.4/NOTICE.md). The full package includes the source archive. `src/Package.ps1 -RuntimeOnly` places it beside the runtime ZIP for distribution from the same location. The GitHub mark comes from [Primer Octicons](https://github.com/primer/octicons) and retains its [license notice](src/GitHub-Mark-LICENSE.txt).
