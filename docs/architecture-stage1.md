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
| A-3 | Retarget to .NET 10 (step 2) | See below |
| A-4 | Test coverage in CI | See below |

### A-3. Retarget to .NET 10

**Decision (2026-12-17).**

1. **Two commits.** First the project becomes SDK-style while still targeting `net48`; then only `TargetFramework` changes to `net10.0-windows`. Each commit has one possible cause of failure. The `baseline-net48` tag is not touched.
2. **Binary resources.** Some `.resx` files hold binary-serialized images, which the .NET SDK cannot embed as is (MSB3822/MSB3823). The project sets `GenerateResourceUsePreserializedResources`, the documented way; the `.resx` files and the forms stay unchanged. On `net48` this needs the `System.Resources.Extensions` package (10.0.16); on .NET 10 it is part of the Windows Desktop framework, so the package is dropped with the retarget (NuGet warning NU1510).
3. **The original code is not edited.** The obsolete `WebClient`/`HttpWebRequest` warning SYSLIB0014 is suppressed in the project until step 6 replaces them. `Properties/AssemblyInfo.cs` stays; the SDK generates only the attributes it does not hold, among them `SupportedOSPlatform("windows")`, without which CA1416 flags every WinForms call. Nullable and implicit usings are off: NFR-1 applies to new code.
4. **`Properties/Settings.settings`** is not used by the code. Its generated class compiles on .NET 10 without an extra package, because the Windows Desktop framework includes `System.Configuration.ConfigurationManager`. Removing the unused files is a separate clean-up later.
5. **Tests move to `net10.0-windows`** with the application; the 4.8 run stays at the tag. If a test fails because of the runtime, the default is to keep the old behavior by changing the application. If the change in behavior is accepted on purpose, the test changes in a commit of its own, with a row in the change log of `requirements.md`. A test is never adjusted silently to a new result.
6. **CI** builds the application and the tests with `dotnet build`; Visual Studio MSBuild is no longer needed. One job on `windows-latest` for now.

After the retarget the manual checklist is run again in a new ".NET 10" column.

### A-4. Test coverage in CI

**Decision (2026-12-17).**

1. **Collector: `Microsoft.Testing.Extensions.CodeCoverage`.** The tests run on Microsoft.Testing.Platform (`global.json`), where the VSTest-based `coverlet.collector` does not work. Microsoft's extension uses the same engine as `dotnet-coverage`, which measured the 4.8 baseline, so the numbers stay comparable. Output: Cobertura XML.
2. **Report: ReportGenerator**, pinned as a local dotnet tool (`dotnet-tools.json`), so CI and a local run use the same version and no third-party action is needed. The summary goes to the job summary of the run; the HTML report (classes, lines, risk hotspots with the CRAP score) is a workflow artifact kept 14 days. A green push to `main` also publishes it on GitHub Pages under `/coverage/`, next to a short project page kept in `pages/`, so the last report is always at one address (https://denys-barabanov.github.io/DuckDNS-Updater/coverage/); its title names the commit. Pull requests do not publish, and a failed run leaves the previous report in place. There is no history of reports for now.
3. **What is counted:** the application assembly only, without the generated `*.Designer.cs` files. The forms stay in the number at 0 %, by design: the manual checklist covers them.
4. **No threshold and no external service.** Characterization tests make the number grow unevenly, and a gate would only invite tests written for the number. Codecov or Coveralls with a badge can come later.

First result on .NET 10: `DDns` 96.9 %, `DSON` 82.5 %, the assembly 34.2 % of lines. The 4.8 baseline measured 97.7 % and 77.5 %; the difference comes from the compiler and the runtime, not from the tests, which did not change.

## 3. Open decisions

- Interval upper limit (D-2): the WinForms `Timer.Interval` is `int` milliseconds.
- `verbose=true` and response parsing (FR-13).
- Tray tooltip for several domains (FR-13).
- Request timeout and the D-9 fix.
- D-10: fix in stage 1 or leave it to the Avalonia GUI; recheck after the retarget.
- CI after the retarget: tests on Linux once the core is extracted (the WinForms project builds only on Windows), Dependabot, CodeQL. Coverage: A-4.
