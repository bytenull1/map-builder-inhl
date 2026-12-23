# Testing

## xUnit and Stryker

From the repository root, run the source-linked xUnit suite against the same managed
assemblies as the plugin. It covers draft edits, ownership, samples, sharing, schema 1
validation and round trips, recovery, prefab deletion, World Packs, and campaign registration,
placement, and removal with item cleanup and placement round trips.

```powershell
dotnet test tools/StationChecks/StationChecks.csproj -c Release
```

Both `Subject` and `StationChecks` compile against the build-only publicized `Assembly-CSharp.dll`, while the
test output keeps the original stock `Assembly-CSharp.dll`. Check that the test output hash still
matches `GameManagedDir/Assembly-CSharp.dll` when changing build references.

See the [verification rules](../AGENTS.md#3-code-conventions) for when to run the full suite or
Stryker. For a mutation test run:

```powershell
dotnet tool restore
Push-Location tools/StationChecks
try { dotnet stryker } finally { Pop-Location }
```

See [build setup](../CONTRIBUTING.md#build). For a separate checkout, use `-p:GameRoot` for xUnit
or set `GameRoot` in the environment for either command.

When you run Stryker, record the release baseline. It mutates
`StationDraft.cs`, `StationFile.cs`, and `StationLibrary.cs`. Report killed, survived, uncovered,
and compile-error counts. Review **Safe Mode** messages for methods excluded after
definite-assignment failures. JSON reports and logs under `tools/StationChecks/StrykerOutput/`
are local build output. Keep the latest result needed for comparison.

## Preloader patcher checks

Run `dotnet test tools/EntrypointChecks/EntrypointChecks.csproj -c Release` to check BepInEx
patcher discovery and entrypoint configuration. CI runs this suite without game assemblies.
The real-config case also runs when `MapBuilder/lib/BepInEx.dll` and its dependencies are available.
StationChecks uses game references and runs locally.

## Manual in-game verification

Use a disposable save on the target build. Agents require an explicit request to operate the
game. Check for missing modules in every sample. On an original and a custom layout, exercise
shading modes and roof visibility, save and reopen a copy, then test entry, linked doors, and
relevant interactions. On exit verify the original room, equipment, and campaign controls.

For changes to campaign placement or persistence, dock, board, undock, and reload a save
with a placed station. Verify room ownership and item state. Record the game build, candidate
DLL, scenarios, and any BepInEx warnings or errors. The game-dependent verification runs locally.

For prefab deletion, verify local **Delete prefab** confirmation removes the folder and
refresh-selects the next entry, **Uninstall** handles an installed ZIP, and read-only entries
have no delete action. A prefab used by the active campaign must report the placement names and
remain on disk. For campaign removal, include loose items, attachments, equipped items, and
inventory items in a placed station, remove it, save, reload, and confirm the station and item
records stay gone. Check fixed remove-button alignment with a long station name.

## Compatibility preflight

Run [GameCompat](../tools/GameCompat/README.md) on game updates and changes to reflection or
Harmony hooks. It checks managed references and patch targets. Verify scene assets, hooks,
and interactions in-game.
