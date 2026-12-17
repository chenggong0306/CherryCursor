# CherryCursor · 樱桃光标

[简体中文](README.md) · [Try seven themes in your browser](https://chenggong0306.github.io/CherryCursor/) · [Download for Windows](https://github.com/chenggong0306/CherryCursor/releases/latest/download/CherryCursor-Windows.zip) · [Release notes & SHA-256](https://github.com/chenggong0306/CherryCursor/releases/latest)

[![Windows CI](https://github.com/chenggong0306/CherryCursor/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/chenggong0306/CherryCursor/actions/workflows/windows.yml)

Bring a Mousecape `.cape` theme to Windows or turn a GIF into an animated cursor. Try it over text, links and resize handles before changing your system pointers.

**Version 1.1.2 improves high-DPI cursors.** For a 48 px static pointer, CherryCursor can generate 60 px and 72 px variants directly from the original artwork for Windows to use at different display scales. Available sizes depend on source resolution and, for animated cursors, the file size budget.

**Upgrading? Apply your theme once more.** Close the old app, extract the new ZIP into a fresh folder, select your usual theme and click **应用主题** (Apply). Keep your preferred size. Opening the new app alone leaves the existing pointer files in use.

[![CherryCursor showing the seven built-in themes and all 17 dog pointers](docs/preview.png)](https://chenggong0306.github.io/CherryCursor/?theme=dog#preview)

## Get started

CherryCursor runs offline on **Windows 10 and 11** with **.NET Framework 4.8**. The interface is in Simplified Chinese. The executable is unsigned. You can check the ZIP's SHA-256 against the release notes before opening it.

1. Extract `CherryCursor-Windows.zip` and run `樱桃光标.exe`. No installation is required.
2. Choose a theme or click **导入主题** (Import). Try **大笨狗** for the dog pointers or **奶茶鼠 2.0** and **轻松熊** for animation.
3. Set **指针大小** (Size) to 32–128 px, then click **试用指针** (Try pointers). Move across the test areas to see how the cursor changes.
4. Click **应用主题** (Apply) to switch pointers for your Windows account. You can close CherryCursor afterward.

## Bring your own cursors

- **Mousecape** — Drop in a binary or XML `.cape` file with embedded PNGs. HEIC-only themes are unsupported. Windows supplies its default pointer for any of the 17 roles the theme leaves empty.
- **GIF or PNG** — Click a role, drop in an image and drag the red crosshair to set the click point. Animations support up to 128 frames. Editing a built-in theme creates a copy.
- **Windows packs** — Import a folder, ZIP, CUR, ANI, ICO or `Install.inf` with its cursor files. CherryCursor reads the INF without running it. **导出** (Export) saves a ZIP you can import on another PC.

## Restore your pointers

**恢复原光标** (Restore) brings back the scheme and size you had before the first switch. **Windows 默认** selects the Windows defaults and keeps your backup. Restore your pointers before deleting the local data in `%LOCALAPPDATA%\CherryCursor`.

## Build and test

Run these commands in PowerShell from the repository root on Windows.

```powershell
.\Build.ps1
.\Build.ps1 -Test
```

The build produces `bin\樱桃光标.exe`. Tests exercise all built-in themes, ZIP round trips and recovery using simulated settings. They leave your system pointers unchanged.

For a single-theme bundle, run `.\Build.ps1 -ThemeOnly`. Extract an exported theme, place `bin\theme-only\樱桃光标.exe` alongside `scheme.json` and the `Cursors` folder, then zip all three together. This build omits the built-in themes. After extraction, the app selects the bundled theme for preview and waits for the user to click **应用主题** (Apply).

[Art credits](CREDITS.md) · [Feedback](https://github.com/chenggong0306/CherryCursor/issues/new/choose)
