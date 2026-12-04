# STS — Final Client Infrastructure, Desktop Hosting and Transport Investigation (v4)

Branch `v4-infra` · December 2026 · .NET 11.0.100 SDK · macOS 27.2 (Apple M5, 10 cores, 24 GB) and a Contabo VPS (Ubuntu 24.04, 6 vCPU, 12 GB, rootless Docker).
The v3 report (JS charting decision) is archived at [docs/report-v3-js-charting.md](docs/report-v3-js-charting.md). v3 decisions were not reopened: KLineChart (LWC fallback), Blazor Blueprint, RCLs, Interactive Server everywhere, local JS rendering, binary interop, no chart API/hub, no WASM.

---

## 0. Recommendation in one page

| Decision | Recommendation |
|---|---|
| **Desktop host** | **Remove MAUI.** Ship a **thin native shell built on PhotinoX (Photino.NET fork, 5.5.0)** whose windows show the *one* Interactive Server application. That application runs in the same process on 127.0.0.1, behind a per-launch token. Do **not** use Photino.Blazor or PhotinoX.Blazor (Razor inside the WebView). |
| **Chart transport** | Keep the **custom columnar binary frame**, now v2 with a deterministic 64-byte header, version, flags, validation, checked sizes and exact-length buffers. Do not adopt Nino or MessagePack. Compression stays **off by default**. Turn on per-circuit *deflate-raw + byte-shuffle + time-delta* only on links slower than about 25 Mbit/s: the browser decodes it with the native `DecompressionStream` (no WASM). Load progressively: the newest ~500 bars first. |
| **Engine architecture** | **One authoritative engine per user/machine, hosted next to the Interactive Server UI.** That is architecture B co-hosted: one ASP.NET Core process with the engine as hosted services, guarded by an OS file lease and idempotent order ids. The desktop shell hosts that process in-process today. Splitting the engine into a headless service later only needs a small shell↔server control channel for window commands, not a new UI transport. |

The evidence behind these three choices:

1. **Feasibility gate.** The PhotinoX thin shell passes the multi-window/multi-monitor gate (14/14 steps) on macOS, both unbundled and as a signed .app, and on Linux (WebKitGTK 4.1 under Xvfb).
2. **Multi-window streaming.** Up to 16 simultaneously streaming KLineCharts in 4 windows presented every update.
3. **Soak.** It passed a 60-minute soak (§16) after a subscription leak exposed by the first 60-minute run was fixed, and the engine kept running unaffected while every window was minimised.
4. **Root cause of the "1 Mbps failure".** It was a **byte-reordering bug in the v3 test proxy**, not STS:
   - reproduced again on the VPS ("Invalid frame header");
   - absent with kernel shaping (netem) down to 512 kbit/s / 200 ms RTT;
   - absent with a FIFO-fixed proxy.

What would invalidate the recommendation is listed in §22/Q22. The main items:
- PhotinoX has one active maintainer.
- Windows was not run.
- Real multi-monitor hardware was not available, so the monitor logic was proven with unit tests against synthetic layouts plus the real single display.

---

## 1. Scope, environment, what ran where

* **Mac** (shared with other agents; load average 3–5 throughout): desktop integration, multi-window, packaging, lifecycle, the soak.
  * One sustained workload at a time.
  * 1–5 Hz streaming, with 10–30 Hz kept for runs of 15 s or less.
  * Memory pressure was checked before each multi-window run.
  * The Mac has **one built-in display** (2560×1664, 1470×956 logical @2×, 60 Hz); no external monitor was attached.
* **VPS** (Docker; server container capped at 4 CPUs / 4 GB):
  * serialization and compression;
  * network shaping (netem plus the v3 proxy);
  * 0–25 concurrent circuits;
  * Linux desktop (WebKitGTK 4.1 + Xvfb in a container; nothing installed on the host).
* **Not run, by constraint:**
  * NativeAOT (non-goal).
  * Windows execution (artifact built, not run).
  * Display lock, display sleep and system sleep. Forcing these on a shared machine would disrupt the user and other agents, so they are documented, not tested.
  * Real multiple monitors, docking/undocking, mixed DPI and multiple refresh rates (no hardware; see §3.6).
  * 8 h soak (deferred; 15 min pilot + 60 min completed).
  * Safari WebDriver (would need a security setting changed).
* **Resource hygiene:**
  * Each test process is terminated at the end of its run.
  * Scratch data and old v1–v3 build output (≈3 GB) were deleted.
  * The VPS Docker images built for this work were removed after the VPS runs.

---

## 2. Architecture as built (reproducible source)

~~~
src/Sts.Core        frame codec v2 (FrameCodec), ChartFeed, studies, annotations, IMarketView, shared-source interfaces
src/Sts.Engine      MarketEngine (shared series, 1 per symbol/timeframe), StrategyRunner, EngineLease (file lock), EngineStore (SQLite WAL, idempotent orders), MetricsLogger, MarketView
src/Sts.Charts      StsChart (KLineChart host), sts-core.js (validating decoder, DecompressionStream), kline.js (bounded window + recentre)
src/Sts.Workspace   shared Razor UI: workspaces (/w/{id}), panels (/p/{kind}), multi-window bench (/mwb), IWindowHost, WorkspaceStore, DrawingStore, PlacementMath, UiProbe
src/Sts.AppHost     the one server composition (StsServer.Build): Interactive Server + engine + launch-token gate + CSP
src/Sts.Web         browser deployment: 5-line Program.cs calling StsServer.Build
src/Sts.Desktop     PhotinoX thin shell: DesktopWindowManager (IWindowHost), Scenario (automated gates/benchmarks/soak)
src/Sts.MauiClean   clean KLineChart-only MAUI Hybrid host (size/build comparison only)
bench/v4            harnesses: run-web.sh, vdrive.mjs, vcircuits.mjs, net-sweep.sh, mw-chrome.mjs, package-macos.sh, run-linux-desktop.sh, serial/, tests/, probes/
results/v4          raw data (raw/, vps/, serial/, protocol/) + *-summary.json
~~~

**Desktop shell design.**
- `Sts.Desktop` starts `StsServer.Build(...)` on `http://127.0.0.1:0` with a random 192-bit launch token, then runs `PhotinoApplication` on the main thread.
- Every native window is a `PhotinoWindow` that loads `/route?win=<id>&__sts=<token>`. Each window is an ordinary Interactive Server circuit with its own DI scope, and all windows share the singletons: engine, `WorkspaceStore`, `DrawingStore`, `UiProbe`.
- Razor talks to native windows only through `IWindowHost`. The browser deployment gets a `window.open` implementation of the same interface.
- The WebView bridge (`window.external`) is never wired to any handler, so JavaScript has **no privileged host surface at all**.

---

## 3. Desktop hosting

### 3.1 Photino family and MAUI: what was evaluated

| Host model | What was built / run | Verdict |
|---|---|---|
| **PhotinoX shell + co-hosted Interactive Server** (PhotinoX 5.5.0) | Sts.Desktop; gate (×7 runs), multi-window benchmarks (20 configs), soak, App Nap, packaging (.app, zip, dmg), Linux container gate | **Recommended** |
| Photino.NET 4.0.16 shell (original) | probe `bench/v4/probes/pnet` | Works from the UI thread. **Opening a window from a background thread aborts the process** (`NSInternalInconsistencyException`, setting the main menu off the main thread). No navigation-policy hook. No commits in 90 days. |
| Photino.Blazor 4.0.13 (original, embedded Razor) | probe `probes/pblazor` (issue #150 recipe) | Each extra window is a separate `PhotinoBlazorApp` with **its own DI container**, so no shared singletons. Background-thread creation **crashes the app**. The webview manager trusts messages from any origin (TODO in source). Rejected. |
| PhotinoX.Blazor 5.5.0 (embedded Razor) | probe `probes/pxblazor` | Runtime `CreateWindow<T>()` works from the UI thread, with **shared singletons and per-window scopes**. A background-thread call fails cleanly (`InvalidOperationException`). Fixes #150's model, but it is a second Razor hosting model (BlazorWebView IPC, base64 byte[]) and would undo "Interactive Server everywhere". Not needed. |
| MAUI Blazor Hybrid (clean, `Sts.MauiClean`) | built (Debug); build-time measurement | Works (v2/v3 evidence), but has the slowest dev loop, Mac Catalyst + XAML + workloads, and no Linux. Multi-window via `Application.OpenWindow` is *documented*, **not tested in v4**. |

### 3.2 .NET 11 compatibility
- PhotinoX, PhotinoX.App, PhotinoX.Blazor and PhotinoX.Native 5.5.0 ship `net8.0;net9.0;net10.0;net11.0` assets. The net11 group depends on `Microsoft.AspNetCore.Components.WebView ≥ 11.0.0`. "Add .NET 11 support" was committed 2026-11-11.
- Original Photino.Blazor 4.0.13 declares minimums (`WebView ≥ 9.0.1`), so pinning 11.0.0 restores with no warnings. The thin shell uses neither package.
- Everything here builds and runs on the 11.0.100 SDK with no warnings from the Photino packages.

### 3.3 Project health

| Repo | stars | open issues | last push | commits (last 90 d) | NuGet downloads |
|---|---:|---:|---|---:|---:|
| tryphotino/photino.NET | 1361 | 44 | 2026-03-26 (README) | 0 | 526 k |
| tryphotino/photino.Native | 184 | 34 | 2026-03-26 | 0 | 557 k |
| tryphotino/photino.Blazor | 542 | 16 | 2025-08-28 | 0 | 171 k |
| ivanvoyager/PhotinoX (managed) | 65 | 1 | 2026-11-11 | 43 | 21 k |
| ivanvoyager/PhotinoX.Native | 5 | 0 | 2026-11-11 | 39 | 22 k |
| ivanvoyager/PhotinoX.App | 1 | 0 | 2026-11-11 | 19 | 8.7 k |
| ivanvoyager/PhotinoX.Blazor | 33 | 2 | 2026-11-11 | 17 | 13.8 k |

- PhotinoX is an Apache-2.0 fork created 2026-03-17.
- It has **one active maintainer** (ivanvoyager: 169 of the commits; the other contributors in the stats come from inherited Photino history).
- It ships a release roughly every week (5.3.5 → 5.5.0 in November 2026) and has a CI build badge. The issue tracker is small and responsive: issues #34/#35 were fixed within days.
- There are **no GitHub releases** (NuGet versions only). Zeon8/PhotinoX, given as a link in the brief, returns 404; the live repositories are under `ivanvoyager`.
- Size: managed PhotinoX ≈ 10.9 k lines C#; PhotinoX.Native ≈ 17 k lines C++/Obj-C++; PhotinoX.Blazor ≈ 2.2 k; PhotinoX.App ≈ 1.7 k.

**Fork/patch feasibility.**
- The thin shell uses a narrow PhotinoX surface: window create/show/close, geometry, monitors, `NavigationStarting`, the dispatcher, state, and dialogs if needed.
- Patching or vendoring this is realistic: one engineer, days not weeks. The native layer is the risk, especially per-OS WebView quirks.
- Pin exact versions, keep the tests below (gate + Linux container) as a regression suite, and be ready to vendor the PhotinoX.Native sources if the fork goes quiet.

### 3.4 PhotinoX claims checked against source and runtime

| Claim | Source | Runtime evidence |
|---|---|---|
| Multiple windows at runtime | `PhotinoWindow.Show()` / `Initialize()`, app-level window tracking | ✅ Gate: windows opened from a thread-pool service and from Razor handlers |
| Dispatcher / thread model | `PhotinoDispatcher`; cross-thread creation throws cleanly | ✅ — plus **one real race found** (below) |
| Monitor enumeration, work area, DPI | `Monitors`, `MainMonitor`: rect + work rect + scale. **No id/name, no primary flag, no refresh rate, no display-change event on macOS** | ✅ Single display enumerated; the rest unit-tested |
| Navigation policy | `NavigationStarting` (cancelable) on Win/mac/Linux (`decidePolicyForNavigationAction` on macOS) | ✅ External navigation blocked (gate step 13) |
| Lifecycle / shutdown modes | `PhotinoShutdownMode`, `ShutdownRequested` | ✅ SIGTERM / last-window / explicit |
| Notifications | `PhotinoApplication.ShowNotification`; macOS needs an .app bundle | Present; not invoked (would raise a permission prompt on a shared machine) |
| Mixed coordinate conventions | macOS: monitors in Cocoa global coordinates (y up), window Top relative to the **current screen's** top. Windows: positions physical, sizes 96-DPI logical | Normalised in `PlacementMath` (unit-tested) |

**Defects and risks found.**
1. **Startup race (hang).**
   - *Trigger:* a background thread called `Dispatcher.Invoke` before AppKit's first `nextEvent`.
   - *Effect:* AppKit's main-event-queue assertion trapped, CoreCLR looped on the trap, and the process hung and **ignored SIGTERM** (sampled stack in `results/v4/raw` notes).
   - *Mitigation:* the shell gates all cross-thread calls on the first window's `Created` callback (`UiReady`). This should be reported upstream.
2. **Initial position ignored on macOS.** A requested location is not honoured at native creation. The shell `Initialize()`s the window hidden, places it and then shows it, so there is no visible jump (verified). The very first (`Run`) window is still corrected after it appears.
3. **No public menu, tray or drag-drop API.** The built-in app menu does provide Select All / Cut / Copy / Paste key equivalents, so ⌘C/⌘V work in inputs.

### 3.5 Multi-window feasibility gate (required before benchmarks)

Automated in `src/Sts.Desktop/Scenario.cs` (`STS_SCENARIO=gate`). Results are in `results/v4/raw/desk-gate-*.json`, `app-bundle-gate.json` and `vps/linux-gate.json`.

| # | Step | Result (macOS) | Linux |
|---|---|---|---|
| 1 | Open a window from an **application service** on a thread-pool thread | ✅ 130 ms | ✅ |
| 2 | Open a workspace window from a **Razor command** (the page's own handler) | ✅ streaming 2.1 s after the request | ✅ |
| 3 | Dedicated **watchlist / positions / strategy** windows, reading the one engine | ✅ | ✅ |
| 4 | **Linked symbol** (group A) across windows; unlinked charts unchanged | ✅ | ✅ |
| 5 | **Detach** a chart into its own window: same engine subscription count before and after | ✅ MSFT subscribers 1 → 1 | ✅ |
| 6 | **Move** that chart into another live window: config/viewport carried, one subscription | ✅ | ✅ |
| 7 | **Close one window** while others stream: circuit closed in **100 ms**, 3 charts released, other windows 5/5 live | ✅ | ✅ |
| 8 | **Reopen** the closed workspace: same layout, same frame (244,185 1102×738) | ✅ | ✅ |
| 9 | **Off-screen rescue**: window forced to −6000,−4000 (macOS clamps it to −860,33), shell restores it to the saved frame | ✅ | ✅ |
| 10 | Move to display N (only one present) and persist placement | ✅ | ✅ |
| 11 | **Minimise/restore** while others stream: the minimised page keeps applying data and catches up on restore | ✅ | ✅ |
| 12 | **Navigation guard**: `https://example.com` in an app window is cancelled; window keeps streaming | ✅ | ✅ |
| 13 | **Close the first (Run) window**: all others keep running (issue #150/#158 shape) | ✅ | ✅ |
| 14 | Graceful termination: scenario quit, SIGTERM and last-window all exit 0; session saved | ✅ | ✅ |

Run history:
- Unbundled macOS: 6 of 6 full runs passed.
- Signed .app: one run had a timeout on step 6 ("move chart"); it did not reproduce in the next two runs. Root cause not established (suspected occlusion/report timing); recorded as an open intermittent.
- Strict CSP (no inline or eval'd script): passes 14/14.
- Linux: 14/14.

**Circuit disposal finding.**
- If a window is simply closed, the WebView is torn down without running `pagehide`. Blazor's disconnect beacon is never sent, so the circuit sits in the 3-minute disconnected-retention period (`STS_CLOSE_BLANK=0`: step 7 fails, charts not released).
- The shell therefore navigates the closing window to `about:blank` first. The circuit is then gone in ≈100 ms.

**Session restore** (relaunch with the same data directory):
- All 5 windows reopened on their saved display at their saved frame ("same-display").
- The first window uses its saved absolute frame and is re-validated by the 2-s display check.

### 3.6 Multi-monitor

| Requirement | Status |
|---|---|
| Enumerate displays, bounds, work area, scale | **Tested** (1 display): `Monitors` → `DisplayInfo{Bounds, WorkArea, Scale, Key}` |
| Identify the primary display | Inferred: the display whose native origin is (0,0) (true on macOS and Windows). PhotinoX exposes no primary flag. |
| Display containing a window | **Tested**: maximum overlap (`PlacementMath.DisplayOf`) |
| Open on a specific display / move across displays | **Tested** on 1 display; math **unit-tested** for displays left of and above the primary (negative coordinates) and for a 4K display above a laptop |
| Remember and restore size + position + display | **Tested** (relaunch); fallbacks unit-tested |
| Monitor disconnected / undocked; window would become inaccessible | **Unit-tested** fallback to the primary work area (scaled, clamped). **Live-tested**: forced off-screen window rescued. A 2-s display poll detects changes because PhotinoX has no macOS event. |
| Mixed DPI | Unit-tested identity/scale; per-window `devicePixelRatio` reported by each page. **Not tested on hardware.** |
| Refresh rates | PhotinoX does not expose them; each page measures its rAF rate (60 Hz here). **Not tested** with a second rate. |
| Full-screen / maximised on a secondary display | API present (`SetFullScreen`, `Maximize`); **not tested** (no secondary display) |
| Docking / undocking, hot plug | **Not tested on hardware**; logic covered by unit tests and the rescue path |

Unit tests are in `bench/v4/tests` (51 assertions; all pass):
- Cocoa ↔ top-down conversion;
- capture and restore on left/above monitors;
- undock fallback;
- monitor re-arrangement;
- oversize clamp;
- reachability.

**Limitation:** no virtual-display tool was installed. That would need third-party system software, which the constraints rule out.

### 3.7 Workspace architecture (prototype)

Ordinary Razor plus CSS grid with draggable gutters (`sts-ws.js`, about 40 lines) gives resizable panels with no docking dependency.

`WorkspaceStore` (singleton, persisted to `workspaces.json`):
- workspaces with chart docs (symbol, timeframe, link group, indicators, viewport);
- link groups A/B;
- copy-on-write updates and change events per workspace.

`DrawingStore`:
- private per-chart drawings (`chart:{id}:{symbol}`), which survive moves between windows;
- opt-in shared drawings per symbol (`sym:{symbol}`), propagated to every opted-in chart in any window.

**Window-specific state** (viewport, active chart, window placement) stays in the circuit or in the shell's `windows.json`. **Shared state** (engine series, studies, orders) lives in the engine singletons. Window management (`DesktopWindowManager`) lives in the shell project, and Razor sees only `IWindowHost`.

### 3.8 Capability matrix (PhotinoX shell)

| Capability | Status in the shell |
|---|---|
| **Window management** | |
| Main window; minimum size; resize; maximise/restore; full screen | ✅ API; min size, resize, minimise/restore exercised |
| Position + remember placement | ✅ tested |
| Multiple monitors | ⚠️ API + unit tests (§3.6) |
| High DPI | ✅ @2× exercised |
| Multiple windows; secondary workspaces | ✅ gate |
| Closing secondary windows without affecting the engine | ✅ |
| **Dialogs and OS integration** | |
| File open / save / folder dialogs | API present (`ShowOpenFile/ShowSaveFile/ShowOpenFolder[Async]`), not exercised (modal on a shared machine) |
| Clipboard | ⌘C/⌘V/⌘X/⌘A via built-in menu key equivalents; JS clipboard is a per-window setting |
| Drag-and-drop files | ❌ no API; a dropped file attempts navigation, which the navigation guard cancels |
| External links in the default browser | ✅ `NavigationStarting` / `NewWindowRequested` → `open` (http/https/mailto only) |
| Open local folders | trivial (`open`), host code |
| App icon | ✅ (.icns in bundle) |
| Native menus | ⚠️ fixed default app menu only; **no menu API** |
| Keyboard shortcuts | in-page (JS/Razor); no global hotkeys |
| Notifications | API present; needs an .app bundle + permission; not invoked |
| Tray / menu-bar extra | ❌ no API |
| **Security** | |
| Navigation restriction | ✅ |
| Privileged interop | ✅ none (bridge inert) |
| Local resources | ✅ served by Kestrel on 127.0.0.1 behind a launch token |
| DevTools | off unless `STS_DEVTOOLS=1`; context menu off |
| CSP | ✅ strict policy, gate passes |
| File access | WebView has no file access; nothing exposed |
| WebView updates | OS-provided WebKit (macOS/Linux) / WebView2 Evergreen (Windows) |

If native menus, a tray icon or file drag-drop become requirements, each is a small native addition (NSMenu / NSStatusItem / `registerForDraggedTypes`): a patch to PhotinoX.Native or a tiny side library.

### 3.9 Security

Tested on the running shell (`curl` against the live port):

| Request | Result |
|---|---|
| Page without token | **403** |
| `/_blazor/negotiate` without token | **403** |
| WebSocket upgrade without token | **403** |
| Wrong token | **403** |
| `Host: attacker.example` (DNS rebinding) | **400** |
| Listening sockets | 127.0.0.1 only |

- **CSP** on every response: `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'` plus `nosniff`. The inline instrumentation script was moved to a static file to make this possible.
- **Navigation:** any non-app navigation is cancelled natively; http/https/mailto go to the default browser; other schemes are dropped.
- **No host bridge:** the inert `window.external` means a compromised page cannot call native code. Its only path is the same authenticated circuit that the UI uses.
- **Remaining:**
  - The token is in the first URL of each window. It is not logged by the shell, but WebKit history could hold it. Rotate it per launch (already done) and consider a one-time token exchanged for the cookie.
  - The Windows/WebView2 path is untested.

### 3.10 Lifecycle and background execution

The six layers in the brief (WebView rendering, Razor, .NET background services, market-data subscription, trading engine, database persistence) are covered in this table.

| Scenario | WebView rendering | Razor circuit | Engine + background services | Evidence |
|---|---|---|---|---|
| Start | first chart ≈0.5–2 s | — | engine starts before the first window | logs |
| Minimise one window | that window stops painting; still applies data | alive | unaffected | gate 11 |
| **All windows minimised (App Nap eligible, signed .app), 120 s** | no painting; data still applied every 10 s | alive | **tick lag p99 2.5 ms, strategy lag p99 2.2 ms — same as before** (process CPU 7.2 % → 1.8 %) | `raw/nap-bundle.*` |
| Lose focus / switch foreground | no effect measured (interaction next-frame p50 17 ms both focused and unfocused) | — | — | ops runs |
| Close a secondary window | gone | disposed ≈100 ms | unaffected | gate 7 |
| Close the main/first window | others continue | — | unaffected | gate 13 |
| SIGTERM | windows closed | disposed | stopped cleanly; exit 0 in <10 ms after the loop ends | `desk-sigterm` |
| SIGKILL then restart | — | — | lease re-acquired; SQLite `integrity_check ok`; **no duplicate orders** (idempotent ids) | `desk-sigkill`, `desk-after-kill` |
| Second instance on the same data | — | — | **lease refused: 0 evaluations, 0 orders**; first instance unaffected | `dual-*` |
| Display lock / display sleep / system sleep | **not tested** (would disrupt the shared machine) | | engine loop has stall detection (no burst after sleep) | — |
| Network loss (desktop) | n/a locally (loopback); remote clients see the reconnect UI + resync (v3 outage tests) | | | v3 |

**App Nap.**
- macOS did not throttle the engine within 120 s fully hidden; open WebSocket and network activity keep the process active.
- Long-term protection should be an app-level `NSProcessInfo.beginActivity(.userInitiated | .idleSystemSleepDisabled=false)` while strategies are live. That is a per-app assertion, not an OS setting change. *Not implemented here*: the brief forbids disabling OS power management, and the measured behaviour did not need it.

### 3.11 Performance and development experience

| Measure (Mac, Debug) | Sts.Desktop (PhotinoX shell) | Sts.MauiClean (MAUI Hybrid) |
|---|---:|---:|
| Clean build of the host project | **1.9 s** | 59.4 s |
| No-op build | 0.9 s | 3.3 s |
| Edit a Razor page → build | **1.1 s** | 40.4 s |
| Release publish (self-contained) | 5.4 s | — |
| Self-contained output | 138 MB (.app 137 MB; zip 55 MB; dmg 62 MB) | **232 MB** .app (clean Release build, 44 s; unsigned) |

- There are no workloads, XAML or Mac Catalyst in the shell.
- The browser and desktop run the same server, so UI work can be done with `dotnet watch` on Sts.Web in any browser.

Cross-platform artifacts:
- `win-x64`: 135 MB self-contained, includes `PhotinoX.Native.dll` + `WebView2Loader.dll`. **Not run.**
- `linux-x64`: 129 MB. Run in the container gate.

### 3.12 Packaging (macOS) — `bench/v4/package-macos.sh`

The script:
1. self-contained publish;
2. builds `STS.app`: Info.plist (bundle id, version, LSMinimumSystemVersion 13, high-resolution, finance category) and an icon (`sips` + `iconutil` from a 1024 px PNG);
3. moves **static web assets to `Contents/Resources/wwwroot`**; the server detects them;
4. signs every file inside-out with the **hardened runtime**, main executable last;
5. writes a zip (`ditto`) and a dmg (`hdiutil`).

Signature check:
~~~
STS.app: valid on disk / satisfies its Designated Requirement
flags=0x10002(adhoc,runtime)   Signature=adhoc
spctl: rejected  (expected: ad-hoc, not notarized)
~~~

Pitfalls found and fixed:
1. Directories under `Contents/MacOS` break bundle signing, so the assets move to `Resources`.
2. Managed `.dll` files must be signed as subcomponents.
3. Ad-hoc signatures carry no Team ID, so hardened-runtime library validation refuses every dylib. The ad-hoc build needs `disable-library-validation`.
4. A Developer ID build must **not** set `disable-library-validation`, and needs only `allow-jit` + `allow-unsigned-executable-memory`.

The signed bundle ran the gate and the App Nap test via `open`.

**Remaining for distribution:**
- a Developer ID Application certificate;
- `--timestamp` signing;
- `xcrun notarytool submit --wait`, then `xcrun stapler staple` on the dmg;
- optionally Sparkle (or similar) for updates.

Windows (not run):
- WebView2 Evergreen runtime (PhotinoX can check or auto-install);
- Authenticode signing;
- MSIX or an installer.

Linux:
- depends on `libwebkit2gtk-4.1-0`;
- Wayland positioning is compositor-controlled (PhotinoX documents best-effort placement);
- tested on X11 (Xvfb) only.

---

## 4. Multi-window and multi-chart performance

**Method.**
- `STS_SCENARIO=mw` opens W shell windows, tiled on the work area so all are visible, each running the `/mwb` page with C engine-fed KLineCharts with 4 indicators.
- After all charts are ready the scenario sends "go"; each page streams for the configured time.
- Each page measures, per chart:
  - updates applied;
  - **tick→presented latency**: engine tick stamp → after the next presented frame following the apply;
  - a **presentation check** every 250 ms: KLineChart's last bar equals the store's last bar;
  - the frame-time distribution.
- Host processes are sampled per PID.
- A 60 FPS callback rate is **not** used as evidence: every update is counted and checked.
- Display: one 1470×956 @2× panel. **No configuration reproduces two or three visible 4K monitors.** Pixel area was varied separately instead (below).

### 4.1 PhotinoX shell results
| Run | windows×charts | tick Hz | window phys MP (sum) | WebContent RSS MB (procs) | app RSS MB | GPU+Net MB | CPU % (app/WebContent/GPU/total) | tick→presented p50 / p95 (median chart) | worst chart p95 | updates applied per chart | mismatches |
|---|---|---:|---:|---:|---:|---:|---|---|---:|---|---:|
| mw-laptop-1x2 | 1×2 | 5 | 5.3 | 154 (2) | 286 | 59 | 6.4/7.2/4.7/18.7 | 10 / 15 | 15 | 100 | 0 |
| mw-std-1x4 | 1×4 | 5 | 5.3 | 188 (2) | 300 | 64 | 3.7/6.9/5.4/16.4 | 14 / 25 | 25 | 100 | 0 |
| mw-1x8 | 1×8 | 5 | 5.3 | 260 (2) | 311 | 70 | 2.8/8.5/8/19.6 | 8 / 50 | 50 | 100 | 0 |
| mw-2x4 | 2×4 | 5 | 5.3 | 342 (3) | 317 | 77 | 3.1/12.5/10/26.1 | 6 / 26 | 26 | 100 | 0 |
| mw-8x1 | 8×1 | 5 | 4.4 | 724 (9) | 330 | 113 | 8.5/37.3/17.9/64.8 | 14 / 18 | 19 | 100 | 0 |
| mw-1x12 | 1×12 | 5 | 5.3 | 445 (2) | 329 | 75 | 3.8/17.3/15.3/37 | 27 / 80 | 80 | 100 | 0 |
| mw-3x4 | 3×4 | 5 | 5.3 | 439 (4) | 334 | 93 | 6.4/28.3/22.6/58.5 | 21 / 32 | 32 | 100 | 0 |
| mw-4x4-stress | 4×4 | 5 | 5.1 | 576 (5) | 335 | 104 | 5.3/30.6/26.2/63.3 | 18 / 30 | 30 | 75 | 0 |
| mw-2x4-ind10 | 2×4 | 5 | 5.3 | 347 (3) | 351 | 84 | 3.9/17.7/15.8/38 | 19 / 30 | 30 | 100 | 0 |
| mw-2x4-same | 2×4 | 5 | 5.3 | 320 (3) | 215 | 70 | 6.4/20.6/20.8/48.6 | 14 / 54 | 54 | 100 | 0 |
| mw-2x4-tf | 2×4 | 5 | 5.3 | 305 (3) | 301 | 74 | 4.8/18.9/16.7/41.2 | 19 / 31 | 31 | 100 | 0 |
| mw-3x4-1hz | 3×4 | 1 | 5.3 | 430 (4) | 329 | 88 | 5.8/9.2/4.4/19.6 | 16 / 31 | 31 | 20 | 0 |
| mw-area-1x4-600x400 | 1×4 | 5 | 0.9 | 247 (2) | 295 | 59 | 3.8/7.9/5.3/17.4 | 7 / 28 | 28 | 100 | 0 |
| mw-area-1x4-900x600 | 1×4 | 5 | 2.1 | 178 (2) | 298 | 60 | 4.6/6.6/5.4/17 | 11 / 31 | 31 | 100 | 0 |
| mw-area-1x4-1200x800 | 1×4 | 5 | 3.7 | 179 (2) | 294 | 65 | 3.5/6.2/4.9/15 | 19 / 26 | 26 | 100 | 0 |
| mw-1x8-20hz | 1×8 | 20 | 5.3 | 375 (2) | 335 | 69 | 5.2/37/43.2/87.2 | 20 / 43 | 43 | 239 | 0 |
| mw-8x1-20hz | 8×1 | 20 | 4.4 | 928 (9) | 353 | 120 | 13/73.2/68.1/158 | 15 / 17 | 17 | 240 | 0 |

WebContent "procs" includes the idle start window's process. CPU % is per core.

**What the numbers say.**
- **Every update was presented in every configuration**: 100/100 at 5 Hz, 240/240 at 20 Hz, 20/20 at 1 Hz, with 0 presentation mismatches. Twelve charts across three windows at 5 Hz: median p95 tick→presented 32 ms.
- **Pixel area hardly matters** at these rates: 4 charts at 0.9 / 2.1 / 3.7 / 5.3 physical MP used 17 / 17 / 15 / 16 % CPU. Chart count and WebView count dominate.
- **Each additional WebView/window costs ≈ 70–75 MB** RSS:
  - (724 − 260) MB WebContent over 7 extra WebViews ≈ 66 MB;
  - plus ≈ 6 MB GPU/network;
  - plus ≈ 3 MB in the app.
- **Each additional WebView costs ≈ 6–7 % of a core at 5 Hz**: 8×1 at 64.8 % vs 1×8 at 19.6 %.
- **Each additional chart inside one WebView costs ≈ 25–30 MB and ≈ 2 % of a core** (1×2 → 1×12).
- So **grouping charts into a few workspace windows is much cheaper than one window per chart.**
- **Server-side work is not duplicated per window.**
  - Same-symbol runs keep one series with N subscribers; series count stayed at 12 (the watchlist) for 1×8 vs 2×4.
  - Only timeframes the watchlist doesn't already tick add series (14 in the mixed-timeframe run).
  - App RSS grows ≈ 3 MB per window, mostly circuit state.

**Combined operations while 12 charts stream in 3 windows** (`mw-3x4-ops`):

| Operation | Result |
|---|---|
| Pan, zoom (window 0); pan (window 1, unfocused) | next-frame latency p50 **17 ms**, p95 20–22 ms, max 40 ms |
| Resize, focus switching | no missed updates |
| Opening a 4-chart workspace mid-stream | streaming in 2.1 s |
| Minimise/restore window 1 | that window's tick→presented p95 rises to 2.3 s *only while minimised* (no painting by design), then it catches up |

Note: v3's `settle()` metric waits for the chart library to be idle, which never happens while streaming; it read a constant 167 ms (its 10-frame cap). It was replaced by a next-frame metric (`interactFor` in `sts-ws.js`).

### 4.2 The same workloads in Chrome (browser deployment Sts.Web, headed Chrome, same Mac)
| Run | layout | Chrome renderer MB | Chrome GPU MB | Chrome browser MB | server MB | CPU % (server/browser/gpu/renderer/total) | JS heap MB | tick→presented p50 / p95 | mismatches |
|---|---|---:|---:|---:|---:|---|---|---|---:|
| chrome-win1-8 | 1470x895@2 | 485 | 96 | 291 | 131 | 10.6/6.5/12.5/19.9/49.5 | 73.2 | 19 / 86 | 0 |
| chrome-win2-4 | 735x895@2 735x895@2 | 691 | 92 | 284 | 78 | 11.2/8.9/14.6/31.8/66.5 | 50.2, 39.1 | 14 / 73 | 0 |
| chrome-tabs2-4 | 1470x895@2 1470x895@2 | 715 | 99 | 309 | 183 | 14.8/6.2/15.4/28.6/65 | 20.2, 22.9 | 20 / 55 | 0 |

- Chrome needs ≈ 2.5× the CPU and ≈ 1.6× the memory of the PhotinoX shell for the same 8 charts. It also needs its own server process.
- Playwright reports every page as visible, so background-tab throttling could not be measured. The "tabs2" row is effectively two visible pages.

### 4.3 Answers on scaling
- **Chart count vs pixel area:** cost scales with chart count, not pixel area (≈ 2 % core and 25–30 MB per chart).
- **8–12 active charts across windows:** responsive, at ≈ 20–60 % of one core and ≈ 0.6–0.9 GB total.
- **Two or three real 4K monitors:** not measured. The per-chart cost at 0.9–5.3 MP was flat, so the main extra cost is GPU compositing, which this test could not observe on 4K panels.

---

## 5–13. Networking and transport

### 8. Binary transport baseline (frame v2)
- **Header bytes 44–47** were previously uninitialised, which leaked heap bytes and broke determinism. They now hold **version (u16 = 2)** and **flags (u16)**. `WriteHeader` clears all 64 bytes first.
- Header audit:
  - magic `STS1`, kind, rows, cols, start, total, seq, ticks, keepLo/keepHi, colOffset;
  - version, flags, stamp f64, sentAt f64;
  - all little-endian.
- Payload: column-major f64; time column first; NaN gaps preserved.
- Uncompressed frames: `GC.AllocateUninitializedArray` of the exact size, fully written, **one allocation per frame**.
- Compressed path:
  - pooled scratch buffers (ArrayPool) for the byte-shuffle and the deflate output;
  - one exact-length final array.
- Tail frames are never compressed.
- Checked arithmetic, MaxRows 4 M, MaxCols 512.

**Buffer ownership.** The byte[] belongs to the interop call; Blazor serialises it into the circuit message. Renting or pooling the *outgoing* array is unsafe, because interop holds it asynchronously. Pooling only pays on the compressed path: 1.4 MB/encode vs 7–10 MB/encode at 20 k × 12.

### 9–10. Serialization (same frames; .NET encode on the VPS in a container capped at 2 CPUs; V8 decode; checksum-verified)

Every candidate decoded exactly: **452/452** payload checks.
| Candidate | cols | rows | bytes | ratio | encode ms (.NET) | decode ms (V8) | alloc/encode |
|---|---:|---:|---:|---:|---:|---:|---:|
| custom | 6 | 20000 | 938 KB | 1.000 | 0.09 | 0.06 | 938 KB |
| custom | 12 | 5000 | 469 KB | 1.000 | 0.12 | 0.04 | 469 KB |
| custom | 12 | 20000 | 1875 KB | 1.000 | 1.48 | 0.14 | 1875 KB |
| custom | 12 | 100000 | 9375 KB | 1.000 | 0.74 | 1.50 | 9375 KB |
| custom | 35 | 20000 | 5469 KB | 1.000 | 0.41 | 6.42 | 5469 KB |
| frame-deflate | 6 | 20000 | 650 KB | 0.693 | 8.30 | 13.06 | 650 KB |
| frame-deflate | 12 | 5000 | 351 KB | 0.749 | 4.16 | 5.61 | 352 KB |
| frame-deflate | 12 | 20000 | 1397 KB | 0.745 | 17.92 | 24.41 | 1397 KB |
| frame-deflate | 12 | 100000 | 6943 KB | 0.741 | 96.22 | 222.59 | 6944 KB |
| frame-deflate | 35 | 20000 | 4257 KB | 0.778 | 54.59 | 94.25 | 4257 KB |
| nino | 6 | 20000 | 938 KB | 1.000 | 0.22 | 0.37 | 1876 KB |
| nino | 12 | 5000 | 469 KB | 1.000 | 0.22 | 0.09 | 938 KB |
| nino | 12 | 20000 | 1875 KB | 1.000 | 0.42 | 3.17 | 3751 KB |
| nino | 12 | 100000 | 9375 KB | 1.000 | 20.87 | 5.54 | 18750 KB |
| nino | 35 | 20000 | 5469 KB | 1.000 | 1.28 | 4.23 | 10938 KB |
| msgpack-bin | 6 | 20000 | 938 KB | 1.000 | 0.19 | 1.48 | 1875 KB |
| msgpack-bin | 12 | 5000 | 469 KB | 1.000 | 0.09 | 0.76 | 938 KB |
| msgpack-bin | 12 | 20000 | 1875 KB | 1.000 | 0.31 | 0.34 | 3750 KB |
| msgpack-bin | 12 | 100000 | 9375 KB | 1.000 | 7.68 | 6.30 | 18751 KB |
| msgpack-bin | 35 | 20000 | 5469 KB | 1.000 | 1.07 | 3.31 | 10938 KB |
| msgpack-f64 | 6 | 20000 | 1055 KB | 1.125 | 0.22 | 8.05 | 1993 KB |
| msgpack-f64 | 12 | 5000 | 527 KB | 1.125 | 0.09 | 4.95 | 996 KB |
| msgpack-f64 | 12 | 20000 | 2109 KB | 1.125 | 0.39 | 25.01 | 3985 KB |
| msgpack-f64 | 35 | 20000 | 6152 KB | 1.125 | 1.21 | 63.87 | 11621 KB |
| lz4+shuffle | 6 | 20000 | 619 KB | 0.660 | 1.30 | 5.60 | 4054 KB |
| lz4+shuffle | 12 | 5000 | 338 KB | 0.720 | 0.75 | 2.80 | 2084 KB |
| lz4+shuffle | 12 | 20000 | 1349 KB | 0.719 | 2.40 | 9.57 | 8330 KB |
| lz4+shuffle | 12 | 100000 | 6700 KB | 0.715 | 23.46 | 56.27 | 41562 KB |
| lz4+shuffle | 35 | 20000 | 4150 KB | 0.759 | 9.89 | 30.19 | 24728 KB |
| zstd1+shuffle | 6 | 20000 | 611 KB | 0.651 | 3.78 | 6.34 | 4038 KB |
| zstd1+shuffle | 12 | 5000 | 306 KB | 0.654 | 0.91 | 3.79 | 2021 KB |
| zstd1+shuffle | 12 | 20000 | 1334 KB | 0.711 | 2.77 | 10.77 | 8300 KB |
| zstd1+shuffle | 12 | 100000 | 6588 KB | 0.703 | 25.45 | 47.05 | 41337 KB |
| zstd1+shuffle | 35 | 20000 | 4065 KB | 0.743 | 15.14 | 30.10 | 24559 KB |
| zstd3+shuffle | 6 | 20000 | 611 KB | 0.652 | 4.30 | 5.11 | 4039 KB |
| zstd3+shuffle | 12 | 5000 | 304 KB | 0.648 | 1.78 | 5.64 | 2016 KB |
| zstd3+shuffle | 12 | 20000 | 1202 KB | 0.641 | 6.92 | 9.74 | 8037 KB |
| zstd3+shuffle | 12 | 100000 | 6486 KB | 0.692 | 47.05 | 66.72 | 41134 KB |
| zstd3+shuffle | 35 | 20000 | 3825 KB | 0.699 | 27.43 | 35.19 | 24078 KB |
| brotli1+shuffle | 6 | 20000 | 606 KB | 0.646 | 3.20 | 20.70 | 4025 KB |
| brotli1+shuffle | 12 | 5000 | 305 KB | 0.651 | 1.48 | 12.91 | 2017 KB |
| brotli1+shuffle | 12 | 20000 | 1330 KB | 0.709 | 6.85 | 84.60 | 8285 KB |
| brotli1+shuffle | 12 | 100000 | 6579 KB | 0.702 | 31.98 | 471.31 | 41286 KB |
| brotli1+shuffle | 35 | 20000 | 4039 KB | 0.739 | 26.56 | 237.56 | 24486 KB |
| deflate1 | 6 | 20000 | 878 KB | 0.937 | 10.88 | 11.90 | 4736 KB |
| deflate1 | 12 | 5000 | 462 KB | 0.985 | 5.81 | 5.31 | 2409 KB |
| deflate1 | 12 | 20000 | 1849 KB | 0.986 | 24.27 | 12.47 | 9662 KB |
| deflate1 | 12 | 100000 | 9246 KB | 0.986 | 129.26 | 129.74 | 60627 KB |
| deflate1 | 35 | 20000 | 5573 KB | 1.019 | 72.98 | 69.12 | 32992 KB |
| deflate1+shuffle | 6 | 20000 | 650 KB | 0.693 | 9.22 | 19.00 | 5215 KB |
| deflate1+shuffle | 12 | 5000 | 351 KB | 0.749 | 4.57 | 4.60 | 2657 KB |
| deflate1+shuffle | 12 | 20000 | 1397 KB | 0.745 | 18.06 | 33.76 | 10633 KB |
| deflate1+shuffle | 12 | 100000 | 6943 KB | 0.741 | 110.21 | 251.32 | 49012 KB |
| deflate1+shuffle | 35 | 20000 | 4257 KB | 0.778 | 73.67 | 152.79 | 35828 KB |

- **Custom (A/B)** decodes as **zero-copy typed-array views**: 0.14 ms for 20 k × 12 vs 0.34 ms MessagePack-bin and 3.2 ms Nino.
- **Nino 4.0.0-rc.10** (pinned; prerelease):
  - codegen and TS output work, and it is safe on untrusted input by design;
  - but it needs a `double[]` per frame (an extra copy and allocation: 3.75 MB at 20 k) and adds a decode copy;
  - it does not simplify the protocol, since the header and columns are already trivial.
- **MessagePack 4.0.0**: `bin` layout ≈ custom + framing; the `float64[]` layout is 12.5 % larger and decodes 70× slower in JS.
- **MemoryPack 1.22.0** (2026-11-11): active again, but its TypeScript generator targets object graphs, not columnar typed arrays. **Not pursued.**
- **Verdict:** keep the custom protocol.

### 11. Compression
- Synthetic random-walk doubles compress poorly:
  - plain deflate ratio 0.86–0.99;
  - **byte-shuffle + time-delta** improves this to 0.64–0.75 (deflate 0.745, zstd-3 0.64, brotli-5 0.63).
- Real prices on a tick grid compress better; quantised prices would do better still (a future transform, not needed now).
- **Browser-native decompression** (`DecompressionStream`, Chromium and WebKit) supports **gzip / deflate / deflate-raw only** (no brotli/zstd).
  - deflate-raw decode at 20 k × 12: ≈ 24 ms;
  - JS zstd (fzstd) + unshuffle: ≈ 10 ms, but it is another 20 kB+ dependency;
  - LZ4 JS ≈ 10 ms, ratio 0.72.
- **Policy:**
  - off by default;
  - per circuit, when the observed throughput is < ~25 Mbit/s (or the user picks "low bandwidth"), send history frames (≥ 32 KB) as deflate-raw + shuffle + delta;
  - tail frames are always raw;
  - the decoder has a hard decompressed-size limit (the 64 MB bomb test is rejected);
  - flags in the header make this negotiable without a protocol fork.

### 12. Root cause of the 1 Mbps failure
- **Cause.** The v3 throttling proxy scheduled every chunk with its own `setTimeout(fractional delay)`. Node truncates delays, so chunks due in the same millisecond **could be written out of order**, corrupting the WebSocket byte stream. That produced v3's exact errors: "Invalid frame header", "Extra 33 of 34 byte(s)", and a terminated circuit.
- **Unit reproduction** (`proxy-order-test.mjs`): 3–9 out-of-order numbers per 60 k in 10 of 12 runs; 0 with a FIFO fix.
- **On the VPS:**
  - the unfixed proxy reproduced "Invalid frame header" (`proxy-v3-4m-2`);
  - **netem kernel shaping** (independent method) never failed, at any profile down to 512 kbit/s;
  - the **fixed** proxy never failed.
- The proxy in `bench/v3-driver.mjs` is fixed. **STS had no bug here, and no timeouts were raised.**

### 13. Low-bandwidth profiles (netem on client and server containers; KLineChart, 20 k history, 5 k window, 4 indicators, progressive 500-bar first load)
| profile (rate / RTT) | frames | page load ms | first chart painted ms | first chart data ms (KB) | symbol switch ms (3 runs) | history page p50 ms | chart→server ack ms | stream tick→presented p50/p95 ms |
|---|---|---:|---:|---|---|---:|---|---|
| 1 Gbit/s / 1 ms | raw | 600 | 1919 | 329 (48) | 1015/497/820 | 232 | 16/33/7/9 | 52/192 |
| 1 Gbit/s / 1 ms | deflate | 540 | 1523 | 297 (33) | 346/321/485 | 312 | 21/16/11/13 | 35/148 |
| 100 Mbit/s / 20 ms | raw | 653 | 1694 | 482 (48) | 980/651/560 | 281 | 543/61/40/29 | 64/283 |
| 100 Mbit/s / 20 ms | deflate | 750 | 2848 | 304 (33) | 622/1747/575 | 404 | 36/61/30/231 | 58/304 |
| 25 Mbit/s / 50 ms | raw | 1159 | 1983 | 605 (48) | 657/916/691 | 578 | 368/224/77/105 | 102/264 |
| 25 Mbit/s / 50 ms | deflate | 1080 | 1745 | 612 (33) | 702/1530/692 | 485 | 184/63/57/75 | 82/408 |
| 5 Mbit/s / 100 ms | raw | 1205 | 2951 | 934 (48) | 1493/1635/1420 | 784 | 139/110/203/114 | 130/460 |
| 5 Mbit/s / 100 ms | deflate | 1344 | 3473 | 1131 (33) | 1799/1636/1271 | 524 | 207/287/130/133 | 99/130 |
| 1 Mbit/s / 150 ms | raw | 2119 | 6170 | 1735 (48) | 5590/5321/5295 | 1801 | 237/176/206/241 | 135/205 |
| 1 Mbit/s / 150 ms | deflate | 2489 | 5132 | 1499 (33) | 4727/4782/4610 | 1874 | 235/184/164/169 | 119/183 |
| 512 kbit/s / 200 ms | raw | 3170 | 9466 | 2434 (48) | 15631/15665/15270 | 3150 | 490/214/213/219 | 181/516 |
| 512 kbit/s / 200 ms | deflate | 3136 | 8147 | 2496 (33) | 10045/12775/14204 | 2898 | 238/277/226/393 | 152/202 |

- Jitter 10 ms + 1 % loss at 25 Mbit/s: completed, no disconnects.

**Progressive loading** (control runs with the whole 5 k window up front):

| Link | First chart's data | First paint |
|---|---|---|
| 1 Mbit/s | 1.7 s (48 KB) vs **5.7 s (470 KB)** | 6.2 s vs 8.4 s |
| 5 Mbit/s | 0.9 s vs 1.8 s | — |

- **Symbol switches still send the full window**: ≈ 5.3 s at 1 Mbit/s, 15 s at 512 kbit/s, which deflate cuts by 15–35 %. Applying the progressive path to switches as well (newest 300–500 bars first, rest in the background) is the main remaining optimisation for poor links.
- **Streaming at 5 Hz** stays at ≈ RTT/2 + 1 frame even at 512 kbit/s (p50 150–180 ms), because tail frames are tiny.

**Expected on poor cellular (1 Mbit/s / 150 ms):**
- app usable after ≈ 6 s on a cold load (assets dominate; a warm cache cuts this);
- first chart data in ≈ 1.7 s;
- symbol switch ≈ 1–2 s once switches are progressive (≈ 5 s today);
- live ticks ≈ 150 ms behind.

---

## 14–16. Engine architecture, scalability, reliability

### 14. Topology

| | A: embedded in the desktop | **B: engine + Interactive Server in one process (co-hosted UI)** | C: separate engine, hybrid UI over pipe/UDS |
|---|---|---|---|
| UI hosting models | 1 (shell) + another for the browser | **1 (Interactive Server everywhere)** | 2 + RPC |
| Browser + desktop share one engine | no | **yes** | needs a remote API |
| Extra transport | — | **none** (desktop windows are circuits) | named pipe/UDS RPC |
| Engine without UI | no | **yes** (run Sts.Web headless) | yes |

As built, the desktop shell runs B in-process. The engine starts before any window and keeps running with all windows minimised or closed (OnLastWindowClose can be changed to keep the process alive headless).

**Production topology.** Run the server (engine + UI) as a per-user background service (launchd agent / Windows service / systemd user unit). The shell then only:
- starts or attaches to it;
- presents windows;
- carries native window commands over a small authenticated local channel. Today `IWindowHost` is in-process; out of process this becomes a tiny RPC (a named pipe/UDS with the launch token). It is the only boundary that needs to be added.

**Required properties, as verified:**
- single broker/trading-state ownership via `EngineLease` (OS file lock; a second instance gets no lease and trades nothing);
- idempotent order ids (`symbol:barTime:side`; duplicates rejected by the DB after restarts and SIGKILL);
- SQLite WAL single writer;
- graceful shutdown (host stop → strategy/engine/DB writer drain);
- restart after SIGKILL (lease re-acquired, DB intact).

**Authentication and remote access.**
- Locally: loopback + launch token + Host filter.
- Remotely: the same Sts.Web behind TLS with real authentication (cookie/OIDC) and per-user authorization. Remote access is exactly the browser client, with no extra endpoints beyond static assets and `/_blazor`.

### 15. Interactive Server scalability and engine isolation (VPS; 1 engine-fed chart per circuit; 60 s each)
| circuits | server CPU % median (p90) | server mem MiB median | managed alloc MB/s | engine tick lag p99 ms (median of 2-s windows) | strategy lag p99 ms | max strategy lag ms | updates per chart (60 s @5 Hz) | mismatches |
|---:|---|---:|---:|---:|---:|---:|---|---:|
| 0 | 1.76 (35.99) | 87.93 | 0.02 | 44.06 | 62.57 | 245.7 | – | 0 |
| 1 | 6.06 (46.32) | 104.1 | 0.05 | 73.72 | 55.92 | 282.4 | 304-304 | 0 |
| 3 | 11.09 (112.96) | 121.2 | 0.09 | 39.37 | 55.53 | 476.4 | 300-302 | 0 |
| 5 | 12.99 (97.34) | 135.8 | 0.14 | 82.42 | 76.63 | 320.5 | 301-304 | 0 |
| 10 | 29.2 (115.33) | 176.4 | 0.26 | 47.74 | 50.82 | 503.3 | 297-304 | 0 |
| 25 | 23.27 (97.42) | 205.5 | 0.61 | 77.68 | 94.99 | 426.4 | 297-305 | 0 |

- Server memory ≈ **4.7 MiB per additional circuit** (one chart). Server CPU stays below one core.
- **Engine lag does not grow with circuits.** Tick and strategy p99 stayed at 40–95 ms with spikes to ≈ 500 ms, identical to the 0-circuit baseline. That is VPS noise: shared vCPU, with the client rendering 25 headless pages on the same machine. No thread-pool queue growth (max 19 queued at 25 circuits, drained).
- On the Mac (quiet desktop) the strategy loop measured **p99 2–3 ms** throughout the soak and the App Nap test.
- 25 circuits were "comfortable"; per-circuit cost was linear and small. Client-side latency numbers at 10–25 circuits are bounded by software rendering in the client container, not the server.
- **"Comfortable" capacity:** dozens of active circuits per core for this chart workload. 50 was not run, because the VPS client could not render more pages credibly.

### 16. Long-running reliability (Mac, PhotinoX shell)

**Workload** (`STS_SCENARIO=soak`):
- Main workspace (4 charts) + a second workspace (2 charts, link group A) + watchlist + positions windows, cascaded and overlapping;
- engine rate cycling every 10 min: 5 Hz (4 min) → 1 Hz (2) → 0.2 Hz idle (2) → 2 Hz (2);
- the link-group symbol changes every 30 s;
- the second workspace window is **closed and reopened every 5 min**;
- correctness is checked every minute: every chart's last displayed bar equals its store; live charts, circuits and subscriptions are counted.

| Run | Result |
|---|---|
| 15-min pilot | pass |
| **60-min, first attempt** | **FAIL.** 15/60 samples had a workspace whose circuit had ended (4 live charts instead of 6). Engine subscribers drifted above live charts (up to 10 vs 6). |
| Root cause | A **subscription leak in `StsChart.LoadCoreAsync`** (v4 code). Two overlapping loads, or disposal during a load, could each subscribe, and the second overwrote the first without disposing it. The orphaned subscription kept delivering the *previous* symbol's series changes into a chart now attached to another series, and its circuit died. Fixed: re-check `disposed`/generation after the await; dispose any previous subscription. (That run's stdout was unintentionally deleted by a disk cleanup during the run, so the exception text itself was not captured; the diagnosis rests on the counter traces and the fix's effect.) |
| 12-min diagnostic (fixed, same layout) | pass; subscribers ≤ live charts throughout; circuit timeline shows only intentional closes |
| **60-min, fixed** (`soak-60m-fixed`) | **PASS: 60/60 samples correct**, 6/6 charts live, 4/4 circuits connected at every sample. Subscribers never exceeded charts. 11 churn cycles with exactly 11 intentional circuit closes. No exceptions logged. |

60-minute (fixed) trends — thirds of the run, min 0–20 / 20–40 / 40–60:
- **Managed heap** 136 / 209 / 161 MB:
  - sawtooth between 91 and 257 MB, no monotonic growth;
  - the early rise is new symbol series warming up (≈ 8 MB each, 18–20 series);
  - gen0/1/2 = 104/15/5, total GC pause 295 ms in 60 min.
- **App RSS** 229 / 193 / 184 MB, falling.
- **WebKit WebContent** 1172 / 665 / 685 MB (all windows): high during the first churns, then flat.
- **Engine:**
  - tick-lag p99 median 2.7 ms (worst 34 ms);
  - strategy-lag p99 median 2.2 ms (worst 27 ms);
  - process CPU 4.4 % average of one core.
- **Cleanup:** after each close the circuit closed and its charts and subscriptions were released (gate step 7 and the soak counters).

**Not done:** 8-hour soak (deferred, per the resource plan). Data: `results/v4/raw/soak-*`, `results/v4/soak-60m-summary.json`.

---

## 17. KLineChart integration hardening
- **Bounded window:** a forward page that would exceed `maxRetained` (20 k bars) calls `.NET RecenterAt(time)`. .NET re-sends a window centred on the viewport (sequence-guarded), so retained history stays bounded and indicator columns are recomputed aligned.
- **Prefetch:** `LoadBefore` / `LoadAfter` page in 1–20 k bars.
- **Drawings** are timestamp/price-anchored and survived eviction/reload (v3), moves between windows, and per-symbol sharing (§3.7).
- **Viewport survives moving a chart to another window:** right-edge time, bar count and live flag travel in `ChartDoc`.

## 18. Protocol correctness and security
`bench/v4/tests`: **51/51 .NET assertions**; the **JS decoder passes all 21 corpus cases**.
- Round trips: raw and deflate, with and without pre-conditioning, 1/100/3000 rows, NaN gaps.
- Deterministic bytes.
- Rejected: version, flags, exact length, truncation at every boundary, bad magic/version/kind/flags, negative or huge rows/cols, `rows×cols` overflow, compressed garbage/truncation, and a **64 MB deflate bomb** (rejected by the bounded decompressor).
- 20 k random header mutations: no unexpected exception types.

## 19. Platform and browser validation

| Platform | Status |
|---|---|
| macOS 27 WKWebView (shell, unbundled + signed .app) | **tested** |
| Linux WebKitGTK 4.1 (X11/Xvfb, container, software GL) | **tested** (gate 14/14); Wayland not tested |
| Windows WebView2 | **not run** (artifact built) |
| Chrome (desktop) | tested (multi-window comparison) |
| Chromium headless (VPS) | tested (network, circuits) |
| Safari | not automated (needs a security setting); WebKit covered via the shell |

---

## 20. Decision framework — desktop host (weights from the brief; scores 1–5)

| Criterion (weight) | PhotinoX shell | Photino.NET shell | PhotinoX.Blazor | Photino.Blazor | MAUI Hybrid |
|---|---:|---:|---:|---:|---:|
| Simplicity (25) | 5 | 4 | 3 | 2 | 2 |
| Reliability (20) | 4 | 3 | 3 | 2 | 4 |
| Maintainability (15) | 3 | 2 | 3 | 2 | 4 |
| Packaging (15) | 4 | 4 | 4 | 4 | 3 |
| Platform coverage (10) | 4 | 4 | 4 | 4 | 3 |
| Performance (10) | 5 | 5 | 4 | 4 | 4 |
| Integrations (5) | 3 | 3 | 3 | 3 | 5 |
| **Weighted (/100)** | **83** | 71 | 67 | 55 | 66 |

- **Transport:** the custom frame v2 + adaptive deflate-raw; Nino and MessagePack rejected with numbers (§9).
- **Engine:** B co-hosted, as above.

## 21. Staged strategy
1. **Now:**
   - adopt `Sts.AppHost` as the single server composition;
   - delete MAUI projects and workloads;
   - keep `Sts.Desktop` as the shell;
   - make symbol switches progressive;
   - add per-circuit bandwidth estimation and the deflate switch.
2. **Next:**
   - Developer ID signing + notarization in CI;
   - a Windows run (WebView2) of the gate;
   - one real multi-monitor session (2 displays, mixed DPI, unplug while running) to confirm the unit-tested placement logic;
   - an 8 h soak.
3. **Later:**
   - split the engine into a per-user background service plus the shell control channel;
   - remote access via Sts.Web with real auth;
   - native menus/tray only if product needs them (small native addition).

---

## 24. Answers to the 24 final questions

1. **Can we eliminate MAUI entirely?** Yes.
   - The thin PhotinoX shell covers every capability STS needs and passed the multi-window gate on macOS and Linux.
   - It needs no MAUI, XAML, workload or Catalyst.
   - Native menus, tray and drag-drop are the only gaps, and none is needed today.
2. **Is Photino a sufficiently reliable production desktop host?**
   - PhotinoX as a thin shell: yes, with mitigations already in code (UI-ready gating, hide-place-show, close via `about:blank`).
   - Original Photino.NET/Photino.Blazor: no. They crash on off-thread window creation, have no navigation policy, and have had no maintenance for 9 months.
3. **What does Photino actually lack that matters?** Nothing blocking. It lacks:
   - native menu/tray/drag-drop APIs;
   - display identity, primary flag, refresh rate and macOS display-change events (worked around: geometry keys plus a 2-s poll);
   - and it has consistent-coordinate quirks (normalised).
   Windows behaviour is unverified.
4. **Can we package it as a normal macOS app with maintainable tooling?** Yes. One 60-line script produces a hardened-runtime-signed `.app` (137 MB), zip (55 MB) and dmg (62 MB). The signed bundle passed the gate.
5. **What signing and notarization work remains?**
   - Developer ID certificate;
   - timestamped signing without `disable-library-validation`;
   - `notarytool` + `stapler`;
   - an update mechanism;
   - Windows Authenticode + installer;
   - Linux packaging (deb/Flatpak/AppImage) with the WebKitGTK dependency.
6. **Does Photino meaningfully improve development productivity?** Yes:
   - clean host build 1.9 s vs 59 s for MAUI;
   - Razor edit → build 1.1 s vs 40 s;
   - the same app runs in any browser for UI work.
7. **Is Photino's maintenance status a manageable risk?**
   - Upstream Photino: no.
   - PhotinoX: yes, if we pin versions, keep the automated gate and Linux test as a regression suite, and are prepared to vendor or fork the native layer. The fork is active (≈ 40 commits per 90 days) but has a single maintainer.
8. **How hard would a small compatibility patch be?** Small for the managed side. The native layer is ≈ 17 k lines across three platform backends; a targeted fix (like the startup race or a menu API) is days of work for someone comfortable with Obj-C++/Win32/GTK.
9. **Photino.Blazor or Photino.NET hosting Interactive Server?** Photino.**NET** (PhotinoX) hosting the Interactive Server app. It keeps one UI hosting model and gives real per-window DI scopes (circuits) with shared singletons, with no IPC base64 and no embedded-Razor multi-window problems.
10. **Should the engine run independently of the desktop application?**
    - Its *lifecycle* should be independent: start before windows, survive window closes (demonstrated).
    - Today it can live in the shell process.
    - For always-on trading, run it as a per-user service and let the shell attach (§14). The only new piece is a window-command channel.
11. **Can desktop and browser clients share one engine without unnecessary APIs?** Yes. Both are Interactive Server circuits on the same server. The only network surfaces are static assets and `/_blazor`.
12. **What caused the 1 Mbps failures?**
    - A byte-reordering bug in the v3 test proxy.
    - Reproduced; absent with netem and with the fixed proxy.
13. **Performance on poor cellular?** At 1 Mbit/s / 150 ms:
    - first chart data ≈ 1.7 s;
    - first paint ≈ 6 s cold;
    - live ticks ≈ 135–150 ms p50;
    - symbol switch ≈ 5 s today (≈ 1–2 s expected with progressive switches).
    At 512 kbit/s / 200 ms everything works, but full-window switches take 10–15 s.
14. **Does progressive history loading materially improve responsiveness?** Yes:
    - first chart data 1.7 s vs 5.7 s at 1 Mbit/s, and 0.9 s vs 1.8 s at 5 Mbit/s;
    - it should be extended to symbol switches.
15. **Can Nino or MessagePack simplify the protocol without harming performance?** No:
    - both add a copy or allocation and a slower decode (MessagePack-bin is close, Nino is 20× slower to decode);
    - neither removes meaningful code;
    - Nino is still a prerelease.
16. **Is the optimized custom binary protocol still the best solution?** Yes: single exact allocation, zero-copy decode, now versioned and validated.
17. **Does buffer reuse materially improve allocations/GC?**
    - Only on the compressed path: about 7× less allocation per frame.
    - Uncompressed frames are already a single exact allocation, which interop then owns.
18. **Which compression strategy?**
    - None by default.
    - Adaptive per circuit on slow links: deflate-raw + byte-shuffle + time-delta, decoded natively by `DecompressionStream`, with a bounded size.
    - zstd/brotli are not worth a JS/WASM decoder.
19. **How many simultaneous Interactive Server clients comfortably?**
    - 25 circuits used < 30 % of a core median and 205 MiB on 4 vCPU, with ≈ 4.7 MiB and ~1 % CPU per extra chart circuit.
    - For a single-user desktop plus a few remote browsers this is ample; dozens per core are realistic.
20. **Can UI activity interfere with trading-engine execution?**
    - The engine lag stayed below 3 ms p99 on the Mac under 12–16 streaming charts and while hidden. On the VPS it matched the idle baseline up to 25 circuits.
    - UI work runs on circuit sync contexts and the thread pool, and the engine loop is not starved.
    - Keep the strategy runner on dedicated scheduling if heavier strategies arrive.
21. **Does the selected architecture remain stable over extended operation?**
    - Yes, after fixing a real subscription leak that the first 60-minute soak exposed.
    - The fixed 60-minute soak (window churn, link changes, variable tick rates) passed 60/60 with flat memory and engine lag p99 ≈ 2–3 ms.
    - 8 h: deferred.
22. **What unresolved problems could invalidate the recommendation?**
    - PhotinoX single-maintainer risk.
    - **Windows/WebView2 not run.**
    - Multi-monitor/mixed-DPI/hot-plug not verified on hardware.
    - The unexplained intermittent gate failure (1 in 9 runs, signed bundle).
    - Wayland placement.
    - App Nap beyond 2 minutes and system sleep untested.
    - Only 60 minutes of soak after the leak fix.
    - The `?__sts=` token in URLs.
23. **What should the production client architecture look like?**
    - One ASP.NET Core server per user/machine: engine + Interactive Server UI + workspace store.
    - Browsers connect over TLS with real authentication.
    - The desktop is a PhotinoX thin shell: multiple windows/workspaces, each a circuit, with `IWindowHost` for native window management.
    - The custom v2 binary frames with an adaptive deflate switch.
    - Signed/notarized bundles per OS.
24. **Remaining feasibility questions that genuinely need investigation before implementation?** Three, all short:
    1. one Windows run of the gate + soak;
    2. one session on real multiple monitors (mixed DPI, unplug/redock);
    3. an 8 h soak (or longer) with the engine as a separate service.
    None is expected to change the design.

## Multi-monitor workstation questions (additional brief)

1. **Professional multi-monitor workspaces without MAUI?** Yes, demonstrated on the available hardware. The placement logic for multi-display layouts is unit-tested; real multi-display hardware is still to be verified.
2. **Does Photino.NET avoid Photino.Blazor's multi-window limitations?** Yes in architecture:
   - Razor runs in the server, each window is a circuit (shared singletons, per-window scopes);
   - windows open at runtime from any thread through the dispatcher.
   But **original Photino.NET still aborts on off-thread window creation**; PhotinoX throws cleanly, and the shell marshals.
3. **Does PhotinoX offer a materially better foundation?** Yes:
   - navigation policy;
   - dispatcher and application lifetime;
   - hidden `Initialize()`, monitor/work-area/state APIs;
   - .NET 11 assets;
   - active maintenance.
   One startup race found (mitigated).
4. **Can users dynamically open and detach workspaces?** Yes (gate 2, 5, 6, 8).
5. **Can all windows share a single trading engine?** Yes (one engine, one series per symbol/timeframe, subscribers counted, lease-guarded).
6. **Memory/CPU per additional WebView?** ≈ 70–75 MB RSS and ≈ 6–7 % of a core at 5 Hz.
7. **Scaling with chart count vs pixel area?** ≈ 25–30 MB and ≈ 2 % core per chart; flat across 0.9–5.3 MP.
8. **Can 8–12 charts remain responsive across multiple high-resolution windows?** Yes, on one high-DPI display: 12 charts / 3 windows at 5 Hz, all updates presented, p95 ≈ 32 ms, interaction p50 17 ms. Multiple 4K panels were not tested.
9. **Do additional windows introduce redundant server work?** No. There is one series per symbol/timeframe, and windows add circuit state only (≈ 3–5 MB).
10. **Can layouts and monitor placement be restored reliably?** Yes on one display (exact frames after reopen and relaunch). Cross-display fallbacks are unit-tested.
11. **Do these findings change the desktop host recommendation?** They sharpen it: the **PhotinoX thin shell over Interactive Server** rather than either Blazor-in-WebView package, and MAUI can be removed.

---

## Reproduction
* **Versions:**
  * .NET SDK 11.0.100;
  * PhotinoX 5.5.0 (+Native/App/Blazor 5.5.0 for the probes), Photino.NET 4.0.16, Photino.Blazor 4.0.13;
  * KLineChart (as v3), BlazorBlueprint 4.2.0, Microsoft.Data.Sqlite 11.0.0;
  * Nino 4.0.0-rc.10, MessagePack 4.0.0, ZstdSharp.Port 0.9.1, K4os.Compression.LZ4 1.3.8;
  * @msgpack/msgpack 3.1.3, fzstd 0.1.1, lz4js 0.2.0, brotli 2.2.0, esbuild 0.28.2;
  * Playwright 1.65.2; Docker images `mcr.microsoft.com/dotnet/{sdk,aspnet}:11.0`, `mcr.microsoft.com/playwright:v1.65.2-noble`, `ubuntu:24.04`.
* **Build/publish:**
  * `dotnet publish src/Sts.Desktop -c Release -r osx-arm64 -o out/sts-desktop`
  * `dotnet publish src/Sts.Web -c Release -o out/sts-web`
* **Package:** `bench/v4/package-macos.sh` (`SIGN_ID="Developer ID Application: …"` for a real signature).
* **Gate:** `STS_SCENARIO=gate STS_RESULTS=results/v4/raw STS_NAME=x out/sts-desktop/Sts.Desktop`. Other scenarios:
  * `mw` (`STS_MW=W:C:cols:ind:sym:secs:w:h`, `STS_MW_OPS=1`)
  * `soak` (`STS_SOAK_MIN`)
  * `nap`
  * `idle`
* **Chrome comparison:** `node bench/v4/mw-chrome.mjs NAME win1|win2|tabs2 CHARTS COLS SECS`.
* **VPS:**
  * `bench/v4/run-web.sh` (netem/proxy profiles)
  * `bench/v4/net-sweep.sh`
  * `CLIENT=vcircuits.mjs CLIENTS=N ./run-web.sh`
  * `bench/v4/run-linux-desktop.sh`
  * serialization: `bench/v4/serial` (`dotnet run -- out`, then `node dec.mjs out`)
* **Tests:** `cd bench/v4/tests && dotnet run -- ../../../results/v4/protocol && node js-decoder-test.mjs ../../../results/v4/protocol ../../../src/Sts.Charts/wwwroot/sts-core.js`.
* **Data:**
  * synthetic deterministic random-walk OHLCV (`MarketData`), 12 symbols;
  * no real market or broker data;
  * raw results in `results/v4/raw` (Mac), `results/v4/vps` (VPS), `results/v4/serial`, `results/v4/protocol`.
* **Measurement limitations:**
  * shared, loaded Mac (other agents);
  * single display;
  * VPS client and server share vCPUs;
  * headless software rendering on the VPS;
  * WKWebView exposes no JS heap (WebContent RSS used instead);
  * Playwright pages always "visible".
