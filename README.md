<img src="assets/icon.png" width="72" alt="Wiggle">

# Wiggle

**Shake to find your cursor.** · [简体中文](README.zh-CN.md)

Lost your pointer between monitors? Quickly move the mouse back and forth twice. A bold arrow grows at the tip of your cursor and fades away when you stop. You can click straight through it.

## Run on Windows

Use 64-bit Windows 10 (1703 or later) or Windows 11 with .NET Framework 4.8. From a PowerShell prompt in the project folder, run

```powershell
.\build.ps1
.\bin\Wiggle.exe
```

The build uses the .NET Framework compiler and runs seven gesture tests. No package downloads are needed. You can move the resulting executable to a permanent folder before enabling startup.

## Tune the gesture

Double-click the tray icon to preview the animation. Right-click for settings in English or Simplified Chinese.

| To do this | Choose |
| --- | --- |
| Trigger with smaller wrist movements | Sensitivity → High |
| Reduce unwanted triggers | Sensitivity → Low |
| Adjust the arrow size | Magnification → 2×, 2.5×, 3× (default), 4× or 5× |
| Change the pointer look | Pointer style → Bold arrow, Neon glow or Pulse ring |
| Turn breathing on or off | Breathing effect |
| Keep the selected size constant | Turn off Scale with shake intensity |
| Keep the arrow facing its normal direction at screen edges | Turn off Flip arrow near screen edges |
| Temporarily disable shake detection | Pause detection |
| Run quietly after signing in | Start at sign-in |

Wiggle ignores dragging and quick one-way movements. Faster, stronger shakes make the arrow grow larger, up to the selected magnification. Near a monitor edge, it flips the arrow inward and reduces its size when needed to keep it visible. While the animation is active, it temporarily replaces the standard Windows system cursors so only the enlarged arrow is visible. The current cursor scheme is reloaded when the animation ends or Wiggle exits. If Wiggle is interrupted, the next launch restores the scheme.

## Privacy and removal

Wiggle processes pointer movement locally. It saves sensitivity, magnification, pointer style and animation settings in `%LOCALAPPDATA%\Wiggle\settings.txt`. There is no telemetry. To remove it, turn off **Start at sign-in**, choose **Quit**, and delete the executable and settings file.

## Contributing

Run `build.ps1` before submitting changes. For gesture bugs, please include display scaling, monitor layout and a short description of the movement that triggered the issue.

[MIT license](LICENSE)
