# Contributing to Map Builder

See the [documentation index](docs/README.md) and [architecture map](docs/architecture.md).

## Build

Use the .NET 10 SDK and an installed Mono build of Isolated Inhale with BepInEx 5. The solution
uses the game installation two directories above the repository by default, with local
[reference DLLs](MapBuilder/lib/README.md) as a fallback. Set `GameRoot` to use another installation.
For a different installation layout, set `-p:GameManagedDir` to the directory with
`Assembly-CSharp.dll` and `-p:BepInExCoreDir` to the directory with `BepInEx.dll` and `0Harmony.dll`.

```powershell
dotnet build MapBuilder/MapBuilder.slnx -c Debug
dotnet build MapBuilder/MapBuilder.slnx -c Release
```

The solution builds Map Builder and the [BepInEx preloader patcher](EntrypointPatcher/EntrypointPatcher.csproj).
The patcher also builds independently with `dotnet build EntrypointPatcher/EntrypointPatcher.csproj -c Release`.

Builds restore the pinned `BepInEx.AssemblyPublicizer.MSBuild` package and generate publicized references
under each project's `obj` folder. Map Builder uses `Assembly-CSharp.dll` and `UnityEngine.CoreModule.dll`
for game state and Unity event listeners. The patcher uses `BepInEx.dll` for the loader's shared
configuration. Keep these references and the publicizer out of release packages. Tests and the
game use the original runtime assemblies.

Set `LogMissingTextSignatures = true` under `[Diagnostics]` in the Map Builder BepInEx config
to log missing translation keys. By default the game displays its usual fallback text quietly.

Close the game before building against your development installation. Debug and Release builds
automatically copy `MapBuilder.dll` into `BepInEx/plugins/` and
`INHL.EntrypointPatcher.dll` into `BepInEx/patchers/` when the game root contains both the
game assembly and BepInEx. Each project deploys its own DLL after a successful build.
For a checkout anywhere on disk, point `GameRoot` at the game installation:

```powershell
dotnet build MapBuilder/MapBuilder.slnx -c Release "-p:GameRoot=C:\Games\Isolated Inhale"
```

Set the `GameRoot` environment variable before launching Visual Studio to use the same
installation for IDE builds. A successful build always copies the DLLs into
`BepInEx/plugins/` and `BepInEx/patchers/` when the installation has BepInEx; without a valid
installation, deployment is skipped. Remove any older duplicate plugin DLL from the development
installation. See the [player installation steps](README.md#installation) for preloader configuration.

## Check and package

Follow [testing](docs/testing.md) for xUnit, Stryker, and in-game verification. Run
`python tools/doccheck.py` after editing docs and [GameCompat](tools/GameCompat/README.md)
after changing hooks or targeting a game update. CI checks documentation and the preloader patcher, and builds GameCompat.

Enable the formatting hook once per clone with `git config core.hooksPath .githooks`. It checks
staged C# files before commit; run `git hook run pre-commit` to run it on demand.

For a release, package the same managed DLL for Windows, Linux, and macOS. Match the
archive's plugin, patcher, and sample files against the verified builds and source bytes. Keep local
packaging scripts, release output, and test evidence out of source commits.

## Branches and pull requests

Pull requests are squash-merged: each becomes one new commit on `main`, and the branch's own commits
never reach `main`.

- **Start every branch from an up-to-date `main`**, not from another feature branch:
  ```bash
  git switch main
  git pull
  git switch -c my-fix
  ```
- **One pull request, one problem.** Unrelated fixes go in separate branches.
- **Keep a branch current** with `git rebase origin/main`, not by merging `main` into it.

**A pull request that needs another one** (B needs A's code):

1. Branch B from A's branch and open B with A's branch as its base, so its diff shows only B's
   changes. Say "Depends on #A" in the description.
2. After A is squash-merged, A's commits are still in B's history but not in `main`. Drop them by
   replaying only B's own commits onto `main`:
   ```bash
   git fetch origin
   git rebase --onto origin/main branch-a branch-b
   git push --force-with-lease
   ```
3. Set B's base to `main` (GitHub does this when A's branch is deleted) and check the diff again.

If B does not need A's code, start it from `main` instead. Avoid chains longer than two.

## Versioning and releases

Keep the project `Version` and `BepInPlugin` version in sync. Use patch versions for compatible fixes,
minor versions for compatible features, and major versions for breaking changes. Include supported
game builds and prefab compatibility in the release notes.
