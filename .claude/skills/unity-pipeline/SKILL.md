---
name: unity-pipeline
description: Drives a running Unity Editor through the com.unity.pipeline package to compile, run tests, enter Play Mode and capture screenshots. Use when asked to drive, test, debug or inspect a live Editor.
---

# Unity Pipeline (agent control)

Invoke commands with `unity command <group> <name> [args]` (`unity cmd` is the same). Each
Editor runs one server on `7800-7849`, which starts with the Editor.

## Before you start

1. Read the project's Editor version in `ProjectSettings/ProjectVersion.txt`. Some commands need a
   minimum version (section 2), so pick the steps that match it.
2. Read the [Topic map](#topic-map) pages for the task, and read them again if a step fails: what
   you know about this package may be for another version.
3. Before changing the project, check that the user can roll back, for example that the project is
   under version control. If they can't, ask before you go on: a change they can't undo is theirs to
   accept. Don't commit their work yourself.
4. Do only what the user asked. Don't change unrelated assets, settings or files: the user has to
   review everything you leave behind.

## 1. Connect to the Editor

**Always pass `--project-path <project>`, set `UNITY_PROJECT_PATH`, or run `unity` from inside the
project folder.** A project folder holds exactly one Editor, so this is unambiguous and reads the
Editor's port and token straight from the project. Without it every call searches the running
Editors, which costs a second or more each time. Don't use `--port`, `--pid` or `--instance` unless
the user asks for them.

**Before the first call to an Editor, run `unity pipeline editors --json`** and find the entry
whose `projectPath` is the project. If `safeMode.detected` is `true`, the Editor is in Safe Mode
(it opened with compile errors) and its server doesn't answer: stop and tell the user, who must
fix the errors or leave Safe Mode in the Editor. Calls to it fail with "Pipeline server isn't
reachable" and don't mention Safe Mode, so retrying won't help. `safeMode` is `null` when the
Editor is not in Safe Mode.

```bash
export UNITY_PROJECT_PATH=<project>   # once per shell; every call below then targets this Editor
unity pipeline install                # add the package to the project, if it is missing
unity status --until-ready            # wait for an Editor that is starting
unity command editor status           # confirm the Editor server answers
```

An Editor that was already open picks up the package on its next refresh, usually when its window
regains focus. Until then `unity status` reports `STATUS_PIPELINE_LOAD_PENDING`; if that persists,
ask the user to switch to the Unity Editor window.

**Exit codes** tell "rewrite the invocation" from "the Editor failed" from "try again":

| Exit | Meaning | What to do |
|------|---------|------------|
| `2` | Bad arguments. Nothing ran. | Fix the command line; the error names the problem. Don't retry unchanged. |
| `6` | The command ran and failed. | Read the error. Retrying the same invocation will not help. |
| `8` | Tests ran and some failed. | Read the failures; fix them before re-running. |
| `12` | No Editor answered. | Expected for a few seconds during a domain reload (after a recompile, entering Play Mode): run `unity wait ready`, then retry. If it lasts, the Editor is closed or blocked. |
| `13` | Unknown command, or the command found nothing. | For an unknown command, pick from the candidates the error lists by what you meant, reading each one's effect and description; none is the one to run by default. Look further with `unity command --query <term>`. |
| `14` | Timed out. | "did not start" means another command held the Editor and nothing ran: retry once it is free. "did not complete" means it ran and may still be running: check the result before repeating a command that changes anything, or the change can happen twice. |

## 2. Keep the Editor responsive

An Editor driven from a terminal is unfocused, and Unity then throttles or stalls updates, compiles
and the game loop. Do this before any other work:

```bash
unity command editor set_auto_tick --enabled true   # the Editor keeps updating while unfocused
```

Auto tick lasts until the Editor quits; set it again after a restart. When you are done driving the
Editor, put auto tick back the way you found it. It should be off by default.

```bash
unity command editor set_auto_tick --enabled false
```

In Play Mode the game also needs **Run In Background**, or it pauses while the Editor is unfocused.
Enter Play Mode with the Pipeline command, which turns it on for that session and restores the
project's value on exit:

```bash
unity command editor.playmode start    # Run In Background on until play mode exits
unity command editor.playmode stop
```

For a Play session you did not start, use `unity command editor.playmode set_run_in_background --enabled true`.
`editor status` reports `runInBackground`.

`editor.playmode start` runs the open scene as one instance, never virtual players. Run a Play Mode
scenario with the scenario commands (`editor.playmode start_scenario` and the others in that group).
They need Unity 6000.3+ and the `com.unity.multiplayer.playmode` package; without both they don't
exist, so check that `unity command editor.playmode` lists them.
On 6000.5+ `editor.playmode start` refuses while a scenario is active.

**A command that hangs usually means a modal dialog is open.** `unity command editor status` answers
even then; `status: "blocked_by_dialog"` means stop retrying and tell the user what the dialog says
(`dialog.title`, `message`, `buttons`). Don't press a button yourself.

## 3. Discover commands, don't guess

```bash
unity command                  # every command group, with its command count
unity command <group>          # the group's commands, each with its flags (? marks optional) and help
unity command --query <term>   # search names, descriptions and tags
```

This skill covers only the core loop. Scenes, GameObjects, assets, prefabs, animation, builds,
packages, settings and the rest each have a group: list it before using it, and look for a command
before writing one (section 7). Add `--result-only` to print only the command's result.

`unity command <group> <name> --help` prints the generic usage, not that command's flags: read them
from `unity command <group>`.

## 4. Edit, compile, test

```bash
# 1. Edit C# files on disk.

# 2. Recompile, and wait until the compile and its domain reload are over.
unity command script recompile --wait
#    A failed compile exits 6 and prints its "errors" array: fix them before testing.

# 3. Run tests, filtered to keep the run short.
unity command test run --mode editor --filter MyFixture.MyTest
unity command test run --mode playmode --async-tests true --wait   # waits through the reload
```

`--wait` prints the final status and exits with its outcome: 6 for a failed compile, 8 for failed
tests, 14 when `--timeout` (default 600 s with `--wait`) runs out. Connection errors during the reload are
handled for you: don't poll `script recompile_status` or `test status`.
With a CLI that has no `--wait`, poll `script recompile_status --id <id>` or `test status --id <id>`
from the reply's `operation` until the status is final.

`test run` modes: `editor` (default), `playmode`, `all`; the last two need `--async-tests true`.
`--filter-type` is `testName`, `assembly` or `category`. Use `unity command test list` to see the tests.
A domain reload drops a synchronous run: abort it with `unity command test cancel`, then run the
tests with `--async-tests true --wait`. If a failing run returns an opaque result, re-run it with a
narrower `--filter`.

## 5. Waiting

A domain reload ends every wait inside the Editor, so a compile, an asynchronous test run or a
build is waited on from the CLI. `--wait` works on any `unity command`: it waits for the operation
the command returned, or, after a command that can reload the domain (entering Play Mode, changing
packages or defines), until the Editor is ready again. Otherwise it returns at once.

| Waiting for | Use |
|-------------|-----|
| A compile, an asynchronous test run, a build | `--wait` on `script recompile`, `test run --async-tests true`, `build run` |
| An operation started without `--wait` | Pipe its JSON result to `unity wait operation` |
| The Editor to serve commands again after a domain reload | `unity wait ready` |
| A value in the running game or the Editor | `job wait` |
| A long EditMode run | `--detach`, then `unity job wait <job-id>` |
| An Editor that is starting | `unity status --until-ready` |

```bash
unity command script recompile --json | unity wait operation
```

```bash
unity command job wait --condition '{"member":"UnityEngine.Time.time","op":"greaterThan","value":5}'
```

A `job wait` holds every other command until it ends, so use it only for something already in
motion and shorter than 30 s. When the condition depends on a command you still have to send, add
`--async true` and poll `unity command job wait_status --wait-id <id>`. `--on-met` captures the Game view in
the frame the condition holds. An async wait does not survive a domain reload.

## 6. Fewer, smaller calls

Each call costs a process start and a turn. Group them:

```bash
# Several commands in one request; a later one can use an earlier result.
unity command job batch --operations '[
  {"command":"gameobject create","params":{"name":"Ball"}},
  {"command":"component add","params":{"target":"$0.instanceId","type":"Rigidbody"}}]'

# Only the console entries logged since the last read: pass back the cursor and session it returned.
unity command console get --level error --since <cursor> --since-session <session>
```

`job batch` takes `--dry-run true` to validate and `--result-fields` to trim results. It refuses
`script recompile`, `test run` and the play mode commands. By default it is transactional, and then
it also refuses any command that isn't read-only or declared `Revertible`, such as asset, file and
settings writes: pass `--transactional false` for those.

Always give a `capture` command `--output-path`: without it the image comes back inline as base64.

## 7. Running C# in the Editor

Use a command when one exists. Otherwise write a project command: a static method in an Editor
assembly tagged `[CliGroupCommand(Group, "description", Effect = CommandEffect.ReadOnly)]` (declare
the `Effect`; a command that changes things isn't `ReadOnly`). It is callable as
`unity command <group> <name>` after the next recompile, with argument parsing, `--format json` and
exit codes for free. Refer to `creating-commands.md`.

**Build players with `unity command build run --confirm true --wait`**, not
`BuildPipeline.BuildPlayer` in a command of your own, which stops on Unity's save prompt when a scene
is unsaved. `--wait` returns the final `build status` and exits non-zero when the build fails; no
polling.

## Final checks

1. Check that the project has zero console errors:
   ```bash
   unity command console status              # groundTruth.consoleErrors must be 0, compilationFailed false
   unity command console get --level error   # read any errors it reports
   ```
2. If you changed runtime behaviour, enter Play Mode (`unity command editor.playmode start`), exercise
   the change, and check it: read back the `Debug.Log` lines you added with `unity command console get`,
   or look at the result with `unity command capture game_view --output-path Screenshots/check.png`.
   Then stop Play Mode and remove those lines unless the user wants them kept.
3. If the fix doesn't work, go back and reread the relevant [Topic map](#topic-map) pages before you
   try again, rather than retrying from memory.

## Final report

End with a short report to the user:

- What you changed, by file, and the commands that verified it (test results, console status).
- Side effects: auto tick left on when it was off before (refer to section 2), Play Mode still
  running, files written outside `Assets/` (such as screenshots).
- Anything the user must do or decide next, such as a failure you could not fix or a dialog only
  they can dismiss.

## Topic map

The Pipeline package ships its documentation in its `Documentation~` folder. For a registry or Git
install that is `<project>/Library/PackageCache/com.unity.pipeline@*/Documentation~/`. Only read what
you need. Don't use the pages published at docs.unity3d.com: they also describe features that this
package doesn't have.

| Topic | Page |
|-------|------|
| Connecting to an Editor, ports, `--project-path` | `connectivity.md` |
| `editor status`, `editor set_auto_tick`, Run In Background, modal dialogs, `console get` / `console status` | `commands/editor-lifecycle-and-observability.md` |
| Creating and attaching scripts, `script recompile` | `commands/scripts.md` |
| Compiling and running tests | `commands/build-and-compilation.md` |
| `job wait`, waiting across a domain reload | `commands/wait.md` |
| `job batch` | `commands/batch.md` |
| Screen capture | `commands/capture.md` |
| Writing a command for the project | `creating-commands.md` |
| Play Mode scenarios, virtual players, clones | `commands/multiplayer-play-mode.md` |
| Multiplayer roles | `commands/multiplayer-roles.md` |
