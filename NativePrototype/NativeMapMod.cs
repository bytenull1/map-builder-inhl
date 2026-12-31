using System;
using System.IO;
using Space;
using UnityEngine;
using UnityEngine.InputSystem;
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace MapBuilder;

public sealed class NativeMapMod : GameMod
{
    private const string Sample = "Shipyard Workshop";
    private StockAsset[]? catalog;
    private GameManager? game;
    private NativeWorkspace? workspace;

    public override void OnLoad()
    {
        if (Application.platform != RuntimePlatform.WindowsPlayer)
            throw new PlatformNotSupportedException("This Map Builder prototype targets the Windows player.");
        catalog = StockCatalog.Read();
        Context.RegisterCommand("mapbuilder_open", "mapbuilder_open [prefab]", "Open a station prefab in the native workspace.",
            args => Open(args.Length == 0 ? Sample : string.Join(" ", args)));
        Context.RegisterCommand("mapbuilder_open_saved", "mapbuilder_open_saved <save> <station>",
            "Open a saved campaign station as a prefab copy.",
            args => args.Length < 2 ? "Enter the save filename and station name." :
                Open(string.Join(" ", args, 1, args.Length - 1), args[0]));
        Context.RegisterCommand("mapbuilder_close", "mapbuilder_close", "Return to the campaign.",
            _ => { Close(); return "Map Builder closed."; });
    }

    public override void OnGameLoaded(GameManager loadedGame) => game = loadedGame;

    public override void OnUpdate()
    {
        if (!Application.isFocused || InputKeyboard.current is not { } keyboard) return;
        try
        {
            if (workspace != null)
            {
                if (keyboard[Key.F1].wasPressedThisFrame || keyboard[Key.Escape].wasPressedThisFrame) Close();
                else workspace.Update(keyboard);
            }
            else if (keyboard[Key.F1].wasPressedThisFrame && game != null && UINavigator.TopMenu == null)
            {
                Context.Log(Open(Sample));
            }
        }
        catch (Exception error)
        {
            Context.LogError(error);
            Close();
        }
    }

    public override void OnMainMenuLoaded() => LeaveGame();
    public override void OnGameUnloaded() => LeaveGame();
    public override void OnUnload() => LeaveGame();

    private string Open(string name, string? sourceSave = null)
    {
        if (workspace != null) return "Close the current workspace first.";
        if (game == null || Players.Local == null || catalog == null || game.InputHandler.Suspended)
            return "Load a campaign before opening Map Builder.";
        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name)
            return "Enter the name of a station prefab.";
        try
        {
            string profile = Path.Combine(Application.persistentDataPath, "ModConfigs", Context.Id);
            string filename = sourceSave != null ? name + " (imported)" : name;
            string path = Path.Combine(profile, "Prefabs", filename + StationFile.Extension);
            StationDraft draft;
            Guid? airlock = null;
            if (sourceSave != null)
            {
                (draft, airlock) = NativeSavedStation.Open(SaveParser.SaveFilesPath, sourceSave, name, catalog);
            }
            else
            {
                using TextReader? input = File.Exists(path) ? File.OpenText(path) : OpenSample(name);
                if (input == null) return $"Station prefab '{name}' was not found.";
                draft = StationFile.Read(input, catalog);
            }
            workspace = new NativeWorkspace(game, draft, catalog, path, airlock, Context.Log);
            return $"Map Builder opened '{draft.Name}'.";
        }
        catch (Exception error)
        {
            Context.LogError(error);
            return $"Could not open '{name}'. See the player log.";
        }
    }

    private static StreamReader? OpenSample(string name)
    {
        Stream? resource = typeof(NativeMapMod).Assembly.GetManifestResourceStream($"MapBuilder.Samples.{name}.station.json");
        return resource == null ? null : new StreamReader(resource, System.Text.Encoding.UTF8);
    }

    private void Close()
    {
        NativeWorkspace? current = workspace;
        workspace = null;
        current?.Dispose();
    }

    private void LeaveGame()
    {
        Close();
        game = null;
    }
}
