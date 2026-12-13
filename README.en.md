<p align="center"><img src="assets/icon.svg" width="160" alt="VDeskNum logo"></p>

# VDeskNum

[日本語](README.md) | **English** | [やさしい にほんご](README.easy-ja.md)

A tiny tool that shows **which virtual desktop you are on** in the Windows 11 system tray.

- Shows the current desktop number in large digits, with a bar underneath showing where you are among all desktops
- Two display styles: "number + position bar" (default) or "fraction" (e.g. `3/8`)
- Font and text size can be changed
- Hover over the icon to see a tooltip such as `仮想デスクトップ 3 / 8` (virtual desktop 3 of 8)
- No switch notifications or other extras

It does not use any undocumented COM APIs. It only reads the registry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops`, etc.), so it is unlikely to break after Windows updates.

> **Note:** The menus and tooltip are currently in Japanese only. The table below gives English translations.

## Usage

1. Download `VDeskNum-v<version>.zip` from [Releases](../../releases) and extract it
2. Run it, and the settings window opens. Adjust the settings while watching the preview, then click 「この設定で起動」 (Start with these settings) to put it in the system tray. 「起動しない」 (Don't start) quits without doing anything
3. To change settings later, right-click the tray icon → 「設定...」 (Settings...), or double-click the icon. Running the exe again also opens the window
4. To quit, right-click the icon → 「終了」 (Exit)

> The exe is not code-signed, so SmartScreen may show a warning the first time. Click "More info" → "Run anyway" to start it.
>
> You can check that the downloaded zip has not been tampered with by comparing it with the SHA256 hash shown on the release page (PowerShell):
>
> ```powershell
> Get-FileHash .\VDeskNum-v1.0.0.zip -Algorithm SHA256
> ```

### Settings

The settings window has these options. The preview shows the actual icon for the desktop you are on now. Settings are saved in `HKCU\Software\VDeskNum` and kept the next time you start the app.

| Item (Japanese) | English | Description |
|---|---|---|
| 表示形式 | Display style | 「番号＋位置バー」 number + position bar (default) / 「分数（3/8）」 fraction |
| フォント | Font | Font family and style (bold/italic) for the digits (the size in the dialog is ignored) |
| 文字サイズ | Text size | 100% (fills the icon) down to 60% |
| ログイン時に自動起動する | Start at login | Turn on/off (adds an entry to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`; no admin rights needed) |

With up to 10 desktops, the bar is split into segments; with 11 or more, a marker moves along a single bar.

#### For reference: what if you open 42 desktops?

These are the actual 32px icons, scaled up 4x. Two-digit numbers shrink automatically to fit, and the bar switches to a moving marker.

![Example with 42 desktops](assets/example-42.png)

### Always show the icon

Windows 11 hides new tray icons behind the "^" overflow. To keep it visible:

1. Open Settings (`Win + I`)
2. Go to Personalization → Taskbar
3. Expand "Other system tray icons"
4. Turn VDeskNum on

### Start at login

Turn on 「ログイン時に自動起動する」 (Start at login) in the settings window. At login the app goes straight to the system tray without showing the settings window.
If you move the exe somewhere else, run it from the new location and turn the option on again to update the path.
If you stop using the tool, turn the option off before deleting the exe so no startup entry is left behind. To also remove the display settings, delete `HKCU\Software\VDeskNum` with Registry Editor.

## Building from source

No .NET SDK is needed. The C# compiler (csc) that ships with Windows is enough.

Command Prompt / PowerShell:

```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe -target:winexe -codepage:65001 -win32icon:VDeskNum.ico -out:VDeskNum.exe VDeskNum.cs
```

Git Bash:

```bash
/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe -target:winexe -codepage:65001 -win32icon:VDeskNum.ico -out:VDeskNum.exe VDeskNum.cs
```

## Releasing (for maintainers)

1. Update `AssemblyVersion` / `AssemblyFileVersion` / `AssemblyInformationalVersion` at the top of `VDeskNum.cs` and merge to main
2. Push a tag with the same version. GitHub Actions builds the exe and attaches `VDeskNum-<tag>.zip` (exe, LICENSE and READMEs) plus its SHA256 to a release (the build fails if the tag and the source version differ). If you already created the release in the GitHub UI, only the zip is attached and the notes are left as they are

The build artifact zip is also named with this version, e.g. `VDeskNum-v1.0.0`.

- A version containing `-`, such as `v1.0.0-beta.1`, is published as a pre-release (`AssemblyVersion` / `AssemblyFileVersion` must be numeric, so keep them at `1.0.0.0`)
- If `release-notes/<tag>.md` exists, its content is used as the release notes

```bash
git tag v1.0.0
git push origin v1.0.0
```

## Requirements

- Windows 11 (tested)
- Windows 10 has not been tested. It may work, but it is not supported.

## License

[MIT License](LICENSE)
