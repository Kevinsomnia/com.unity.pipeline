---
name: upgrade-main
description: Download a published com.unity.pipeline release from Unity's package registry and commit it on main. Use whenever a new upstream version is out, or when asked to update, upgrade or bump main or the base package, even if no version is named. Run it before rebase-onto-upstream when main does not have the release yet.
---

# Upgrading main to a new upstream release

`main` holds upstream's releases and nothing of the fork's, one commit per release, named
`v<version>`. Run the script from any branch that has this skill:

```bash
python .claude/skills/upgrade-main/import_release.py            # the latest release
python .claude/skills/upgrade-main/import_release.py 1.1.0      # a specific one
```

It checks the download against the registry's checksum, replaces everything on `main` with the
package's files, and commits. Releases in between are skipped, as 1.1.0 was. If `main` is checked
out, the script updates that working tree too, and git refuses when an uncommitted edit is in the way.

`main` differs from the published package in two ways, both deliberate:

- `.attestation.p7m` and `.signature` are left out.
- `package.json` is indented and ends with `_fingerprint`, the SHA-1 of the published tarball.

## Afterwards

Report the old and new version, any releases skipped in between, and what upstream changed:

```bash
git show --stat --summary main
git diff main~1 main -- CHANGELOG.md
```

Don't push unless asked. If `modded` and `wip` have to follow, continue with the
`rebase-onto-upstream` skill, with `main~1` as the old base.
