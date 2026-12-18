# Manual checklist for the WinForms application

The forms are not covered by unit tests. This checklist covers what the tests cannot see: windows, the tray icon, balloons, the startup shortcut and the behavior of the settings dialogs.

The "Expected" column describes the original application (the .NET Framework 4.8 baseline), defects included. A check that pins a defect names it; when the defect is fixed, the expected result of that check changes together with the fix.

## How to run

1. Build the application and copy the output into an empty folder: on .NET Framework 4.8 `DuckDNS.exe` and `DuckDNS.exe.config`; on .NET 10 the whole `bin/<configuration>/net10.0-windows` folder (`DuckDNS.exe`, `DuckDNS.dll`, `DuckDNS.runtimeconfig.json`, `DuckDNS.deps.json` and the rest). Without `DuckDNS.cfg` in the current folder the application keeps its configuration next to the executable, so an empty folder means a clean start.
2. Use a Duck DNS test domain. The token is typed into the application only; it never goes into this repository, an issue or a screenshot.
3. Go through the checks in order; some of them build on the state left by earlier ones.
4. Record the result in the table at the end: `pass`, `fail` with a short note, or `skip` with the reason.

Run the whole list on the 4.8 baseline once, then after each step that touches the application: the SDK-style project, the retarget to .NET 10, the extraction of logic from the forms, and the stage 1 tag.

### What to watch on .NET 10

The characterization tests passed unchanged after the retarget, so these are the places where the forms may still behave differently:

- **M-12:** `FAbout` calls `Process.Start` with a URL. On .NET `UseShellExecute` is `false` by default, so the link is expected to fail with an exception instead of opening the browser.
- **M-29 and D-10:** WinForms on .NET handles DPI differently from .NET Framework, even with the same System-aware mode. Compare the glyphs and the Settings list with the 4.8 note.
- **About dialog (M-12) and every form:** images in the `.resx` files are now read through `System.Resources.Extensions`. A form that fails to open points here.
- **M-13:** the startup shortcut is created through COM interop (`ShellLink.cs`) and points at `Assembly.Location`, which is now `DuckDNS.dll`, not `DuckDNS.exe`. Check where the shortcut points and that it starts the application.
- **M-05:** the text of the `WebException` may differ; it must still not contain the token.
- **M-08:** the exception dialog and the event log entry may differ in wording.

## Main window and tray

| ID | Check | Expected |
|---|---|---|
| M-01 | Start the application in an empty folder. | The main window is shown with "Please, complete your dynamic DNS info". A tray icon appears; its tooltip is "DuckDNS". |
| M-02 | Enter the domain and the token, choose `5m`, press **Ok**. | The window hides and an update runs. The "checking" tray icon may flash too briefly to see, because the update runs on the UI thread (D-3). Reopened, the window shows "Last update on yyyy-MM-dd HH:mm:ss (OK)". `DuckDNS.cfg` appears next to the executable in the v2 format (`Domain:`, `Token:`, `Interval:`, `ServiceURL:`), the token scrambled. |
| M-03 | Exit and start again. | No window is shown; an update runs at once (reopen the window to see the new "Last update on" time). |
| M-04 | Open the window (double-click the tray icon), change the token to a wrong one, press **Ok**. | The tray icon turns to the error state. A balloon "Error" says "Update of DuckDNS failed, check token and domain:" followed by "Failed". |
| M-05 | Restore the right token. Disconnect the network and choose **Update Now!** in the tray menu. | Error balloon with a `WebException` text. The text does not contain the token. |
| M-06 | Type into the interval field: `abc`, `5x`, an empty value, then `10m`. | The field turns pink for the first three and white again for `10m`. The drop-down offers `10s`, `30s`, `1m`, `5m`, `10m`, `30m`, `1h`, `2h`, `5h`, `10h`, `1d`. |
| M-07 | Set `10s`, press **Ok**, wait for two updates. Then type `abc` into the interval field without pressing **Ok** and watch for 30 seconds. | Updates go on every 10 seconds: an invalid interval keeps the previous timer. |
| M-08 | Set `25d` and press **Ok**. (D-2) | The interval overflows `int` milliseconds and the timer rejects it: an unhandled exception dialog appears. Starting again with this `DuckDNS.cfg` ends the process silently, with no dialog, because the exception is thrown in the form constructor before `Application.Run`; the Application event log has a .NET Runtime entry with `ArgumentOutOfRangeException` from `Timer.set_Interval`. Put `10m` back into the file afterwards. |
| M-09 | Open the window and press **-**. Then open it again and press **X**. | **-** hides the window; the application keeps running in the tray. **X** ends the application, like **Exit** in the tray menu: the tray icon disappears. |
| M-10 | Drag the window by its title bar. | The window moves. |
| M-11 | Change the interval to `30m` and click another application's window, without pressing **Ok**. | `DuckDNS.cfg` already holds `Interval:30m`: the settings are saved when the window loses focus. |
| M-12 | Press **About**. | The About dialog shows "v 2.2". The **GitHub** link opens the original project (`github.com/XWolfOverride/DuckDNS`) in the browser. After the retarget to .NET 10 this link needs attention: `Process.Start` with a URL needs `UseShellExecute` there. |
| M-13 | Tray menu, **Install startup shortcut**. | `DuckDNS.lnk` appears in the user's Startup folder (`shell:startup`) and points at the executable. Delete it afterwards. |
| M-14 | Start a second copy of the application. | A second tray icon appears; both copies run and update. There is no single-instance check. Exit the second copy. |
| M-15 | Tray menu, **Exit**. | The application ends and the tray icon disappears. |

## Settings: multiple domains

| ID | Check | Expected |
|---|---|---|
| M-16 | Open the main window and press the settings button. | The Settings dialog opens. "Multiple domains mode" is off; the list and the add and delete buttons are disabled. |
| M-17 | Turn "Multiple domains mode" on. | The domain from the main window appears in the list with "by DuckDNS". |
| M-18 | Close the dialog with **Ok**. | The domain field of the main window shows "&lt;multiple configuration&gt;" and is disabled. After **Ok** in the main window `DuckDNS.cfg` has `Domain:*` and a `Domains[` block. |
| M-19 | In Settings press **Add**. | The domain editor opens with an empty name and the mode `Server`. |
| M-20 | Add one domain for each mode: `Fixed` with an IP address, `Host` with a host name, `WebService` with a URL, `Local`. | The list describes them as "fixed IP: …", "host …", "url …", "local"; `Server` stays "by DuckDNS". |
| M-21 | Double-click a domain, change it, close the editor. | The list shows the change. |
| M-22 | Select a domain and press **Delete**. | A confirmation "Delete domain '…'?" appears; **Yes** removes it, **No** keeps it. |
| M-23 | Turn "Multiple domains mode" off and close the dialog. | The main window shows the first domain of the list as the single domain. After **Ok** the `Domains[` blocks are still in `DuckDNS.cfg`. |

## Domain editor

| ID | Check | Expected |
|---|---|---|
| M-24 | Switch the IP resolution mode through all values. | `Server` and `Local` hide the value field. `Fixed` shows "IP address:", `Host` "Hostname:", `WebService` "URL/File:". The description line changes with the mode. |
| M-25 | Open the "Bind to IP" list. | It holds "&lt;any&gt;" and one entry "adapter name: address" for each IPv4 address of the adapters that are up, loopback excluded. There are no IPv6 addresses. |
| M-26 | Change the name and the mode, then close the editor with **X**. | The changes are kept: the editor saves on every close and has no cancel. |
| M-27 | Exit the application. In `DuckDNS.cfg` set `BindIP:` of a domain to an address this computer does not have, for example `192.0.2.1`. Start, open Settings and the editor of that domain, close it, close Settings, press **Ok**. (D-5) | The binding is reset to "&lt;any&gt;" without a word: `DuckDNS.cfg` has `BindIP:` empty again. |
| M-28 | Exit. Set the same missing address in `DuckDNS.cfg` again, start the application. (D-9) | The update never finishes and the application stops responding. End it with Task Manager, then remove the binding from `DuckDNS.cfg`. |

## Display

| ID | Check | Expected |
|---|---|---|
| M-29 | With display scaling at 150 % or more, open the main window, Settings, the editor and About. | Text is sharp, not blurred; nothing is cut off. |

## Runs

| ID | 4.8 baseline | SDK-style | .NET 10 | Logic extracted | Stage 1 tag |
|---|---|---|---|---|---|
| M-01 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-02 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-03 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-04 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-05 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-06 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-07 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-08 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-09 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-10 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-11 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-12 | pass | skip: not run; the .NET 10 run covers it | fail: an exception dialog instead of the browser; pass after the fix (`UseShellExecute`) | | |
| M-13 | pass | skip: not run; the .NET 10 run covers it | fail: the shortcut pointed at DuckDNS.dll and did not start the application; pass after the fix (`Environment.ProcessPath`) | | |
| M-14 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-15 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-16 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-17 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-18 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-19 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-20 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-21 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-22 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-23 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-24 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-25 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-26 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-27 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-28 | pass | skip: not run; the .NET 10 run covers it | pass | | |
| M-29 | pass at 250 % on another laptop; button glyphs (title bar ×, -, settings, Settings + and -) stay small; long values are truncated with an ellipsis in the Settings list | skip: not run; the .NET 10 run covers it | pass; as on 4.8, button glyphs stay small and long values are truncated in the Settings list (D-10) | | |
