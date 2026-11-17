# Editor lifecycle & observability commands

Commands to control Editor play mode, focus, and menus, and to observe the Editor's state, console, and performance.

### `editor.playmode start`
Enter Unity Editor play mode. Turns Run In Background on until play mode exits, so the game keeps running while the Editor is unfocused.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `run-in-background` | no | `true` | Turn Run In Background on for this Play session (`true`), or keep the project's own value (`false`) to reproduce how the game behaves when it loses focus. |

**Returns:** nothing. It logs `Entering play mode.` (or `Already in play mode.`, still a success) at the `info` level.
**Notes:** An Editor driven from a terminal is usually unfocused, and Unity pauses the player of an unfocused Editor whose Run In Background (`Application.runInBackground`) is off: Play mode stops at the first frame while `editor status` still reports `"playing"`. Auto-tick ([`editor set_auto_tick`](#editor-set_auto_tick)) doesn't prevent this.

When the project's value is off, the command turns Run In Background on with the same recorded override as [`editor.playmode set_run_in_background`](#editorplaymode-set_run_in_background), and logs so at the `info` level: `Run In Background on until play mode exits; the project's value, off, is restored then and builds keep it`. The project's value comes back when the Editor returns to Edit mode, through `editor.playmode stop` or the Stop button, or right away if Unity refuses to enter Play mode. A build and `ProjectSettings/ProjectSettings.asset` always keep the project's own value. During the session, game code reads `Application.runInBackground` as `true` and isn't sent `OnApplicationPause` when the Editor loses focus. With `run-in-background` set to `false` and the project's value off, it logs a warning that the game pauses while the Editor is unfocused. Entering Play mode from the Editor's Play button changes nothing.

While scripts have compile errors the command fails without entering Play mode; fix them and run `script recompile` first.

### `editor.playmode set_run_in_background`
Override the project's Run In Background Player Setting so the Play-mode player loop keeps running while the Editor is unfocused.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `enabled` | no | `true` | Turn the override on (`true`), recording the project's own value so it can be restored later — or stop the override and restore the project's own value (`false`), unless the "Ensure editor runs in background in PlayMode" setting is still forcing it on right now. |

**Returns:** `{ runInBackground, overridden, projectValue }` — the live Run In Background value, whether an override (the command's or the Play-mode setting's) is holding it, and the project's own value. A sentence describing the state is logged at the `info` level; with `enabled: false` while the "Ensure editor runs in background in PlayMode" setting still forces it on, it is a warning instead.
**Notes:** [`editor.playmode start`](#editorplaymode-start) already turns Run In Background on for the Play session it starts. In a Multiplayer Play Mode clone, this command changes that clone's value in memory only and records no override: clones share the main project's settings file, where the override record belongs to the main Editor. Use this command to keep it on across Play sessions, or during a session to take over from the one `editor.playmode start` made. The override lasts until reverted or until the Editor quits. Its record lives in the same `UserSettings/Packages/com.unity.pipeline/EditorPipelineConfig.json` file as the rest of the editor server's settings, which is per-user and not version-controlled. If you turn Run In Background off yourself while the override is active, your value wins and the override ends; run the command again to bring it back. An Editor restart reloads the project's own value, which reads the same way, so an override from the command does not survive a restart. It stacks with, and survives independently of, the "Ensure editor runs in background in PlayMode" project setting (Project Settings > Pipeline > Editor): either one alone is enough to force Run In Background on, and it comes back off only once neither still calls for it. In the Editor, Run In Background is the project's Player Settings value — a build always uses the project's own value regardless of either override, and saving the project or quitting the Editor writes the project's own value to `ProjectSettings/ProjectSettings.asset`, so neither override can leak into a shipped build or into version control.

### `editor.playmode stop`
Exit Unity Editor play mode.

No parameters.

**Returns:** nothing. It logs `Exiting play mode.` (or `Already in edit mode.`, still a success) at the `info` level.

### `editor.playmode pause`
Toggle pause state of Unity Editor play mode (calling it again while paused resumes play mode).

No parameters.

**Returns:** `{ paused }`, the pause state after the toggle.
**Notes:** Outside play mode it changes nothing and fails (`Failed`, exit 6) with an error on stderr.

### `editor status`
Get detailed Unity Editor status and state information.

No parameters.

**Returns:** `StatusResponse` — `{ status, compiling, domainReloadInProgress, codeLoadCount, autoRefresh, playMode, runInBackground, lastHeartbeat, projectPath, unityVersion, … }`, the same shape `/api/editor_status` answers with.
**Notes:** Immediate: it doesn't wait for the commands before it, only for the main thread. In Play mode the response also carries `frameCount` (`Time.frameCount`) and `playerLoopTicking` (whether the frame count advanced in the last second, `false` while paused). Both keys are absent in Edit Mode. The response always carries `runInBackground` (`Application.runInBackground`, the setting; `playerLoopTicking` is whether frames actually advance). `/api/status` carries the same three keys in Play mode only; see [Play mode and the player loop](../connectivity.md#play-mode-and-the-player-loop).

`editor status` also always carries:

- `codeLoadCount`: how many times scripts have loaded in this Editor session. It is 1 after the Editor starts and goes up by one each time scripts reload. If it changes between two reads, scripts reloaded in between. It resets when the Editor restarts.
- `autoRefresh`: the Editor's Auto Refresh preference, `"enabled"`, `"disabled"`, or `"enabled_outside_play_mode"`. When it isn't `"enabled"`, Unity doesn't pick up new or changed scripts on its own, so they don't compile until the Asset Database refreshes; run `script recompile` to refresh it.

### `editor focus`
Bring the Unity Editor window to the foreground.

No parameters.

**Returns:** nothing. It logs which view it focused at the `info` level. When the Editor's internal window API can't be found or the focus call throws, it exits `Failed` (6) with the reason on stderr.
**Notes:** `MainThreadRequired = true`.

### `editor invoke_menu`
Execute an Editor menu item by path, or list available items when no path is given.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `path` | no | `–` | Menu item path to execute, e.g. "Assets/Reimport All". Omit to list available menu items. |

**Returns:** with a `path`, `{ path }` of the item it executed; without one, one record `{ path }` per available menu item, with the count logged at the `info` level. A path that doesn't exist or is disabled exits `NotFound` (13); `File/Exit` exits `InvalidUsage` (2), pointing to `editor quit`; a menu item that throws exits `Failed` (6). The reason is on stderr.
**Notes:** `MainThreadRequired = true`.

### `editor quit`
Quit the Editor without a save prompt. Fails if scenes or a prefab have unsaved changes, unless `--save` or `--discard` is passed.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `save` | no | `false` | Save every dirty open scene and the open prefab before quitting. Fails if a dirty scene has never been saved. |
| `discard` | no | `false` | Quit without saving unsaved scenes or prefab changes. |
| `exit-code` | no | `0` | Exit code for the Editor process |

```bash
unity command editor quit             # fails and lists the unsaved scenes, if any
unity command editor quit --save      # saves them, then quits
unity command editor quit --discard   # drops them, then quits
```

**Returns:** `EditorQuitResult` (`quitting`, `exitCode`, `saved`, `discarded`). Unsaved changes without `--save` or `--discard`, a failed save, or `--save` in Play Mode exit `Failed` (6) with guidance on stderr; `--save` with `--discard` exits `InvalidUsage` (2).
**Notes:** `MainThreadRequired = true`. The Editor exits shortly after the reply is sent. In Play Mode, `--save` is refused; stop Play Mode first or pass `--discard`. Not batchable.

### `editor set_auto_tick`
Keep the editor ticking while unfocused by forcing EditorApplication.SignalTick at a throttled rate.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `enabled` | no | `true` | Turn auto-tick mode on (true) or off (false) |
| `interval-ms` | no | `16` | Minimum milliseconds between forced ticks. 0 = every update (max rate, pegs a CPU core). Default 16 (~60Hz). |
| `persist` | no | `true` | Persist this choice to SessionState so it survives a domain reload. Set `false` for a one-off/expensive setting (e.g. `interval-ms=0`) that should revert to the last persisted choice (or the default) after the next recompile instead of sticking for the rest of the session. |

**Returns:** `{ enabled, intervalMs, persisted }` — the auto-tick state after the call, and whether it was persisted. What changed is logged at the `info` level. Exits `Failed` (6) when the Editor's internal tick API can't be found.
**Notes:** `MainThreadRequired = true`. Persisted in SessionState by default: your enabled/interval choice survives a domain reload (dies with the editor process/session). Auto-tick keeps the Editor's update loop, and with it compiles, test runs and command handling, at full rate while the Editor is unfocused. Unity runs `EditorApplication.delayCall` only while the Editor has focus; auto-tick runs it for an unfocused or minimized Editor, every 150 ms as Unity does. It doesn't keep Play mode running: an unfocused Editor pauses its player unless Run In Background is on, which [`editor.playmode start`](#editorplaymode-start) handles.

Use `persist=false` for a change you only want in effect until the next unrelated recompile — e.g. a short profiling run at `interval-ms=0` (pegs a CPU core) or a one-off test/CI script — so it can't outlive its purpose and silently burn CPU for the rest of the session. Leave `persist` at its default `true` for a setting you want to remain in effect across recompiles, such as the normal always-on 16ms tick.

### `console get`
Get captured Unity console output (supports tail, level filtering, and follow via a cursor).

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `tail` | no | `100` | Maximum number of most-recent entries to return |
| `level` | no | `log` | Minimum severity to include: log | warn | error |
| `since` | no | `-1` | Cursor: only return entries newer than this seq. Use the 'cursor' from a previous response to follow. |
| `since-session` | no | `–` | Session the `since` cursor came from: pass the `session` from a previous response. A cursor from another session is refused and the tail returned with `reset=true`. |

**Returns:** `ConsoleLogResponse`, one result: its entries travel with the `cursor` and `session` that follow them.
**Notes:** `MainThreadRequired = false`.

A cursor is only meaningful paired with the `session` that issued it. Sequence numbers restart from
zero when the Editor restarts (the buffer is persisted under `Temp/`, which Unity deletes at every
launch), so a cursor from an earlier session names different entries. Always echo `session` back as
`since-session`; when the pair cannot be honored the response sets `reset=true`, returns the tail
instead of nothing, and gives you a fresh `cursor`/`session` to adopt.

Beyond the entries, the response carries:

- `counts` — errors/warnings/logs the buffer currently retains, before the level filter and `tail`.
- `groundTruth` — what the Editor itself reports: `compilationFailed`, `compiling`, the Editor
  console's own `consoleErrors`/`consoleWarnings`/`consoleLogs`, whether the buffer has been
  `seeded` from the console's store, and `ageMs` for how stale the sample is.

`groundTruth.consoleErrors` exceeding `counts.error` means the Editor console is showing entries the
buffer does not hold. That is expected for output produced before the package was first imported;
otherwise it is the signal that something was missed.

### `console status`
Console ground truth and buffer counters without pulling entries: compile-failure flag, Editor
console counts, and the buffer's retained counts and cursor.

No parameters.

**Returns:** `ConsoleLogResponse` with an empty `entries` array.
**Notes:** `MainThreadRequired = false`. Cheap enough to poll in a loop while a compile runs; use
`console get` when you want the entries themselves.

### `console clear`
Clear the captured log buffer and the Unity Editor console.

No parameters.

**Returns:** `{ cleared: true }`
**Notes:** Editor compile errors are logged as sticky entries, which Unity's own clear skips, so they remain in the Console window until the next compile completes.
Clearing keeps the cursor, so a client following `console get` sees `dropped=true` on its next poll
rather than silently skipping the window that was cleared.

### `diagnostics get_performance`
Read render, memory, and frame-timing stats (structured, read-only).

No parameters.

**Returns:** `PerformanceStats` — `{ render, memory, frameTiming }`.

### `diagnostics run_audit`
Run a Project Auditor static-analysis scan. Returns immediately; poll `diagnostics audit_status` until status is `completed`, then read the CSV.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `categories` | no | `–` | Comma-separated issue categories to scan (e.g. `Code,ProjectSetting,Texture`). Default: all categories. An unknown name is rejected with an error listing the valid values. |
| `output-path` | no | `–` | CSV output path (absolute, or relative to the project root). Defaults to `<project>/Temp/pipeline-audit/<scanId>.csv`. |

**Returns:** `object` — `{ status: "scanning", scanId, csvPath }`. Exits `InvalidUsage` for an unknown category, and `Failed` when Project Auditor is absent or a scan is already queued or running, with the reason on stderr.
**Notes:** Requires Project Auditor in the Editor. Only one scan runs at a time (a second call fails). Not cancellable: stop polling to abandon a scan.

### `diagnostics audit_status`
Get the status of the last audit: `idle` | `scanning` | `completed` | `failed` | `interrupted` | `unavailable`.

No parameters.

**Returns:** `AuditStatus` (JSON) — `issueCount` and `csvPath` are populated when `completed`; `error` when `failed`; `message` when `unavailable`.
**Notes:** `MainThreadRequired = false`, so it answers while a scan holds the main thread (Code analysis compiles assemblies). `interrupted` means a domain reload killed an in-flight scan — re-run `diagnostics run_audit`.

#### Project Auditor prerequisites

`diagnostics run_audit` needs both Project Auditor **and** its rules:

- **Project Auditor absent** — `diagnostics run_audit` fails immediately, and `diagnostics audit_status` reports `unavailable`.
- **Rules absent** — when Project Auditor ships as a built-in editor module, its rules (descriptors,
  API/obsolete databases, Roslyn analyzers) come from the separate `com.unity.project-auditor-rules`
  package. Without it Project Auditor registers no analysis modules and cannot analyze anything, so
  `diagnostics run_audit` returns `scanning` and the first `diagnostics audit_status` poll reports `unavailable` with a message
  naming the package to install. It never reports an empty `completed` scan, which would read as a
  clean project.

The CSV columns are `Category, Severity, Areas, Description, RelativePath, Line, DescriptorId, Recommendation`;
only diagnostics (things to fix) are emitted, not raw inventory rows.

### `authoring get_root`
Get the base folder (under Assets/) that bare authoring paths resolve against.

No parameters.

**Returns:** `{ root }`, the authoring root, e.g. `{ "root": "Assets" }`.

### `authoring set_root`
Set the base folder (under Assets/) that bare authoring paths resolve against and are confined to. Use 'Assets' for full project access.

| Parameter | Required | Default | Description |
|-----------|----------|---------|-------------|
| `root` | yes | `–` | Project-relative folder under Assets/, e.g. Assets/AgentWork. Use 'Assets' to allow the whole project. |

**Returns:** `{ root }`, the authoring root now in effect.
**Fails:** `InvalidUsage` for a root outside `Assets/` or containing `..`.

See [Creating commands](../creating-commands.md) and [Connectivity](../connectivity.md).
