# slowtrip

[![CI](https://github.com/Ugravis/slowtrip-csharp/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/Ugravis/slowtrip-csharp/actions/workflows/ci.yml)

Game in C# — SDL3, SDL_GPU, Jolt. Target: stable 60 fps on desktop.

## Build

Requires the .NET 10 SDK (see `global.json`).

```sh
dotnet build Slowtrip.slnx
dotnet test --solution Slowtrip.slnx
dotnet run --project src/Slowtrip.App
dotnet run --project src/Slowtrip.App -- --benchmark 10   # uncapped, prints frame stats
```

Each launch uses a random terrain seed (shown in the dev panel); pass `--seed <n>` to reproduce one.

Controls: the mouse is captured at start and moving it looks around. Esc frees the cursor;
while free, left-drag looks around (the cursor stays put) and a plain left click (outside the UI)
captures it again. Cmd (macOS) / Ctrl with + / - / 0 zooms the UI in, out, or back to 100%.
WASD moves horizontally, Space up, C down, Shift to boost, mouse wheel for speed,
F1 to cycle the performance overlay (compact FPS and frame-time graph by default, full, hidden), F2 the dev panel (terrain seed, biome parameters, regenerate, view), F4 to cycle terrain views (normal, biomes, altitude, slope), F5 to toggle contour lines, F3 to toggle chunk borders and info (or start with `--chunks`). F6 (or Camera mode in the Quick actions panel, top right) switches between Fly and Map cameras: Map shows the whole map from above without fog; drag orbits, shift + drag or right drag pans, wheel zooms. Map (Quick actions panel, or start with `--map world|lab`) switches between World (procedural relief) and Lab (flat grey floor with a 1 m grid, red X and blue Z axes through the centre). Both share the 6 x 6 m flat spawn at the map centre, outlined in white, with a 1.80 m reference mannequin near its front (+Z) edge. Maps are independent: each keeps its terrain, props and camera poses while the other is shown (frozen, not simulated); a map is generated on its first visit.
Close the window (Cmd+Q / Alt+F4) to quit.

### Shaders

Shaders are written in HLSL (`src/Slowtrip.Render/Shaders`) and compiled to SPIR-V and MSL.
Compiled outputs are committed, so a normal build needs no shader toolchain. After editing a shader:

```sh
brew install glslang spirv-cross   # once
./scripts/compile-shaders.sh
```

Daily builds run on the JIT. NativeAOT is only used for releases:

```sh
dotnet publish src/Slowtrip.App -c Release -r <rid>   # linux-x64, win-x64, osx-arm64
```

## Layout

| Path | Role |
|---|---|
| `src/Slowtrip.Sim` | Simulation. No reference to rendering, SDL or UI. Testable headless. |
| `src/Slowtrip.Render` | SDL_GPU rendering (terrain, Dear ImGui). Reads sim state, never writes it. |
| `src/Slowtrip.App` | Entry point, window, main loop, input, debug overlay. |
| `tests/` | Unit tests (xUnit v3). |

## Workflow

Gitflow + Conventional Commits.

- `feature/*`, `fix/*` → PR into `develop`
- `release/x.y.z`, `hotfix/*` → PR into `main`, then back into `develop`
- Tag `vX.Y.Z` on `main` → NativeAOT release (Linux, Windows, macOS)

CI: Linux on every PR. macOS and Windows on `main` only.

## License

[MIT](LICENSE)
