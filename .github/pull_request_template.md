## What

<!-- What does this PR change? -->

## Why

<!-- Link issue: Closes #123 -->

## Type

- [ ] feat
- [ ] fix
- [ ] perf
- [ ] refactor
- [ ] docs / test / ci / build / chore

## Checklist

- [ ] PR title follows Conventional Commits (`feat(sim): ...`)
- [ ] Targets `develop` (or `main` for `release/*` / `hotfix/*`)
- [ ] Tests added or updated
- [ ] No allocation in the game loop (structs, `Span<T>`, pools)
- [ ] `Slowtrip.Sim` references no rendering, SDL or UI code
- [ ] Perf impact measured if touching a hot path (frame time before/after)
