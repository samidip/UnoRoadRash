# UnoRoadRash

A retro pseudo-3D motorcycle combat racer inspired by the classic *Road Rash*, built with [Uno Platform](https://platform.uno) and C#. Race seven rivals down a winding coastal road, kick them off their bikes, and try not to wipe out before the finish line.

## Features

- Classic segment-based pseudo-3D road with eased curves, hills and roadside scenery
- Seven AI rivals with their own skill levels, lane changes and attacks
- Kick combat, health, crashes and knock-back
- Countdown, live standings, pause menu and results screen
- Everything is drawn with SkiaSharp on Uno Platform's Skia renderer

## Project layout

```
UnoRoadRash/
├── Game/            Race simulation: RaceEngine (physics, AI, combat), Racer, Track
├── Rendering/       RoadCanvas (pseudo-3D projection) and Painter (bikes, scenery, HUD drawing)
├── ViewModels/      GameViewModel: screens, input mapping, game state
├── Themes/          XAML styles for the menus and HUD
├── MainPage.xaml    Game page and frame loop (CompositionTarget.Rendering)
└── Platforms/       Desktop entry point
```

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Uno Platform tooling is optional; the `Uno.Sdk` (pinned in `global.json`) is restored automatically from NuGet.
  Run [`uno-check`](https://platform.uno/docs/articles/external/uno.check/doc/using-uno-check.html) if you hit environment issues.

## How to run

From the repository root:

```bash
dotnet run --project UnoRoadRash/UnoRoadRash.csproj -f net10.0-desktop
```

Or open `UnoRoadRash.sln` in Visual Studio, Rider or VS Code (with the Uno Platform extension) and run the **UnoRoadRash (Desktop)** target.

The app targets `net10.0-desktop`, so it runs on Windows, macOS and Linux.

## Controls

| Key | Action |
| --- | --- |
| ← / → | Steer |
| ↓ | Brake (throttle is automatic) |
| Z or A | Kick left |
| X or D | Kick right |
| Enter | Start race / resume |
| Esc, P or Space | Pause / resume |
| Q (while paused) | Quit to menu |
