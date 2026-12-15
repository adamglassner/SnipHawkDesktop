# SnipHawk Desktop end-to-end test: types abbreviations into Notepad like a person would and reads back the text.
param([string]$Exe = 'dist\SnipHawkDesktop.exe')
$ErrorActionPreference = 'Stop'

Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class K {
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, StringBuilder l);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
  public static void Tap(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); System.Threading.Thread.Sleep(25); }
  public static void Word(string s) { foreach (char c in s.ToUpperInvariant()) { if (c == ';') Tap(0xBA); else Tap((byte)c); } }
  public static void ShiftSpace() { keybd_event(0x10, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(30); Tap(0x20); keybd_event(0x10, 0, 2, UIntPtr.Zero); }
  public static string Text(IntPtr edit) {
    int len = (int)SendMessage(edit, 0x000E, IntPtr.Zero, IntPtr.Zero);
    var sb = new StringBuilder(len + 2); SendMessage(edit, 0x000D, (IntPtr)(len + 1), sb); return sb.ToString();
  }
}
'@

$data = Join-Path $env:RUNNER_TEMP 'shd-e2e'
New-Item -ItemType Directory -Force $data | Out-Null
$env:SNIPHAWK_DESKTOP_DATA = $data
$sample = Join-Path $data 'sample.json'
Copy-Item src/SnipHawkDesktop/Assets/sample.json $sample
'[{"id":"d_test1","name":"lcl","body":"Made on this PC"}]' | Set-Content (Join-Path $data 'my-snippets.json')
@{ Source = 'file'; SourceFile = $sample; StartWithWindows = $false; SkipBrowsers = $true; TrayTipShown = $true } | ConvertTo-Json | Set-Content (Join-Path $data 'settings.json')

$app = Start-Process $Exe -ArgumentList '--hidden' -PassThru
Start-Sleep -Seconds 5
$np = Start-Process notepad -PassThru
Start-Sleep -Seconds 3
$np.Refresh()
[K]::SetForegroundWindow($np.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 600

[K]::Word('brb'); [K]::ShiftSpace(); Start-Sleep -Milliseconds 1200
[K]::Tap(0x0D)
[K]::Word(';ty'); [K]::Tap(0x20); Start-Sleep -Milliseconds 1200
[K]::Tap(0x0D)
[K]::Word('sig'); [K]::ShiftSpace(); Start-Sleep -Milliseconds 1800
[K]::Tap(0x0D)
[K]::Word('lcl'); [K]::ShiftSpace(); Start-Sleep -Milliseconds 1200

$edit = [K]::FindWindowEx($np.MainWindowHandle, [IntPtr]::Zero, 'Edit', $null)
if ($edit -eq [IntPtr]::Zero) { $edit = [K]::FindWindowEx($np.MainWindowHandle, [IntPtr]::Zero, 'RichEditD2DPT', $null) }
$text = [K]::Text($edit)
Write-Host "Notepad says:`n$text"
Get-Content (Join-Path $data 'sniphawk-desktop.log') -ErrorAction SilentlyContinue | Write-Host

try {
  Add-Type -AssemblyName System.Windows.Forms, System.Drawing
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  New-Item -ItemType Directory -Force screenshots | Out-Null
  $bmp.Save('screenshots/e2e-notepad.png')
} catch { Write-Host "No screenshot: $_" }

Stop-Process -Id $np.Id -Force -ErrorAction SilentlyContinue
Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue

$expected = "Be right back!`r`nThank you! `r`nThanks,`r`nPat Example`r`nAnalyst`r`nMade on this PC"
$ok = $text -eq $expected
"## End-to-end (Notepad)`n- Result: $(if ($ok) { 'PASS' } else { 'FAIL' })`n``````n$text`n``````" >> $env:GITHUB_STEP_SUMMARY
if (-not $ok) { Write-Host "::error::Notepad text didn't match. Expected:`n$expected"; exit 1 }
Write-Host 'End-to-end PASS'
