# Decompiled game source

Use this folder for local ILSpy output from your own Isolated Inhale Mono installation. Git
ignores generated files here. Map Builder builds against the game DLLs.

## Generating it

Run these commands from the Map Builder checkout. Replace `<game-data>` with the Unity data
directory containing `Managed/Assembly-CSharp.dll`.

```powershell
dotnet tool install -g ilspycmd
ilspycmd -p -o decompiled "<game-data>/Managed/Assembly-CSharp.dll"
```

Keep each assembly's output separate. After a game update, look up the type or member in the
target build since decompiled line numbers can shift.

## Looking at one type without redumping

```powershell
ilspycmd -t Airlock "<game-data>/Managed/Assembly-CSharp.dll"
```
