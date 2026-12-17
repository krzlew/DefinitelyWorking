# DefinitelyWorking

A ~9 KB Windows tray app that keeps your machine from looking idle: no Slack/Teams
"away" status, no screen blanking, no sleep. No installer, no dependencies.

## Use

1. Download `DefinitelyWorking.exe` from the [latest release](../../releases).
2. Run it. A green dot appears in the system tray — that's the whole UI.

| Action | Effect |
| --- | --- |
| Right-click → **Active**, or double-click the icon | Pause / resume (grey dot = paused) |
| Hover | Current state and seconds idle |
| Right-click → **Exit** | Quit and release the power hold |

Only one instance runs at a time. To start it at logon, press `Win+R`, run
`shell:startup`, and put a shortcut to the exe in that folder.

## How it works

| Problem | Fix |
| --- | --- |
| Slack/Teams marks you *away* | A zero-distance mouse move via `SendInput`, which resets the idle timer they read through `GetLastInputInfo` |
| Screen turns off / PC sleeps | `SetThreadExecutionState(ES_CONTINUOUS \| ES_DISPLAY_REQUIRED \| ES_SYSTEM_REQUIRED)` |

Every 10 s the app checks how long you've been idle, and only nudges past 55 s. While
you're working it does nothing. The nudge doesn't move the cursor and sends no
keystrokes, so nothing shows up in terminals or other apps.

## Tuning

Constants at the top of `DefinitelyWorkingContext` in `DefinitelyWorking.cs`:

```csharp
private const int IdleThresholdSeconds = 55;   // how idle before nudging
private const int TickIntervalSeconds = 10;    // how often to check
```

55 s stays well under Teams' ~5 min and Slack's ~10 min away timers.

## Verifying

Power hold — in an elevated PowerShell, run `powercfg /requests`. `DISPLAY:` and
`SYSTEM:` should list `DefinitelyWorking.exe`, and the entries disappear when paused.

Idle nudge — leave the machine alone and poll the idle counter:

```powershell
Add-Type @"
using System;using System.Runtime.InteropServices;
[StructLayout(LayoutKind.Sequential)] public struct LII{public uint cbSize;public uint dwTime;}
public class Idle{
  [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LII l);
  public static uint Ms(){ LII l=new LII(); l.cbSize=(uint)Marshal.SizeOf(typeof(LII));
    GetLastInputInfo(ref l); return unchecked((uint)Environment.TickCount - l.dwTime);}
}
"@
while($true){ "idle = $([Idle]::Ms()) ms"; Start-Sleep -Seconds 5 }
```

It should climb to ~55 s, drop to near zero, and repeat. When paused it keeps climbing.

## Caveat

While active, the workstation won't auto-lock, since Windows never sees you as idle. If
your employer requires auto-lock, keep that in mind.

## Build

Uses the `csc.exe` that ships with .NET Framework 4.x — no SDK needed:

```bash
bash build.sh    # from WSL
build.cmd        # from Windows
```

`DefinitelyWorking.csproj` is for CI: the .NET SDK cross-builds the same `net48` target
on Linux via `Microsoft.NETFramework.ReferenceAssemblies`.

## Release

Push a `v*` tag and `.github/workflows/release.yml` builds the exe and attaches it to a
GitHub release:

```bash
git tag v1.0.1 && git push origin v1.0.1
```
