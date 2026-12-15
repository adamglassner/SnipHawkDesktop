# SnipHawk Desktop

Your [SnipHawk](https://github.com/adamglassner/SnipHawk) snippets in every Windows app: Outlook, Teams, Word, Notepad and the rest. By Bytehawk Studio.

Type an abbreviation, then press **Shift+Space** (or the key you use in the SnipHawk extension), and SnipHawk Desktop puts the full text in.

## Features

| | |
|---|---|
| **Same snippets as the extension** | In SnipHawk (in your browser), open Settings and turn on **Keep SnipHawk Desktop up to date**. SnipHawk Desktop reads the file it keeps in `Downloads\SnipHawk backups` and picks up changes within a few seconds. Or choose any SnipHawk backup file. |
| **Same macros** | SnipHawk Desktop runs the extension's own macro engine, so dates and time zones, business days and holidays, fill-in forms, My info, clipboard (and older copies with `[[%p2]]`), counters, unit conversions, math, `[[%c]]` and `[[%tab]]` all work the same. |
| **Formatted snippets** | Formatted signatures keep their fonts, colors and bold in Outlook, Word, Teams and other apps that take formatting; plain apps get plain text. |
| **Expand as you type** | Snippets marked "Expand without the hotkey" in SnipHawk go in when you type a space or punctuation after them. |
| **Snippet picker** | Ctrl+Shift+Space opens a search box by your cursor in any app. |
| **Plays nicely with the extension** | Chrome, Edge and Firefox are left to the extension (you can change that). |
| **On your terms** | Pause for an hour, turn it off, or turn it off in apps you choose. Starts with Windows (optional) and lives by the clock. |
| **Private** | Only the last few characters you type are kept, in memory, to spot abbreviations. Nothing is saved or sent anywhere. |

## Install

Get it from the **Bytehawk Studio Launcher**, or download `SnipHawkDesktop-<version>-win-x64.zip` from [Releases](../../releases), unzip it and run `SnipHawkDesktop.exe`. Windows 10 or 11, 64-bit.

## Building

```powershell
dotnet publish src/SnipHawkDesktop/SnipHawkDesktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

`src/SnipHawkDesktop/js` holds copies of SnipHawk's `core.js` and `extras.js`; copy them from the extension when macros change.

Pushing to `main` builds, runs the self-test, takes screenshots, runs an end-to-end test in Notepad, and (when the version in the `.csproj` is new) publishes a GitHub release.

© Bytehawk Studio
