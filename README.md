# slowtrip

[![CI](https://github.com/Ugravis/slowtrip-csharp/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/Ugravis/slowtrip-csharp/actions/workflows/ci.yml)

Game in C# — SDL3, SDL_GPU, Jolt. Target: stable 60 fps on desktop.

## Build

Requires the .NET 10 SDK (see `global.json`).

```sh
dotnet build Slowtrip.slnx
dotnet test --solution Slowtrip.slnx
dotnet run --project src/Slowtrip.App
```

Daily builds run on the JIT. NativeAOT is only used for releases:

```sh
dotnet publish src/Slowtrip.App -c Release -r <rid>   # linux-x64, win-x64, osx-arm64
```

## Layout

| Path | Role |
|---|---|
| `src/Slowtrip.Sim` | Simulation. No reference to rendering, SDL or UI. Testable headless. |
| `src/Slowtrip.App` | Entry point, windowing, rendering. |
| `tests/` | Unit tests (xUnit v3). |

## Workflow

Gitflow + Conventional Commits.

- `feature/*`, `fix/*` → PR into `develop`
- `release/x.y.z`, `hotfix/*` → PR into `main`, then back into `develop`
- Tag `vX.Y.Z` on `main` → NativeAOT release (Linux, Windows, macOS)

CI: Linux on every PR. macOS and Windows on `main` only.

## License

[MIT](LICENSE)
