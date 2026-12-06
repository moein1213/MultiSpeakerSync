# Contributing to Multi-Speaker Sync

Thank you for helping improve Multi-Speaker Sync!

## Build Requirements
- Windows 10 or Windows 11
- PowerShell 5.1+
- Built-in `.NET Framework 4.x` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) — **zero external SDKs or NuGet packages required**

## Syntax Constraint
All C# source files under `src/` and `tests/` target the built-in .NET Framework 4 C# 5 compiler (`csc.exe 4.x`):
- Use C# 5 compatible syntax (avoid string interpolation `$""`, null-conditional `?.`, expression-bodied members, or `nameof`).
- Zero compiler warnings tolerated under `/warn:4`.

## Running Build & Automated Verification
```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -RunTests
powershell -ExecutionPolicy Bypass -File .\tests\TestInstaller.ps1
```
All 39 automated tests (`TestSuite.cs`) and all 6 installer + Defender verification checks (`TestInstaller.ps1`) must pass before opening a pull request.

## Adding a New UI Language
1. Add a `LanguageOption` entry and matching translation dictionary inside `src\Domain\Localization.cs`.
2. Ensure no single `&` character is used in menu, button, checkbox, or tab labels (WinForms parses single `&` as mnemonic prefix).
3. Run `.\scripts\build.ps1 -RunTests` — `TestSuite.cs` automatically checks 100% key coverage and UI text-fit / contrast / overlap across every supported language.

## Governance & Attribution
- **Original Author & Maintainer:** Moein Eshaghian (`@moein1213`).
- External contributions are welcome via **Fork -> Feature Branch -> Pull Request**. No external contributor can push directly to `main`; every change requires maintainer review and passing CI checks.
- Pull requests must preserve existing copyright notices, `LICENSE` attribution, `src\AssemblyInfoShared.cs` author metadata, and the in-app author credit footer.
