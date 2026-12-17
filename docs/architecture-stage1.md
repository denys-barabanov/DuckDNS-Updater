# Stage 1 architecture

Status: draft, 2026-12-17. Decisions are recorded as they are made; open ones are listed in section 3.

Requirements: [requirements.md](requirements.md), stage 1 in section 3.

## 1. Order of work

**Decision (2026-12-17):** freeze the .NET Framework 4.8 baseline as it is, retarget to .NET 10, and only then move logic out of the forms.

1. **Freeze the baseline.** CI builds the 4.8 baseline and runs the characterization tests. An annotated tag marks the commit as the original application with its tests, not developed further.
2. **Retarget to .NET 10** with an SDK-style project and no change in logic. The same characterization tests pass, and the manual checklist (`manual-checklist.md`) is run again.
3. **Move logic out of the forms** by mechanical refactoring with no change in behavior (interval parsing, choice of the bound address), then cover it with tests.
4. **Extract the core library** without UI dependencies. The tests do not change.
5. **Fix the defects**, one per commit, each changing the test that pinned it.
6. **New behavior:** `HttpClient` and async network calls, FR-12, FR-13.

Each step is its own set of commits, so a failure has one cause.

### Why the retarget comes before moving logic out of the forms

- **The baseline stays the original.** The tag is a point of comparison. Moving logic out first would put changed code under it, and the original application is not developed on 4.8; the only change allowed there is `InternalsVisibleTo` for the tests.
- **The retarget risk is where the tests already are.** A runtime change mostly affects networking, encodings, file paths and serialization, which the characterization tests cover. The logic inside the forms is simple (`int.Parse` with a multiplier, a choice in a list) and hardly depends on the runtime.
- **The forms are already pinned on 4.8** by the manual checklist (29 items, including M-08 on the interval). Running it again after the retarget compares what the forms do.
- **One change at a time.** If step 2 breaks something, the retarget is the only cause.

Accepted risk: a change in form logic caused by the retarget is caught by the manual checklist, not by an automated test.

## 2. Decisions

| # | Topic | Decision |
|---|---|---|
| A-1 | Order of work | Section 1 |
| A-2 | CI for the 4.8 baseline | `.github/workflows/ci.yml`, one job on `windows-latest`: the application is built with MSBuild (`dotnet build` fails on its `.resx` files), the tests with the .NET 10 SDK (they use C# 14, which the Visual Studio MSBuild on the runner may not support), then `dotnet test --no-build`. A 15-minute job timeout, because a bound request can hang (D-9). The workflow runs on every push to `main` and every pull request. The built application is uploaded as a workflow artifact, not as a release, and only on a manual run (`workflow_dispatch`). Coverage comes after the retarget. |

## 3. Open decisions

- Name of the baseline tag. Protected tags cannot be moved or deleted, so choose it once.
- Interval upper limit (D-2): the WinForms `Timer.Interval` is `int` milliseconds.
- `verbose=true` and response parsing (FR-13).
- Tray tooltip for several domains (FR-13).
- Request timeout and the D-9 fix.
- D-10: fix in stage 1 or leave it to the Avalonia GUI; recheck after the retarget.
- CI after the retarget: `dotnet test` on Windows and Linux, coverlet with ReportGenerator, Dependabot, CodeQL.
