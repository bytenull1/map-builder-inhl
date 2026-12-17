# Game compatibility check

Run this from the repository root after building the Release plugin. Use the target Mono
installation's game directory as the first argument and the candidate DLL as the second.

```powershell
dotnet run --project tools/GameCompat/GameCompat.csproj -c Release -- (Resolve-Path ../..).Path MapBuilder/bin/Release/netstandard2.1/MapBuilder.dll
```

For an installation with a different directory layout, including a macOS app bundle, pass
the directory with `Assembly-CSharp.dll` and the BepInEx core directory explicitly.

```text
dotnet run --project tools/GameCompat/GameCompat.csproj -c Release -- --paths <managed-dir> <bepinex-core-dir> MapBuilder/bin/Release/netstandard2.1/MapBuilder.dll
```

The tool reads assembly metadata with Mono.Cecil without loading the game. It resolves compiled
references to the game, Unity, BepInEx, HarmonyX, and Newtonsoft.Json. It also checks the reflected
fields, BepInEx entrypoint, hook signatures, and calls replaced by the campaign save transpilers. Update those checks with changes
to `GameInternals*.cs`.

The plugin must carry `IgnoresAccessChecksToAttribute` for every assembly whose non-public types or
members it references directly so Mono's runtime access checks pass.

Run it against the stock installed game DLL, not the build-only publicized reference under `obj`.
Compiled private-field references in `MapBuilder.dll` resolve against that original game assembly.

Verify stock asset locators, room behavior, and the effect of the hooks in a live scene.
