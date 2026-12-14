using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BepInEx.Logging;
using FMODUnity;
using Space;
using Space.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MapBuilder;

internal sealed class PlaytestCampaignState
{
    private readonly CashSystemData shipCash;
    private readonly SaveData save;
    private readonly GameData gameData;
    private readonly int highestMoney;
    private readonly uint earnedMoney;
    private readonly float spaceMute;
    private readonly float liveSpaceMute;
    private readonly float savedGravity;
    private readonly Vector3 worldGravity;
    private readonly MusicManager? music;
    private readonly bool lockedMusic;
    private readonly bool usedCommands;
    private readonly bool usedCommandsBanner;
    private readonly Scene originalScene;
    private readonly FieldInfo shipCashField;

    internal PlaytestCampaignState(Scene originalScene, FieldInfo shipCashField)
    {
        this.originalScene = originalScene;
        this.shipCashField = shipCashField;
        save = SceneLoader.Instance.SaveData;
        gameData = SceneLoader.Instance.GameData;
        shipCash = save.ShipCash;
        highestMoney = gameData.highestMoney;
        earnedMoney = gameData.earnedMoney;
        spaceMute = save.spaceMute;
        liveSpaceMute = RuntimeManager.StudioSystem.getParameterByName("spacemut", out float mute, out _) == FMOD.RESULT.OK
            ? mute : spaceMute;
        savedGravity = save.gravity;
        worldGravity = Physics.gravity;
        music = MusicManager.Instance;
        lockedMusic = music != null && music.lockedMusic;
        usedCommands = save.usedCommands;
        usedCommandsBanner = GameManager.Instance.GameCanvas.UsedCommandsMessageEnabled;
    }

    internal void ApplyTestEnvironment(Player player)
    {
        player.Data.gravity = 9.81f;
        Physics.gravity = Vector3.down * (9.81f * gameData.Settings.gravityMultiplier);
        RuntimeManager.StudioSystem.setParameterByName("spacemut", 0f, ignoreseekspeed: true);
    }

    internal void InstallTestCash(Player player)
    {
        var disposableCash = new CashSystemData { Cash = shipCash.Cash };
        player.Data.ShareCash(disposableCash);
        shipCashField.SetValue(SceneLoader.Instance.SaveData, disposableCash);
        player.CashSystem.OnCashChanged.Invoke(disposableCash.Cash);
    }

    internal void RestoreSaveState()
    {
        shipCashField.SetValue(save, shipCash);
        save.usedCommands = usedCommands;
        save.gravity = savedGravity;
        save.spaceMute = spaceMute;
        if (music != null) music.lockedMusic = lockedMusic;
        gameData.highestMoney = highestMoney;
        gameData.earnedMoney = earnedMoney;
    }

    internal bool IsCurrentCampaign([NotNullWhen(true)] GameManager? game) =>
        SceneManager.GetActiveScene() == originalScene && game != null && GameManager.Instance == game &&
        SceneLoader.Instance != null && SceneLoader.Instance.SaveData == save;

    internal void RestoreWorldGravity() => Physics.gravity = worldGravity;

    internal void RestoreCommandBanner(GameManager game) =>
        game.GameCanvas.UsedCommandsMessageEnabled = usedCommandsBanner;

    internal void NotifyCashRestored(Player player, ManualLogSource log) =>
        PlaytestMenuBindings.NotifyRestored(player.CashSystem.OnCashChanged, [shipCash.Cash], "cash change", log);

    internal void RestoreAudio(GameManager game)
    {
        if (IsCurrentCampaign(game))
            RuntimeManager.StudioSystem.setParameterByName("spacemut", liveSpaceMute, ignoreseekspeed: true);
    }
}
