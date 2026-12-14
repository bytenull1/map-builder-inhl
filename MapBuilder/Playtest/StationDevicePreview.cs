using System;
using System.IO;
using TMPro;
using UnityEngine;
using static MapBuilder.StockDeviceAssembly;

namespace MapBuilder;

internal sealed class StationDevicePreview : MonoBehaviour
{
    private const int InitialTemperature = 2200;
    private const int InitialOxygen = 2400;
    private ClimateDisplay? climate;
    private OxygenDisplay? oxygen;
    private TMP_Text title = null!; // Build binds the stock label before activation.
    private bool running = true;
    private int target;
    private float current;

    internal static void Bind(GameObject clone, string id)
    {
        var preview = clone.AddComponent<StationDevicePreview>();
        Switch power = Require<Switch>(clone.transform, "Switch");
        power.OnStateChanged.AddListener(preview.SetRunning);
        if (id == StockCatalog.ClimatePanelId)
        {
            preview.climate = Require<ClimateDisplay>(clone.transform, "DisplayCanvas/Display");
            preview.title = LocalLabel(preview.climate.transform, "ControllerDisplay/TitleLabel");
            Require<Space.Button>(clone.transform, "ClimatController/SmallButton Decrease")
                .OnInteracted.AddListener(_ => preview.Adjust(-100, -3000, 4000));
            Require<Space.Button>(clone.transform, "ClimatController/SmallButton Increase")
                .OnInteracted.AddListener(_ => preview.Adjust(100, -3000, 4000));
            Switch units = Require<Switch>(clone.transform, "ClimatController/Switch CF");
            units.OnStateChanged.AddListener(fahrenheit =>
            {
                preview.climate.ChangeFormat(fahrenheit);
                preview.Refresh();
            });
            preview.current = preview.target = InitialTemperature;
        }
        else
        {
            preview.oxygen = Require<OxygenDisplay>(clone.transform, "DisplayCanvas/Display");
            preview.title = LocalLabel(preview.oxygen.transform, "Content/Title");
            Find(preview.oxygen.transform, "LoadingScreen").gameObject.SetActive(false);
            Find(preview.oxygen.transform, "ErrorMessage").gameObject.SetActive(false);
            Space.Button[] buttons = clone.GetComponentsInChildren<Space.Button>(true);
            if (buttons.Length != 2)
                throw new InvalidDataException("O2 console preview requires the two stock setpoint buttons.");
            Array.Sort(buttons, (a, b) => a.transform.localPosition.x.CompareTo(b.transform.localPosition.x));
            buttons[0].OnInteracted.AddListener(_ => preview.Adjust(-100, 0, 10000));
            buttons[1].OnInteracted.AddListener(_ => preview.Adjust(100, 0, 10000));
            preview.current = preview.target = InitialOxygen;
        }
        preview.title.enableAutoSizing = false;
        preview.title.fontSize = 2.8f;
        preview.title.alignment = TextAlignmentOptions.Center;
        preview.SetRunning(power.Enabled);
    }

    private void SetRunning(bool enabled)
    {
        running = enabled;
        title.text = enabled ? (climate != null ? "CLIMATE CONTROL" : "OXYGEN CONTROL") : "STANDBY";
        if (climate != null)
        {
            climate.TurnLights(true, enabled, enabled);
            climate.EnabledInstantly = enabled;
        }
        if (oxygen != null) oxygen.EnabledInstantly = enabled;
        Refresh();
    }

    private void Adjust(int delta, int min, int max)
    {
        if (!running) return;
        target = Mathf.Clamp(target + delta, min, max);
        Refresh();
    }

    private void Update()
    {
        if (!running || current == target) return;
        float previous = current;
        current = Mathf.MoveTowards(current, target, 100f * Time.deltaTime);
        if (Mathf.RoundToInt(previous / 10f) != Mathf.RoundToInt(current / 10f)) Refresh();
    }

    private void Refresh()
    {
        int displayed = Mathf.RoundToInt(current / 10f) * 10;
        if (climate != null)
        {
            climate.UpdateClimate(displayed, target);
            climate.UpdatePower(running ? Mathf.Clamp(target - displayed, -500, 500) : 0, 500);
        }
        if (oxygen != null) oxygen.UpdateView(displayed, target, 0, 0);
    }
}
