# com.unity.pipeline

Unity package for **remote-controlling a running Unity Editor over HTTP**.
A client (CLI, CI, or an agent) connects and executes registered commands: recompile,
run tests, play-mode control, status and heartbeat.

This is a fork that strips upstream down to an editor-only package: no assembly here ships in
a player build. The CHANGELOG's `[Unreleased] - local fork` section lists what was removed
(method reload, `script eval`/`script run`, Player support, Scene Preview). The `upgrade-main`
skill commits a new upstream release on `main`, and the `rebase-onto-upstream` skill replays the
fork onto it.

## Layout (standard UPM package)

| Folder | Assembly | Notes |
|--------|----------|-------|
| `Editor/` | `Unity.Pipeline.Editor` | HTTP server, command registry, models, console capture, commands, test runner. |
| `Editor/Attributes/` | `Unity.Pipeline.Attributes` | The command-authoring API. URP references this assembly by name from Unity 6.7 on. |
| `Editor/Previews/Gltf/` | `Unity.Pipeline.Editor.Previews.Gltf` | glTF previews. Built only when `com.unity.cloud.gltfast` is installed. |
| `Tests/Editor/` | `Unity.Pipeline.Tests.Editor` | Tests for the fork's own commands. Built only with `UNITY_INCLUDE_TESTS`, so a project lists the package under `testables` to run them. |
| `Documentation~/` | none | User docs: command reference, connectivity, authoring guides. Unity does not import it. |

Upstream's own tests live in the separate `com.unity.pipeline.tests` package, which also covers the
features this fork strips. `RecordingCommandHost` lets a test call a command method directly.

## Architecture entry points

- **`Editor/Common/BasePipelineServer.cs`**: HTTP listener and routing (`/api/exec`,
  `/api/status`, `/api/commands`, ...). Subclassed by `Editor/EditorPipelineServer.cs`.
- **`Editor/EditorPipelineStartup.cs`** (`PipelineServerStartup`): `[InitializeOnLoad]` static
  owner of the live editor server; survives domain reloads; auto-enables autotick.
- **`Editor/EditorPipelineConfig.cs`**: settings stored as JSON under `UserSettings/`, edited on
  Project Settings > Pipeline > Editor (`Window/Pipeline/Editor Settings...`).
- **`Editor/Attributes/`**: the command-authoring API (`[CliGroupCommand]`, `[CliArg]`,
  `CommandContext`, `ExitCode`).
- **`Editor/CommandExecution/`**: `CommandRegistry` (discovers commands through
  `TypeCacheCommandDiscovery`), the executor and the command queue.
- **`Editor/PipelineService/`**: endpoint registry, the instance descriptor
  (`Library/Pipeline/.unity-pipeline-port`) and the Pipeline protocol transport.
- Commands live under `Editor/Commands/`, grouped by area (Assets, Scenes, GameObjects, Prefabs,
  Scripts, Build, PackageManager, ProjectSettings, Profiling, Memory, ...). A command's full name
  is `<group> <name>`, such as `script recompile`.
- **`Editor/Authoring/`**: helpers shared by state-changing commands: `AuthoringUndoScope`
  (collapses a command's `Undo`-registered mutations into one step) and `ProjectPaths`/`ObjectResolver`
  (authoring-root path resolution and object handles). Destructive or overwriting commands gate
  on `confirm`/`dry-run` inline (see `asset delete`). Structured multi-field command args
  implement `IStructuredCommandInput` (`Editor/Common/`).

## Driving and verifying

Use the **`unity-pipeline` skill**, which drives the live editor through the `unity` CLI. The
auth token is the `evalToken` field in the port file
`<liveProject>/Library/Pipeline/.unity-pipeline-port`, sent as `Authorization: Bearer <token>`.

Edit and verify loop: make a logical change (it may span several files), run
`unity command script recompile`, then poll `script recompile_status`. The server keeps the
editor ticking while unfocused, so compiles proceed even when focus is elsewhere.

Without a live editor, compile headlessly against a throwaway project, as described under
"Verifying" in the `rebase-onto-upstream` skill.

## Conventions

- Private instance fields: `m_PascalCase`. Private static fields: `s_PascalCase`. Consts: `PascalCase`.
- Don't `git commit`/`push` without an explicit request.
- Changelog entries: `[JIRA-KEY] <one short clause>` in Unreleased. No justification: state what
  changed, stop. Plain English, minimal code snippets and API names: describe the change, don't
  quote the implementation.
