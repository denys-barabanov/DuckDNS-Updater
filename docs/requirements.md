# DuckDNS Updater: requirements

Status: accepted, 2026-12-17.

These requirements are a working baseline, not a contract. Any item may be revised as the work shows what is needed:

- A revision changes the item in place and adds a row to the change log (section 11) with the date, the item and the reason. Decisions are not rewritten silently.
- Items for stages 2 and 3 are preliminary. They are reviewed at the start of that stage's architecture phase.
- Items for the current stage change only by an explicit decision, not as a side effect of implementation.

## 1. Goal

Modernize the abandoned Windows tray client [XWolfOverride/DuckDNS](https://github.com/XWolfOverride/DuckDNS) (C#, WinForms, .NET Framework 4.6.1, last commit 2021-05-01) and grow it into a cross-platform updater for the [Duck DNS](https://www.duckdns.org) dynamic DNS service.

Each stage must be visible in the history and comparable with the original.

## 2. Decisions

| Topic | Decision |
|---|---|
| Name | DuckDNS Updater |
| Repository | Standalone, with the full original commit history; not a GitHub fork |
| License | MIT; the original copyright notice stays, the README credits the original project |
| Framework | .NET 10. The first commit retargets the original to .NET Framework 4.8 only as a buildable baseline for comparison and for the characterization tests (section 3) |
| Final GUI | Avalonia |
| Platforms | Windows and Linux; macOS is experimental (no Mac available for testing) |

## 3. Stages

### Stage 1: modernization without changing the UI
The same WinForms application on .NET 10.

Approach: pin the current behavior with tests first, then change the code.

- Characterization tests are written against the .NET Framework 4.8 baseline. The only change to the application is an `InternalsVisibleTo` attribute, so the tests can reference the application project; the behavior does not change. The tests record what the application does now, including its defects.
- The same tests must pass after the retarget to .NET 10. This is the proof that the retarget changed no behavior.
- Logic that cannot be reached from a test (it lives inside a form) is first moved out by a mechanical refactoring with no change in behavior, and only then tested.
- A defect fix changes the test that pinned the defect in the same commit, so the diff shows the intended change in behavior.
- The forms are not unit-tested; a short manual checklist covers them.

- SDK-style project.
- Update logic, configuration and interval parsing extracted from the forms into a core library without UI dependencies.
- Core library covered by unit tests; no real network calls in tests.
- Defects D-1 to D-5 and D-9 fixed, each with a test.
- CI builds and tests every push (NFR-6).
- The UI and the `DuckDNS.cfg` format stay as they are. The only UI change is the tray tooltip (FR-13).
- The result is tagged.

### Stage 2: console and service
One executable that runs as a console application, a Windows Service or a Linux systemd service, on top of the same core library.

### Stage 3: Avalonia GUI
The Avalonia GUI replaces WinForms.

## 4. Functional requirements

### Existing behavior to keep
- **FR-1** Single-domain mode: domain, token, interval.
- **FR-2** Multi-domain mode with a per-domain IP resolution mode:
  - `Server`: Duck DNS detects the address;
  - `Local`: an address of this computer;
  - `Fixed`: a given address;
  - `Host`: the addresses of another host name;
  - `WebService`: an address returned by a URL **or read from a local file path**.
- **FR-3** Optional per-domain binding of the update request to a local IP address.
- **FR-4** Configurable update URL template.
- **FR-5** Tray icon with OK, updating and error states; error notification; "Update now", settings, exit.
- **FR-6** Interval format `Ns`, `Nm`, `Nh`, `Nd`.
- **FR-7** Both existing `DuckDNS.cfg` formats (v1 line-based, v2 "DSON") can be read.
- **FR-8** Start with the user session.

### New
- **FR-9** (stage 2) Updates run without a logged-in user and survive a reboot.
- **FR-10** (stage 2) The service can be installed and removed from the command line.
- **FR-11** (stage 3) The GUI works on its own or as a front end for the service.
- **FR-12** (stage 1) Update log: the last 50 results with time, domain, outcome and server response, kept in memory by the core library. The request URL is never stored, because it contains the token (NFR-3). Not shown in the stage 1 UI; shown by the console (stage 2) and the GUI (stage 3). Persistence on disk is decided in stage 2.
- **FR-13** (stage 1) Tray tooltip with the current IP and the last update time (upstream #9). This needs `verbose=true` requests, because only then does Duck DNS return the address. The tooltip length is limited; what it shows in multi-domain mode is decided in the architecture.
- **FR-14** (stage 2; UI in stage 3) Separate IPv4 and IPv6 switches per domain. It needs a new configuration field, so it comes with the new configuration storage (NFR-5).

## 5. Non-functional requirements

- **NFR-1** .NET 10, nullable reference types enabled in new code.
- **NFR-2** Network I/O is asynchronous, with timeouts; the UI never blocks.
- **NFR-3** The token never appears in logs or error messages.
- **NFR-4** (stage 2) The token is protected at rest: DPAPI on Windows; on Linux and macOS, file permissions (`0600`, owned by root for the service). A key-ring service is not an option for a service without a logged-in user, and encryption with a key stored next to the file would repeat D-6.
- **NFR-5** (stage 2) The configuration lives in a data folder, not next to the executable: machine-wide for the service (`%ProgramData%`, `/etc`), per-user for the GUI running on its own. An existing `DuckDNS.cfg` next to the executable is read and migrated.
- **NFR-6** (stage 1) CI on GitHub Actions: build and tests. The core library is tested on Windows and Linux, the WinForms project is built on Windows. Release artifacts later.
- **NFR-7** Antivirus false positives are treated as a release risk. Every release is checked on VirusTotal; no packers or self-extracting single-file builds. Code signing is decided before the first release.

## 6. Known defects in the original code

"Code" means found by reading the code; "test" means reproduced on .NET 10; "test 4.8" means reproduced on the .NET Framework 4.8 baseline.

| # | Defect | Evidence |
|---|---|---|
| D-1 | `DDns.Save` scrambles `Token` in memory and restores it only on success. After a failed write, updates use the scrambled token. | code |
| D-2 | The interval is stored as `int` milliseconds, so `25d` and more overflows. | code |
| D-3 | Network calls run on the UI thread with no explicit timeout. | code |
| D-4 | `WebService` mode passes the raw response to `IPAddress.Parse`; a trailing newline throws `FormatException`. | test |
| D-5 | Opening the domain editor while the bound address is absent silently resets the binding to "any". | code |
| D-6 | The token "encryption" is a character substitution, not protection. | code |
| D-7 | Configuration read errors are silently ignored. | code |
| D-8 | `Local` mode publishes the first address returned for the host name, whichever adapter it belongs to (upstream #12). | code, upstream report |
| D-9 | A request bound to a local address (`BindIP`) never completes when that address cannot be used for the connection: the address is not on the machine any more (changed by DHCP, adapter or VPN off), or the update host resolves to IPv6 first while the bound address is IPv4. Most likely the bind callback keeps returning the same address on every retry. Because network calls run on the UI thread (D-3), the application freezes. | test 4.8: no result after 200 s for a missing address; the IPv6 case hung the characterization tests |
| D-10 | At display scaling above 100 % the glyph images on the buttons (title bar ×, -, the settings button, + and - in Settings) keep their pixel size while the buttons grow, so they look tiny. | manual check M-29 on 4.8, 250 % |

D-1 to D-5 and D-9 are fixed in stage 1, each with a test. D-9 goes away with the binding rewrite through `SocketsHttpHandler.ConnectCallback`; its test needs a time limit, because the original code never returns. D-6 and D-7 are fixed in stage 2 together with the new configuration storage. D-8 is deferred, see section 9. D-10: whether it is fixed in stage 1 or left to the Avalonia GUI (stage 3) is decided in the architecture; the retarget to .NET 10 changes the DPI handling of WinForms, so it is checked again after the retarget.

D-2: the interval is stored in `DuckDNS.cfg` as text, so the fix does not change the format. The WinForms `Timer.Interval` is also `int` milliseconds, so the fix needs either a scheduler that does not depend on it or an explicit upper limit; decided in the architecture.

## 7. Migration notes

- `HttpClient` does not support `file://` ("The 'file' scheme is not supported", tested). `WebService` mode needs a separate branch for file paths.
- `WebClient` and `HttpWebRequest` are obsolete (SYSLIB0014). `ServicePoint.BindIPEndPointDelegate` still works on .NET 10 (tested on Linux, loopback). With `HttpClient`, binding has to be implemented through `SocketsHttpHandler.ConnectCallback`.
- Duck DNS detects only IPv4 automatically; IPv6 must be sent explicitly. Sending `ipv6` turns off IPv4 detection, so updating both needs an explicit IPv4 or two requests.
- With `verbose=true`, Duck DNS returns the current addresses and `UPDATED` or `NOCHANGE`.
- `Dns.GetHostEntry` given an IP address string makes a reverse DNS lookup (tested on 4.8). So `Host` mode with an address such as `fe80::1` fails with "No such host is known" when there is no reverse record, and the result depends on the network's DNS. For the same reason the "IP resolution failed" branch of `DDns.Update` has no characterization test: it needs a lookup whose result a test cannot control. Check the behavior on .NET 10 after the retarget; once name resolution is a dependency of the core library, the branch can be tested with a fake.
- Found by the manual checklist after the retarget (M-12, M-13): `Process.Start` with a URL needs `UseShellExecute = true` on .NET, and `Assembly.Location` points at `DuckDNS.dll`, not the `DuckDNS.exe` launcher; use `Environment.ProcessPath` for the path of the executable.

## 8. Upstream issues

| Item | Summary | Plan |
|---|---|---|
| [#12](https://github.com/XWolfOverride/DuckDNS/issues/12) | `Local` mode used a VirtualBox adapter instead of Wi-Fi | Deferred, D-8 |
| [#10](https://github.com/XWolfOverride/DuckDNS/issues/10) | "Failed to update", no details | Not reproducible; FR-12 would help diagnose |
| [#9](https://github.com/XWolfOverride/DuckDNS/issues/9) | Tray tooltip no longer shows the IP | FR-13 |
| [#8](https://github.com/XWolfOverride/DuckDNS/issues/8) | Antivirus false positive | NFR-7 |
| [PR #11](https://github.com/XWolfOverride/DuckDNS/pull/11) | Omits empty `ip` and `ipv6` parameters | Check against the live service; the Duck DNS specification allows omitting them |

Prior work in other forks:
- [mclytar/DuckDNS](https://github.com/mclytar/DuckDNS), branches `develop` and `release-1.1`: Windows Service mode (2018, runs as LocalSystem).
- [shuiruolan/DuckDNS](https://github.com/shuiruolan/DuckDNS): IPv4/IPv6 switches, prefers the IPv6 address with the longest lifetime (2025).

## 9. Open questions

1. `Local` mode (D-8): keep "first address" or let the user select a network interface? Stage 1 keeps the current behavior; decide before changing it.
2. FR-12: keep the update log on disk? Decide in stage 2.
3. NFR-7: code signing, including free options for open-source projects. Decide before the first release.
4. Distribution as packages: a Docker image of the Linux service, packages in GitHub Packages, Linux distribution packages. Look at it in stage 2, together with packaging under NFR-7.
5. Domain name check: the original sends whatever is typed into the URL (spaces, dots, `#`, non-ASCII); for an invalid name Duck DNS most likely answers only "KO", and the user sees "Failed" without a reason. Check the name in the core library (letters, digits and hyphens, a full `name.duckdns.org` reduced to `name` or rejected, surrounding spaces trimmed) and say what is wrong? Stage 1 keeps the current behavior, pinned by the characterization tests; decide in stage 2 or 3. The exact rules of Duck DNS are to be checked against its documentation.

## 10. Out of scope for now

Other dynamic DNS providers, localization, winget publishing.

## 11. Change log

| Date | Item | Change | Reason |
|---|---|---|---|
| 2026-12-17 | FR-12 to FR-14, NFR-4 to NFR-7, section 6 | Proposed items accepted, with stages assigned | Review of the draft |
| 2026-12-17 | Section 2 (Framework), section 3 (stage 1) | Characterization tests on the .NET Framework 4.8 baseline before the retarget | Only tests that pass on both frameworks show that the retarget itself changed no behavior |
| 2026-12-17 | Section 9 | Open question on distribution as packages and Docker images | Keep the idea for stage 2 |
| 2026-12-17 | Section 3 (stage 1) | `InternalsVisibleTo` added to the 4.8 baseline; the tests reference the application project | A project reference tests the real assembly instead of a second compilation of linked source files |
| 2026-12-17 | Sections 3 and 6 | D-9 added and planned for stage 1 | Found while writing the characterization tests; the binding code is rewritten in stage 1 anyway |
| 2026-12-17 | Section 9 | Open question on checking the domain name | The characterization tests show that any text is sent as the domain |
| 2026-12-17 | Section 6 | D-10 added; stage decided in the architecture | Found in the manual checklist run on the 4.8 baseline (M-29) |
