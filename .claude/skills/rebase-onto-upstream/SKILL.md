---
name: rebase-onto-upstream
description: Replay this fork's strip commits onto a newer upstream release of com.unity.pipeline. Use when main picks up a new base package version (v1.0.0, v1.1.x, ...) and the fork branch has to be rebased onto it, or when a rebase onto that new base is already in progress and conflicting.
---

# Rebasing the fork onto a new upstream release

This repo is a fork. `main` carries upstream's releases, one commit per version; the
`upgrade-main` skill adds a new one. On top of the release commit sit the `[claude]` commits (the
project skills and `CLAUDE.md`), which replay cleanly, and two strip commits that turn the package
into an editor-only build:

| Commit | Purpose |
|--------|---------|
| `[cleanup] Remove the samples page and internal package links` | Delete `Documentation~/samples.md`; drop `repository` and `relatedPackages` from `package.json`. |
| `[removal] Remove all runtime logic, Roslyn, method reload, and code eval` | Delete everything that needs Roslyn or the IL interpreter (method reload, `script eval`, `script run`, eval telemetry), Player support and Scene Preview, and fold every runtime assembly except `Unity.Pipeline.Attributes` into `Unity.Pipeline.Editor`. |

A rebase is not a mechanical replay. Upstream keeps adding features in the categories these
commits delete, so **each commit has to be re-applied to whatever the new release contains**,
not just to the files the old diff touched. The CHANGELOG's `[Unreleased] - local fork`
section is the running record of what the fork removes; keep it current.

`Documentation~/` stays. Each strip commit prunes the docs of the features it removes: whole
pages, table-of-contents entries, index rows, and passages in the pages that remain.

## Procedure

Read the rename map before starting. Upstream renames the very things these commits delete
(v0.6 renamed hot reload to code reload, v1.0 renamed it again to method reload and split
`Runtime/Common` into `Runtime/Attributes`, `Runtime/CommandExecution` and
`Runtime/PipelineService`):

```bash
git diff --name-status -M <old-base> <new-base>
```

Back up the branch, then start the rebase (`git rebase <new-base> <fork-branch>`) and work one
commit at a time. Never `--abort`.

When a release restructures heavily (v1.0 did), most conflicts are rename/rename and
modify/delete noise, and resolving them hunk by hunk is slower and riskier than re-applying
the commit. At such a stop, reset the index and worktree to the rebased base and redo the
commit by hand, using the old commit's diff as the checklist:

```bash
git read-tree -u --reset HEAD
git show <old-commit> --diff-filter=M -- . ':!Tests'   # the edits to re-apply
```

Then `git add -A`, `git commit` (to reword it) and `git rebase --continue`.

For each commit, after the deletions, **sweep for the same category of thing in code the old
commit never saw**. The sweeps below are what actually find it.

### Never take a side without reading both

The fork's side of a conflict is a snapshot of the OLD release, so taking it wholesale
silently reverts whatever upstream added in the same region, and upstream adds things for
reasons unrelated to what the fork strips. Real near-misses:

- `EditorPipelineStartup.OnPlayModeStateChanged` (v0.7): its TypeCache restore only undid what
  the runtime driver did, but it also brackets dynamic command registrations. Keep that half.
- `PipelineRuntimeBuildProcessor` (v1.0): besides baking runtime assets, it keeps the editor's
  Run In Background override (CLI-1432) out of builds. That part survives as
  `Editor/RunInBackgroundBuildGuard.cs`.
- `EvalResponse.InvalidArgsCode` (v1.0): the test runner returns the same
  `INVALID_COMMAND_ARGS` code, so the queue's mapping to an invalid-usage exit moved to
  `CommandExecutionResponse.InvalidArgsCode` instead of going with eval.
- `job batch`'s refusal of `runtime`-tagged commands stays: a project's own commands can carry
  the tag.

The old commits were not clean either: they added UTF-8 BOMs, stripped trailing newlines, and
reverted upstream asmdef edits they had no business touching. Don't carry that forward.

### Commit 1: samples page and package links

`Samples~/` left upstream in v1.0 (samples ship in `com.unity.pipeline.samples`). Delete
`Documentation~/samples.md` and its links. In `package.json` drop `repository` (an internal
URL) and `relatedPackages` (the upstream test package, which tests features the fork strips).

### Commit 2: runtime logic, Roslyn, method reload, eval

Start with what needs Roslyn or the IL interpreter.
Delete the trees, then chase what references them:

```bash
git rm -r --ignore-unmatch CodeGen Runtime/Plugins Runtime/Compilation Runtime/MethodReload \
  Runtime/IlInterpreter Runtime/Analyzers Runtime/Telemetry Runtime/Scripting \
  Runtime/Attributes/MethodReloadAttributes.cs 'Third Party Notices.md' \
  'Documentation~/method-reload.md' 'Documentation~/filter.yml'
```

Keep the rest of `Runtime/Attributes`: since v1.0 it holds the command API (`[CliGroupCommand]`, `CommandContext`), which moves to `Editor/` with the rest below.
Then remove the commands and their helpers: eval, method reload, the method-reload `link.xml` generator and its metadata walk, push signing, the `.cs` watcher, `script run`, and their `CommandNames` entries.
Strip the eval fields out of `PipelineAnalytics`, `CommandExecutionInfo` (`EvalDetails` and `Parameters`; the command log reads `FailureKind`), `CommandExecution` and `CommandExecutionContext`, and the eval and watcher settings out of `EditorPipelineConfig`, its editor and `EditorPipelineStartup`.
In `package.json` drop `com.unity.nuget.mono-cecil`, the `methodreload` keyword and the `_upm.changelog` block.

Then Player support, Scene Preview and the assembly merge.
Delete `Runtime/PlayerSupport`, `Runtime/ScenePreview`, `Editor/Previews/ScenePreview`, `Editor/BuildProcessors`, the Pipeline Runtime settings page (`RuntimePipelineConfigEditor`, `RuntimePipelineSettingsProvider`, `RuntimePipelineSettingsCommands`), `RuntimeInstanceDescriptor`, and every `runtime`-tagged command (`console write` is one) with the helpers only they use (`RuntimeHitTest`, `RuntimePanels`).
Delete the pages `commands/runtime.md`, `runtime-setup.md`, `run-in-development-build.md` and `scene-preview.md`, after moving the `console get/status/clear` docs into `commands/editor-lifecycle-and-observability.md`.
The reference pages that stay (server API, connections, descriptor file, custom commands) mix Player and eval passages in with the Editor ones, so read each of them.
Upstream also ships `.claude/skills/unity-pipeline`: take its new version of the skill and the evals, then strip the same features from both.

Move everything left under `Runtime/` to the same path under `Editor/`, with each `.cs.meta`,
except `Runtime/Commands/ConsoleCommand.cs` (to `Editor/Console/`, namespace
`Unity.Pipeline.Console`), and `VisualElementCaptureSupport.cs` and `ScreenSpace.cs` (to
`Editor/Commands/Capture/`, namespace `Unity.Pipeline.Editor.Commands.Capture`). Where a folder
exists on both sides, keep `Editor/`'s folder `.meta`. Delete `Runtime/AssemblyInfo.cs` and
`Runtime/Unity.Pipeline.asmdef`: the editor assembly already grants test access (in
`PipelineTransactionLog.cs`). Keep the asmdef and `AssemblyInfo.cs` in `Attributes/`, with
`includePlatforms` set to `Editor`.

Moved code carries `#if UNITY_EDITOR ... #else <player branch>` blocks. Resolve them as if
`UNITY_EDITOR` were always defined; the helper keeps the live branch, drops dead ones and
simplifies compound conditions, and stops on anything it cannot simplify. It does not see
`case RuntimePlatform.WindowsPlayer:` labels, which are dead too:

```bash
python .claude/skills/rebase-onto-upstream/resolve_editor_ifs.py <moved .cs files>
```

`CommandRegistry.PackageAssemblyNames` ends as `Unity.Pipeline.Attributes`, `Unity.Pipeline.Editor`
and the optional `Unity.Pipeline.Editor.Previews.Gltf`, and `Editor/Unity.Pipeline.Editor.asmdef`
references only `Unity.Pipeline.Attributes`. Upstream's `Unity.Nuget.Newtonsoft-Json` entry is not worth keeping: that
package ships a plain precompiled DLL with no asmdef, so `overrideReferences: false` already
pulls Newtonsoft in and the by-name reference resolves to nothing, which Unity accepts in silence.

## Sweeps (run after every commit, before staging)

```bash
# Dangling references to anything deleted.
grep -rn --include=*.cs -lE 'MethodReload|CodeReload|IlInterpreter|EvalUsage|EvalResponse|EvalAnalytics|Roslyn|PushEnvelope|PushSign|PushVerif|RuntimePipeline|Unity\.Pipeline\.Config|Microsoft\.CodeAnalysis|RunScript|EvalTelemetry|FrameStatsSampler|ScenePreview|ContentArchive|PipelineBuildSymbols' .

# Assembly references to assemblies that no longer exist.
grep -rn 'IlInterpreter\|CodeGen\|Mono.Cecil\|CodeAnalysis\|ScenePreview' --include=*.asmdef --include=*.json .

# Prose about removed features, in code and docs.
grep -rn -i -E '\beval\b|script run|method.?reload|roslyn|interpreter|arbitrary code|evaluate code|runtime server|in a player' --include=*.cs --include=*.md .
```

The auth token's wire name is `evalToken`; those mentions stay. Also check that no
`using Unity.Pipeline.<X>;` names a namespace nothing declares any more, that no `.meta` is
orphaned, and that no doc links to a deleted page:

```bash
grep -rh --include=*.cs '^using Unity\.Pipeline' . | sort -u
grep -rh --include=*.cs '^namespace ' . | sed 's/.*namespace //' | sort -u
```

Comments count: a comment that describes removed machinery is stale documentation, so rewrite
or delete it.

## Verifying

Upstream's tests moved to the separate `com.unity.pipeline.tests` package in v1.0, and it tests
the features the fork strips. The fork's own commands keep theirs under `Tests/Editor/`.
Verification is a headless compile against a throwaway project, plus those tests:

```bash
SCRATCH=<scratch dir>/pipeline-verify
EDITOR_VERSION=6000.7.1f1   # any installed 6000.x
mkdir -p "$SCRATCH"/{Assets,Packages,ProjectSettings}
printf 'm_EditorVersion: %s\n' $EDITOR_VERSION > "$SCRATCH/ProjectSettings/ProjectVersion.txt"
cat > "$SCRATCH/Packages/manifest.json" <<JSON
{
  "dependencies": {
    "com.unity.pipeline": "file:$(git rev-parse --show-toplevel)",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.screencapture": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0"
  }
}
JSON
"/c/Program Files/Unity/Hub/Editor/$EDITOR_VERSION/Editor/Unity.exe" -batchmode -nographics -quit \
  -projectPath "$SCRATCH" -logFile <scratch dir>/compile.log -accept-apiupdate
```

Exit 0 and no `error CS` in the log means every assembly built. Check
`Library/ScriptAssemblies` too: after the removal commit it holds only `Unity.Pipeline.Editor.dll` and
`Unity.Pipeline.Attributes.dll`.

Code behind a version define is skipped without the package it needs, so compile a second project
that also has `com.unity.test-framework`, `com.unity.cloud.gltfast`, `com.unity.multiplayer.playmode`
and `com.unity.modules.terrain`. It also builds `Unity.Pipeline.Editor.Previews.Gltf.dll`.
Run the fork's tests there, with `"testables": ["com.unity.pipeline"]` in its manifest:

```bash
"/c/Program Files/Unity/Hub/Editor/$EDITOR_VERSION/Editor/Unity.exe" -batchmode -nographics -runTests \
  -testPlatform EditMode -projectPath <second project> -testResults <scratch dir>/results.xml \
  -logFile <scratch dir>/tests.log -accept-apiupdate
```

Read the test counts off the root element of `results.xml`. `testables` defines
`UNITY_INCLUDE_TESTS`, without which the test assembly is silently skipped.

Check the intermediate commits too, not only the tip: `git worktree add --detach` a worktree
per commit and point the scratch project's manifest at it. A commit that does not build is a
broken bisect.

To fold a fix into an earlier commit without `rebase -i`:

```bash
git branch -f fixup <commit>
git worktree add <scratch dir>/wt fixup     # edit there, then:
git -C <scratch dir>/wt commit -q -a --amend --no-edit
git rebase --onto fixup <commit> <fork-branch>
```

## Consumers

The fork has no `Unity.Pipeline` assembly, and `Unity.Pipeline.Attributes` is Editor-only. An
asmdef that declares commands references `"Unity.Pipeline.Attributes"` and must be Editor-only.
Keep that assembly name: URP's own `Unity.RenderPipelines.Core.Editor.CLI` references it from Unity 6.7 on.
