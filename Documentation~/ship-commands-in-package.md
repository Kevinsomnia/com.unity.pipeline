---
uid: ship-commands-in-package
---
# Ship commands in your own package

Add Unity Pipeline commands to a package you distribute, and keep Unity Pipeline an optional dependency.

If you distribute a package, it can include commands that run only in projects that have Unity Pipeline installed. In other projects, Unity skips the commands' assembly, and your package works without Unity Pipeline. To declare the commands themselves, refer to [Declare a command](declare-a-command.md).

## Make Unity Pipeline an optional dependency

To compile your commands only when the project has Unity Pipeline:

1. Put the commands in their own assembly definition.
1. Make the assembly an Editor assembly.
1. Add a reference to `Unity.Pipeline.Attributes`. For more information, refer to [Reference the right assembly](declare-a-command.md#reference-the-right-assembly).
1. In that assembly definition, add a `versionDefines` entry for `com.unity.pipeline` that sets a define symbol.
1. Set the entry's version expression to the earliest Unity Pipeline version your commands support, written exactly as published, such as `1.0.0`.
1. Add the define symbol to the assembly's `defineConstraints`:

   ```json
   {
       "name": "MyPackage.PipelineCommands",
       "includePlatforms": ["Editor"],
       "defineConstraints": ["MYPACKAGE_HAS_PIPELINE"],
       "references": ["Unity.Pipeline.Attributes"],
       "versionDefines": [
           {
               "name": "com.unity.pipeline",
               "expression": "1.0.0",
               "define": "MYPACKAGE_HAS_PIPELINE"
           }
       ]
   }
   ```

A prerelease version sorts before its release, so a minimum of `1.0.0` excludes `1.0.0-pre.1`. You can also set a maximum version with an interval, such as `[1.0.0,2.0.0)`. Versions before 1.0.0 don't have `ExitCode` or `CommandEffect`, so commands written as these pages show need at least `1.0.0`. For the version expression syntax, refer to [Conditionally including assemblies](https://docs.unity3d.com/Manual/assembly-definition-includes.html).

## Catch breaking changes in Unity Pipeline

Unity Pipeline's command API can still change, so a later release might break your assembly. If your package's own projects and CI don't install Unity Pipeline, the assembly never compiles there, and a break goes unnoticed.

To catch these breaks:

1. Keep the commands thin, and put their logic in an assembly that your tests compile.
1. Add a CI job that installs Unity Pipeline.

To prevent breaks on your side, set each command's group explicitly. For more information, refer to [Declare a command with the CliCommand attribute](declare-a-command.md#declare-a-command-with-the-clicommand-attribute). For advice on which group to use, refer to [Groups in the package](command-groups-tags-reference.md#groups-in-the-package).

## Additional resources

- [Declare a command](declare-a-command.md)
- [Command attributes reference](command-attributes-reference.md)
- [Command groups and tags reference](command-groups-tags-reference.md)
