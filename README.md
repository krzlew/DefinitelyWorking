# AntiIdle

A ~9 KB Windows tray app that stops your machine from *looking* idle: no Slack/Teams
"away" status, no screen blanking, no sleep.

No installer, no dependencies, no .NET SDK — it compiles with the C# compiler that
already ships with every Windows install.

## How it works

Two independent mechanisms, because they solve different halves of the problem:

| Problem | Mechanism |
| --- | --- |
| Slack/Teams marks you *away* | A synthetic `F15` keystroke via `SendInput`, which resets the OS idle timer that chat apps poll through `GetLastInputInfo` |
| Screen turns off / PC sleeps | `SetThreadExecutionState(ES_CONTINUOUS \| ES_DISPLAY_REQUIRED \| ES_SYSTEM_REQUIRED)` |

The power API is invisible to Slack, and the keystroke wouldn't state your intent to the
power manager — so both are needed.

**The nudge only fires when you are genuinely idle.** Every 10 s the app asks the OS how
long since the last real input; only past 55 s does it send a keystroke. Since `SendInput`
itself resets that counter, the next nudge can't happen for another 55 s. While you're
actually typing or dragging, the app does nothing at all.

`F15` is used because it's addressable by the keyboard API but exists on no physical
keyboard, so essentially nothing is bound to it. Mouse movement was avoided (it breaks
drags and precision work) as was Scroll Lock (visible toggle state and a keyboard LED).

## Build

From WSL:

```bash
bash build.sh
```

From Windows:

```cmd
build.cmd
```

Both produce `AntiIdle.exe` next to the source.

## Use

Run `AntiIdle.exe`. A green dot appears in the system tray — that's the whole UI.

- **Right-click → Active** toggles it on/off (grey dot = paused)
- **Double-click** the icon does the same
- **Hover** shows current state and seconds idle
- **Right-click → Exit** quits and releases the power hold

It starts active. Only one instance can run at a time; launching a second exits silently.

To launch it at logon, press `Win+R`, run `shell:startup`, and drop a shortcut to
`AntiIdle.exe` in the folder that opens.

## Tuning

Two constants at the top of `AntiIdleContext` in `AntiIdle.cs`:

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

`DISPLAY:` and `SYSTEM:` should each list `[PROCESS] \Device\...\AntiIdle.exe`. Pause the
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
