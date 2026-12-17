# DefinitelyWorking

A ~9 KB Windows tray app that stops your machine from *looking* idle: no Slack/Teams
"away" status, no screen blanking, no sleep.

No installer, no dependencies, no .NET SDK — it compiles with the C# compiler that
already ships with every Windows install.

## How it works

Two independent mechanisms, because they solve different halves of the problem:

| Problem | Mechanism |
| --- | --- |
| Slack/Teams marks you *away* | A synthetic zero-distance mouse move via `SendInput`, which resets the OS idle timer that chat apps poll through `GetLastInputInfo` |
| Screen turns off / PC sleeps | `SetThreadExecutionState(ES_CONTINUOUS \| ES_DISPLAY_REQUIRED \| ES_SYSTEM_REQUIRED)` |

The power API is invisible to Slack, and the input nudge wouldn't state your intent to the
power manager — so both are needed.

**The nudge only fires when you are genuinely idle.** Every 10 s the app asks the OS how
long since the last real input; only past 55 s does it send a nudge. Since `SendInput`
itself resets that counter, the next nudge can't happen for another 55 s. While you're
actually typing or dragging, the app does nothing at all.

The nudge is a relative mouse move of `0, 0`: it counts as input, but the cursor
doesn't move and nothing reaches the focused window. Earlier versions pressed `F15`
instead, which Windows Terminal forwards as an escape sequence — shells that don't bind
it would print a stray `~`.

## Download

Grab `DefinitelyWorking.exe` from the [latest release](../../releases) — nothing to install.

## Build

From WSL:

```bash
bash build.sh
```

From Windows:

```cmd
build.cmd
```

Both invoke the `csc.exe` bundled with .NET Framework 4.x and produce `DefinitelyWorking.exe`
next to the source. No SDK, no NuGet, no project file involved.

`DefinitelyWorking.csproj` exists only for CI, where the .NET SDK cross-builds the same `net48`
target on Linux using the `Microsoft.NETFramework.ReferenceAssemblies` package. Both
routes use the same Roslyn compiler and produce an identically sized binary.

## Releasing

`.github/workflows/release.yml` builds and publishes on any `v*` tag:

```bash
git tag v1.0.0
git push origin v1.0.0
```

The workflow cross-builds the `net48` target with the .NET SDK on `ubuntu-latest`,
creates a GitHub release, and attaches `DefinitelyWorking.exe`.

## Use

Run `DefinitelyWorking.exe`. A green dot appears in the system tray — that's the whole UI.

- **Right-click → Active** toggles it on/off (grey dot = paused)
- **Double-click** the icon does the same
- **Hover** shows current state and seconds idle
- **Right-click → Exit** quits and releases the power hold

It starts active. Only one instance can run at a time; launching a second exits silently.

To launch it at logon, press `Win+R`, run `shell:startup`, and drop a shortcut to
`DefinitelyWorking.exe` in the folder that opens.

## Tuning

Two constants at the top of `DefinitelyWorkingContext` in `DefinitelyWorking.cs`:

```csharp
private const int IdleThresholdSeconds = 55;   // how idle before nudging
private const int TickIntervalSeconds = 10;    // how often to check
```

55 s sits comfortably under Teams' ~5 min and Slack's ~10 min away timers. Rebuild after
changing.

## Verifying it works

Check the power hold from an **elevated** PowerShell:

```
powercfg /requests
```

`DISPLAY:` and `SYSTEM:` should each list `[PROCESS] \Device\...\DefinitelyWorking.exe`. Pause the
app from the tray menu and re-run — both entries should disappear.

Check the nudge by leaving the machine alone and polling the OS idle counter:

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

The value should climb to ~55 s, snap back to near zero, and repeat — never exceeding
~65 s. Pause the app and it should climb past two minutes unbounded.

## Caveat

While active, your workstation will not auto-lock, because Windows sees continuous input.
That is the unavoidable consequence of defeating idle detection. If your employer's policy
mandates auto-lock, be aware of the conflict.
