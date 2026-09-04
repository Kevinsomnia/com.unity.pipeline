"""Commit a published com.unity.pipeline release on main.

Usage: python import_release.py [version]

Takes the registry's latest version by default. Never pushes.
"""
import hashlib
import io
import json
import subprocess
import sys
import tarfile
import urllib.request

REGISTRY_URL = 'https://packages.unity.com/com.unity.pipeline'
DOWNLOAD_TIMEOUT_SECONDS = 60
SIGNING_FILES = {'.attestation.p7m', '.signature'}
IMPORT_REF = 'refs/import/upstream-release'


def git(*args, stdin=None):
    return subprocess.run(['git', *args], input=stdin, stdout=subprocess.PIPE, check=True).stdout.decode().strip()


def download(url):
    with urllib.request.urlopen(url, timeout=DOWNLOAD_TIMEOUT_SECONDS) as response:
        return response.read()


def read_package(tarball, tarball_sha1):
    """The package's files by path, in the form main keeps them."""
    files = {}
    with tarfile.open(fileobj=io.BytesIO(tarball)) as archive:
        for member in archive:
            path = member.name.removeprefix('package/')
            if not member.isdir() and path not in SIGNING_FILES:
                files[path] = archive.extractfile(member).read()

    manifest = json.loads(files['package.json'])
    manifest['_fingerprint'] = tarball_sha1
    files['package.json'] = (json.dumps(manifest, indent=2, ensure_ascii=False) + '\n').encode()
    return files


def commit_files(files, message, parent):
    """Commits exactly these files on top of parent and returns the commit."""
    def data_block(content):
        return b'data %d\n%s\n' % (len(content), content)

    committer = git('var', 'GIT_COMMITTER_IDENT')
    import_stream = [
        f'commit {IMPORT_REF}\ncommitter {committer}\n'.encode(),
        data_block(f'{message}\n'.encode()),
        f'from {parent}\ndeleteall\n'.encode(),
    ]
    for path, content in files.items():
        import_stream += [f'M 100644 inline {path}\n'.encode(), data_block(content)]

    # fast-import stores the bytes as published. `git add` would apply autocrlf and the ignore rules.
    git('fast-import', '--quiet', '--force', stdin=b''.join(import_stream))
    commit = git('rev-parse', IMPORT_REF)
    git('update-ref', '-d', IMPORT_REF)
    return commit


def move_main(new_commit, old_commit):
    worktree = git('for-each-ref', '--format=%(worktreepath)', 'refs/heads/main')
    if worktree:
        git('-C', worktree, 'merge', '--quiet', '--ff-only', new_commit)
    else:
        git('update-ref', 'refs/heads/main', new_commit, old_commit)


def main():
    git('fetch', '--quiet', 'origin', 'main')
    if git('rev-list', '--count', 'main..origin/main') != '0':
        sys.exit('origin/main has commits that main does not. Update main first.')

    registry = json.loads(download(REGISTRY_URL))
    version = sys.argv[1] if len(sys.argv) > 1 else registry['dist-tags']['latest']
    if version not in registry['versions']:
        sys.exit(f"{version} is not published. Published: {', '.join(registry['versions'])}")
    current_version = json.loads(git('show', 'main:package.json'))['version']
    if version == current_version:
        print(f'main is already at {version}.')
        return

    release = registry['versions'][version]['dist']
    tarball = download(release['tarball'])
    tarball_sha1 = hashlib.sha1(tarball).hexdigest()
    if tarball_sha1 != release['shasum']:
        sys.exit(f"{release['tarball']} has SHA-1 {tarball_sha1}, but the registry lists {release['shasum']}.")

    files = read_package(tarball, tarball_sha1)
    old_commit = git('rev-parse', 'main')
    new_commit = commit_files(files, f'v{version}', old_commit)
    move_main(new_commit, old_commit)
    print(f'main moved from {current_version} ({old_commit[:7]}) to {version} ({new_commit[:7]}), {len(files)} files.')


if __name__ == '__main__':
    main()
