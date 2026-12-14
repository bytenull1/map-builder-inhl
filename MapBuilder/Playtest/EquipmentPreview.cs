using System;
using System.Collections.Generic;
using System.IO;
using FMODUnity;
using Space;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MapBuilder.StockDeviceAssembly;

namespace MapBuilder;

internal sealed class EquipmentPreview : MonoBehaviour
{
    private Action? initialize;
    private Action<float>? advance;
    private Action? suspend;
    private SpatialSound? loop;

    internal void Bind(Transform source, string id)
    {
        switch (id)
        {
            case StockCatalog.BreakerPanelId: BindBreaker(source); break;
            case StockCatalog.StatusScreenId: BindStatus(source); break;
            case StockCatalog.EnginePanelId: BindEngine(); break;
            case StockCatalog.FuelGeneratorId: BindGenerator(source); break;
            case StockCatalog.CellLoaderId: BindCellLoader(source); break;
            case StockCatalog.CryoCapsuleId: BindCryo(source); break;
            case StockCatalog.CodeLockId: BindCodeLock(); break;
            case StockCatalog.DataBenchId: BindDataBench(); break;
            case StockCatalog.SuitTerminalId:
            case StockCatalog.ShipSkinChangerId: BindPaint(source); break;
            case StockCatalog.PilotConsoleId: BindPilot(); break;
            default: throw new InvalidDataException($"Unknown equipment preview '{id}'.");
        }
    }

    private void Start() => initialize?.Invoke();

    private void Update() => advance?.Invoke(Time.deltaTime);

    private void OnEnable() => loop?.Restart();

    private void OnDisable()
    {
        loop?.Stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
        suspend?.Invoke();
    }

    private void OnDestroy() => loop?.Release();

    private void StopSound()
    {
        loop?.Release();
        loop = null;
    }

    private void StartSound(EventReference sound)
    {
        StopSound();
        if (sound.IsNull) return;
        loop = new SpatialSound(sound, transform);
        loop.Play();
    }

    private void Button(string path, Action press) =>
        Require<Space.Button>(transform, path).OnInteracted.AddListener(_ => press());

    private void BindBreaker(Transform source)
    {
        Gate cover = Require<Gate>(transform, "ElectricityPanelGate");
        bool coverOpen = false;
        Require<Interactable>(transform, "ElectricityPanelGate").OnInteracted.AddListener(_ =>
        {
            coverOpen = !coverOpen;
            if (coverOpen) cover.Open();
            else cover.Close();
        });
        suspend = () =>
        {
            if (coverOpen) cover.OpenInstantly();
            else cover.CloseInstantly();
        };
        BatteryDisplay display = Require<BatteryDisplay>(transform, $"ElectricityController/{ScreenPath}");
        LocalLabel(display.transform, "Title").text = "BATTERY";
        Switch lights = Require<Switch>(transform, "SwitchLights");
        Switch doors = Require<Switch>(transform, "SwitchDoors");
        Switch systems = Require<Switch>(transform, "SwitchConsumers");
        const int capacity = 1000;
        const int generation = 4;
        float charge = 740f;
        bool meter = source.GetComponent<Breaker>().EndlessPowered;
        int draw = 0;
        int displayed = -1;
        initialize = Refresh;
        Button("ElectricityController/SmallButton", () =>
        {
            meter = !meter;
            Refresh();
        });
        lights.OnStateChanged.AddListener(_ => Refresh());
        doors.OnStateChanged.AddListener(_ => Refresh());
        systems.OnStateChanged.AddListener(_ => Refresh());
        advance = dt =>
        {
            charge = Mathf.Clamp(charge + (generation - draw) * dt, 0f, capacity);
            int units = Mathf.RoundToInt(charge);
            if (!meter || units == displayed) return;
            display.UpdateEnergy(units, capacity);
            displayed = units;
        };

        void Refresh()
        {
            draw = (lights.Enabled ? 2 : 0) + (doors.Enabled ? 1 : 0) + (systems.Enabled ? 4 : 0);
            display.EnabledInstantly = meter;
            display.ConsumptionText = meter ? draw : 0;
            display.GenerationText = meter ? generation : 0;
            displayed = Mathf.RoundToInt(charge);
            display.UpdateEnergy(meter ? displayed : 0, capacity);
        }
    }

    private void BindStatus(Transform source)
    {
        Transform screen = Find(transform, ScreenPath);
        FadingAnimator panel = Require<FadingAnimator>(transform, ScreenPath);
        Transform content = Find(screen, "Content");
        FadingAnimator scanPanel = Require<FadingAnimator>(screen, "ScanningScreen");
        TMP_Text title = LocalLabel(content, "Deco/TitleFrame");
        TMP_Text life = Require<TMP_Text>(content, "LifeSystemsState/LifeformsValue");
        TMP_Text oxygen = Require<TMP_Text>(content, "LifeSystemsState/OxygenValue");
        TMP_Text temperature = Require<TMP_Text>(content, "LifeSystemsState/TemperatureValue");
        Find(content, "ShipScheme").gameObject.SetActive(false);
        Image marker = Require<Image>(content, "LifeformIcons/Player");
        Require<Image>(content, "LifeformIcons/Breathless").enabled = false;
        Find(content, "DangerAlert").gameObject.SetActive(false);
        Find(screen, "LoadingScreen").gameObject.SetActive(false);
        TMP_Text scanLabel = LocalLabel(scanPanel.transform, "PleaseWait/Label");
        EventReference scanSound = StockDeviceBindings.ScanSound(source.GetComponent<LifecareController>());
        bool enabled = source.GetComponent<LifecareController>().EndlessPowered;
        bool celsius = true;
        bool result = false;
        float remaining = 0f;
        initialize = () =>
        {
            panel.FadeInInstantly();
            ShowResult();
        };
        Button("SmallButtonSwitch", () =>
        {
            enabled = !enabled;
            remaining = 0f;
            StopSound();
            ShowResult();
        });
        Button("SmallButtonSwitchUnits", () =>
        {
            celsius = !celsius;
            if (remaining <= 0f) ShowResult();
        });
        Button("SmallButtonScan", () =>
        {
            if (!enabled || remaining > 0f) return;
            remaining = 2f;
            content.gameObject.SetActive(false);
            scanPanel.gameObject.SetActive(true);
            scanPanel.FadeInInstantly();
            scanLabel.text = "SCANNING";
            StartSound(scanSound);
        });
        advance = dt =>
        {
            if (remaining <= 0f) return;
            remaining -= dt;
            if (remaining > 0f) return;
            result = true;
            StopSound();
            ShowResult();
        };

        void ShowResult()
        {
            scanPanel.gameObject.SetActive(false);
            content.gameObject.SetActive(true);
            title.text = "LIFECARE";
            screen.gameObject.SetActive(enabled);
            bool visible = enabled && result;
            life.text = visible ? "1" : "--";
            oxygen.text = visible ? "24%" : "--";
            temperature.text = visible ? (celsius ? "22C" : "72F") : "--";
            marker.enabled = visible;
        }
    }

    private void BindCellLoader(Transform source)
    {
        ResourceControllerDisplay display = Require<ResourceControllerDisplay>(transform, ScreenPath);
        TMP_Text title = LocalLabel(display.transform, "CurrentResourceTitle");
        TMP_Text status = LocalLabel(display.transform, "StatePaused/Label");
        MeshRenderer socket = Require<MeshRenderer>(transform, "PowerCell");
        ItemDetector detector = Require<ItemDetector>(transform, "ItemDetector");
        Room? room = GetComponentInParent<Room>(includeInactive: true);
        Transform outlet = Find(transform, "EjectionPoint");
        var sounds = StockDeviceBindings.CellSounds(source.GetComponent<RefillController>());
        ResourceContainer? inserted = null;
        Grabbable? ejected = null;
        bool transferring = false;
        float cooldown = 0f;
        float transferTime = 0f;
        detector.OnItemDetected.AddListener(item =>
        {
            if (inserted != null || (item == ejected && cooldown > 0f) || item.gameObject.scene != gameObject.scene ||
                !item.TryGetComponent(out ResourceContainer canister))
                return;

            if (item.IsGrabbed) item.Release();
            inserted = canister;
            transferTime = 0f;
            socket.sharedMaterial = canister.Material;
            item.gameObject.SetActive(false);
            PlayOneShot(sounds.Insert);
            Refresh();
        });
        Button("SmallButtonFill", () =>
        {
            transferring = inserted != null && inserted.Value > 0 && !transferring;
            if (transferring) StartSound(sounds.Transfer);
            else StopSound();
            Refresh();
        });
        Button("SmallButtonDrop", () =>
        {
            if (inserted == null) return;
            Grabbable item = inserted.GetComponent<Grabbable>();
            inserted = null;
            transferring = false;
            ejected = item;
            cooldown = 1f;
            item.transform.SetPositionAndRotation(outlet.position, outlet.rotation);
            PlaytestGameBindings.ActivePlaytest?.SetEjectedItemRoom(item, room, outlet.position);
            item.SavePosition();
            item.gameObject.SetActive(true);
            item.AwakePhysics();
            item.CachedRigidbody.linearVelocity = Vector3.zero;
            item.CachedRigidbody.angularVelocity = Vector3.zero;
            item.CachedRigidbody.AddForce(-outlet.right * 3f, ForceMode.Impulse);
            StopSound();
            PlayOneShot(sounds.Eject);
            Refresh();
        });
        advance = dt =>
        {
            cooldown = Mathf.Max(0f, cooldown - dt);
            if (!transferring || inserted == null) return;
            transferTime += dt;
            if (transferTime < 1f) return;
            transferTime -= 1f;
            inserted.LoadResource();
            if (inserted.Value == 0)
            {
                transferring = false;
                StopSound();
            }
            Refresh();
        };
        Refresh();

        void Refresh()
        {
            socket.enabled = inserted != null;
            title.text = "CELL LOADER";
            display.UpdateDisplay(inserted, transferring && inserted != null ? inserted.LoadingSpeed : 0);
            status.text = inserted == null ? "INSERT CANISTER" : inserted.Value == 0 ? "TRANSFER COMPLETE" : "PAUSED";
        }
    }

    private void BindPilot()
    {
        PilotDisplay display = Require<PilotDisplay>(transform, ScreenPath);
        Switch power = Require<Switch>(transform, "SwitchBased Toggle");
        Switch deceleration = Require<Switch>(transform, "SwitchBased Deceleration");
        Switch stabilization = Require<Switch>(transform, "SwitchBased Stabilization");
        Switch afterburner = Require<Switch>(transform, "SwitchBased Afterburner");
        FadingAnimator radar = Require<FadingAnimator>(display.transform, "Content/MainDisplay/MapDisplay/RadarScan");
        LocalLabel(display.transform, "Content/RightDisplay/Log/Title").text = "FLIGHT LOG";
        deceleration.gameObject.SetActive(true);
        afterburner.gameObject.SetActive(true);
        StockDeviceBindings.HidePilotWarnings(display);
        Find(display.transform, "LoadingScreen").gameObject.SetActive(false);
        var messages = new Queue<string>();
        bool docked = false;
        DisplayMessage("FREE FLIGHT");
        initialize = () =>
        {
            display.UpdatePosition(Vector3.zero);
            display.UpdateVelocity(Vector3.zero);
            display.UpdateFuelAmount(620, 1000, 0);
            display.UpdateMass(0);
            display.UpdateDeceleration(deceleration.Enabled);
            display.UpdateStabilization(stabilization.Enabled);
            display.UpdateAfterburner(afterburner.Enabled);
            RefreshPower(power.Enabled);
        };
        power.OnStateChanged.AddListener(RefreshPower);
        deceleration.OnStateChanged.AddListener(display.UpdateDeceleration);
        stabilization.OnStateChanged.AddListener(display.UpdateStabilization);
        afterburner.OnStateChanged.AddListener(display.UpdateAfterburner);
        Button("SmallButtonBased Docking", () =>
        {
            if (!power.Enabled) return;
            docked = !docked;
            DisplayMessage(docked ? "DOCKED" : "UNDOCKED");
        });
        Button("SmallButtonBased Mass", () =>
        {
            if (!power.Enabled) return;
            display.UpdateMass(1250);
            DisplayMessage("SAMPLE MASS");
        });
        Button("SmallButtonBased Up", () =>
        {
            if (power.Enabled) display.ScrollUp();
        });
        Button("SmallButtonBased Down", () =>
        {
            if (power.Enabled) display.ScrollDown();
        });
        Require<Space.Button>(transform, "SmallButtonBased Scan").gameObject.SetActive(true);
        Button("SmallButtonBased Scan", () =>
        {
            if (!power.Enabled) return;
            radar.FadeInInstantly();
            radar.FadeOut();
            DisplayMessage("SCAN COMPLETE");
        });

        void DisplayMessage(string message)
        {
            const int maxMessages = 8;
            if (messages.Count == maxMessages) messages.Dequeue();
            messages.Enqueue(message);
            display.LogText = string.Join("\n", messages);
        }

        void RefreshPower(bool enabled)
        {
            display.EnabledInstantly = enabled;
            if (!enabled) radar.FadeOutInstantly();
        }
    }

    private void BindCryo(Transform source)
    {
        const string leafPath = "DoorPivot/CrioCapsuleDoor";
        Transform leaf = Find(transform, leafPath);
        CryoPodDisplay display = Require<CryoPodDisplay>(leaf, ScreenPath);
        GameObject vitals = Find(display.transform, "OuterDisplay").gameObject;
        TMP_Text status = StockDeviceBindings.CryoStatus(display);
        CanvasGroup innerPanel = Require<CanvasGroup>(display.transform, "InnerDisplay");
        TMP_Text subject = Require<TMP_Text>(innerPanel.transform, "MessageLabel");
        GameObject cabinLights = Find(transform, "Lights").gameObject;
        // The stock screen is recessed behind the cover in this clone. Move
        // only the interior graphics into the cabin (3 cm at stock scale).
        innerPanel.transform.localPosition += Vector3.forward * 3f;
        var motion = StockDeviceBindings.CryoMotion(source.GetComponent<CryoPodAnimator>());

        // The stock detector covers the standing pocket. Guard the moving leaf's
        // path instead so a player clear of the threshold can seal the capsule.
        MeshCollider doorCollider = Require<MeshCollider>(transform, leafPath);
        Bounds sweep = doorCollider.sharedMesh.bounds;
        float doorHeight = sweep.size.y;
        BoxCollider center = Require<BoxCollider>(transform, "PlayerDetector");
        Bounds standing = new(center.center, center.size);
        // Follow the stock leaf's flat front and 45-degree wings through the slide.
        // Axis-aligned boxes around the wings intrude into the standing pocket.
        const float frontHalfWidth = 0.125f;
        const float frontThickness = 0.0625f;
        float wingRun = sweep.extents.x - frontHalfWidth;
        float wingCenter = sweep.extents.x - frontThickness * 0.25f - wingRun * 0.5f;
        float wingWidth = (frontThickness + motion.Slide) / Mathf.Sqrt(2f);
        float wingLength = (2f * wingRun + motion.Slide) / Mathf.Sqrt(2f);
        center.center = new Vector3(0f, sweep.center.y, sweep.min.z + (frontThickness - motion.Slide) * 0.5f);
        center.size = new Vector3(2f * frontHalfWidth, doorHeight, frontThickness + motion.Slide);
        BoxCollider left = WingGuard(-1f);
        BoxCollider right = WingGuard(1f);

        Interactable pad = Require<Interactable>(leaf, "Fingerprint");
        MeshCollider padCollider = Require<MeshCollider>(leaf, "Fingerprint");
        FadingAnimator padScreen = Require<FadingAnimator>(pad.transform, ScreenPath);
        Find(leaf, "Keyboard").gameObject.SetActive(false);
        Find(leaf, "EmptyKeyboard").gameObject.SetActive(false);
        StockDeviceBindings.UseLocalCryoPadLabel(pad);
        LocalLabel(pad.transform, "DisplayCanvas/Display/FingerprintDisplay/Title/Label").text = "OPEN";
        bool requestedOpen = true;
        bool awaitingExit = false;
        bool loggedObstruction = false;
        float progress = 2f;
        MoveDoor();
        pad.gameObject.SetActive(true);
        padCollider.enabled = false;
        cabinLights.SetActive(false);
        vitals.SetActive(false);
        initialize = () =>
        {
            display.EnabledInstantly = true;
            display.ShowEmptyPlayer();
            innerPanel.alpha = 1f;
            padScreen.gameObject.SetActive(true);
            padScreen.FadeInInstantly();
            pad.ClearHighlight();
            status.text = "OPEN";
        };
        pad.OnInteracted.AddListener(player =>
        {
            if (requestedOpen || player == null) return;
            awaitingExit = true;
            SetOpen(true);
        });
        advance = dt =>
        {
            Space.Player player = Players.Local;
            if (player == null || !player.TryGetComponent(out CharacterController body) || !body.enabled) return;
            Vector3 localCenter = transform.InverseTransformPoint(body.transform.TransformPoint(body.center));
            bool inside = standing.Contains(localCenter);
            if (awaitingExit && progress == 2f && localCenter.z < standing.min.z - 0.2f) awaitingExit = false;
            SetCabinOccupied(inside || !requestedOpen || awaitingExit, player);
            if (!awaitingExit && requestedOpen && progress == 2f)
            {
                if (!inside) loggedObstruction = false;
                else if (!DoorwayBlocked(body)) SetOpen(false);
                else if (!loggedObstruction)
                {
                    Debug.Log($"Map Builder cryo capsule waiting for leaf clearance at local body center {localCenter:F3}.");
                    loggedObstruction = true;
                }
            }
            if (!requestedOpen && progress > 0f && DoorwayBlocked(body))
            {
                Debug.Log("Map Builder cryo capsule reopened because the player crossed the doorway.");
                awaitingExit = true;
                SetOpen(true);
            }
            float target = requestedOpen ? 2f : 0f;
            if (progress == target) return;
            progress = Mathf.MoveTowards(progress, target, motion.Speed * dt);
            MoveDoor();
            if (progress == target)
            {
                padCollider.enabled = !requestedOpen;
                vitals.SetActive(!requestedOpen);
                status.text = requestedOpen ? "OPEN" : "SEALED";
                Debug.Log($"Map Builder cryo capsule reached {status.text}.");
            }
        };

        void MoveDoor()
        {
            // The scene source may already be open. Write the stock leaf's absolute pose.
            leaf.localPosition = new Vector3(0f, Travel(progress - 1f) * motion.Lift, -Travel(progress) * motion.Slide);
        }

        float Travel(float phase) => phase <= 0f ? 0f : phase >= 1f ? 1f : motion.Curve.Evaluate(phase);

        void SetCabinOccupied(bool occupied, Space.Player player)
        {
            if (cabinLights.activeSelf == occupied) return;
            cabinLights.SetActive(occupied);
            string? callSign = player.Data?.nickname;
            subject.text = occupied
                ? SceneLoader.Instance.GetTranslatedText("TXT_SUBJECT_DATA")
                    .Replace("<Index>", "1")
                    .Replace("<Nickname>", string.IsNullOrWhiteSpace(callSign) ? "Unknown" : callSign)
                : string.Empty;
        }

        BoxCollider WingGuard(float side)
        {
            var wing = new GameObject("Leaf clearance");
            wing.layer = center.gameObject.layer;
            wing.transform.SetParent(center.transform, false);
            wing.transform.SetLocalPositionAndRotation(
                new Vector3(side * wingCenter, sweep.center.y, -wingCenter - motion.Slide * 0.5f),
                Quaternion.Euler(0f, side * 45f, 0f));
            BoxCollider guard = wing.AddComponent<BoxCollider>();
            guard.size = new Vector3(wingWidth, doorHeight, wingLength);
            guard.isTrigger = true;
            return guard;
        }

        bool DoorwayBlocked(CharacterController body) =>
            Overlaps(center, body) || Overlaps(left, body) || Overlaps(right, body);

        static bool Overlaps(BoxCollider guard, CharacterController body) =>
            Physics.ComputePenetration(guard, guard.transform.position, guard.transform.rotation,
                body, body.transform.position, body.transform.rotation, out _, out _);

        void SetOpen(bool open)
        {
            requestedOpen = open;
            vitals.SetActive(false);
            padCollider.enabled = false;
            pad.ClearHighlight();
            status.text = open ? "OPENING" : "CLOSING";
            PlayOneShot(open ? motion.Open : motion.Close);
        }
    }

    private void BindCodeLock()
    {
        Transform screen = Find(transform, "DisplayCanvas/Background");
        string expected = StockCatalog.DefaultPinCode;
        const string blank = "----";
        const int pinTab = 1;
        string applied = blank;
        string outcome = "LOCK";
        char[] digits = blank.ToCharArray();
        int cursor = 0;
        int tab = pinTab;
        int option = 0;
        Transform panel = Find(screen, "Tab1");
        Transform footer = Find(panel, "Bottom");
        var tabs = new GameObject[3];
        var options = new GameObject[3];
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i] = Find(screen, $"Top/Tab{i + 1}/Selection").gameObject;
            options[i] = Find(footer, $"Option{i + 1}/Selection").gameObject;
        }
        string[] positions = { "Image", "Image (1)", "Image (2)", "Image (3)" };
        var labels = new TMP_Text[positions.Length];
        for (int i = 0; i < labels.Length; i++)
            labels[i] = LocalLabel(panel, $"Middle/{positions[i]}/Name");
        for (int i = 1; i <= 9; i++)
        {
            char digit = (char)('0' + i);
            Button($"SmallButton{i}", () =>
            {
                if (tab != pinTab) cursor = 0;
                tab = pinTab;
                option = 0;
                digits[cursor] = digit;
                cursor = (cursor + 1) % digits.Length;
                Refresh();
            });
        }
        Button("SmallButtonLeft", () => SelectTab(-1));
        Button("SmallButtonRight", () => SelectTab(1));
        Button("SmallButtonUp", () => SelectOption(-1));
        Button("SmallButtonDown", () => SelectOption(1));
        Button("SmallButtonEnter", Confirm);
        Refresh();

        void SelectTab(int direction)
        {
            tab = (tab + direction + tabs.Length) % tabs.Length;
            Refresh();
        }

        void SelectOption(int direction)
        {
            if (tab != pinTab) return;
            option = (option + direction + options.Length) % options.Length;
            Refresh();
        }

        void Confirm()
        {
            if (tab != pinTab) return;
            cursor = 0;
            switch (option)
            {
                case 0:
                    string entered = new(digits);
                    bool accepted = entered == expected;
                    if (accepted) applied = entered;
                    outcome = accepted ? "OPEN" : "FAIL";
                    tab = 2;
                    break;
                case 1:
                    digits = applied.ToCharArray();
                    break;
                case 2:
                    applied = blank;
                    digits = blank.ToCharArray();
                    outcome = "LOCK";
                    break;
            }
            Refresh();
        }

        void Refresh()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].SetActive(i == tab);
                options[i].SetActive(i == option);
            }
            footer.gameObject.SetActive(tab == pinTab);
            for (int i = 0; i < labels.Length; i++)
            {
                char value = tab == pinTab ? digits[i] : (tab == 0 ? expected[i] : outcome[i]);
                labels[i].text = tab == pinTab && i == cursor ? $"[{value}]" : value.ToString();
            }
        }
    }

    private void BindPaint(Transform source)
    {
        SkinChangerDisplay display = Require<SkinChangerDisplay>(transform, ScreenPath);
        Sprite[] samples = StockDeviceBindings.PaintSamples(source.GetComponent<SkinChanger>());
        if (samples.Length == 0) throw new InvalidDataException("The paint terminal is missing its stock swatches.");
        Transform panel = Find(display.transform, "MainDisplay");
        LocalLabel(panel, "Title/TItle").text = "SHIP SKIN";
        LocalLabel(panel, "Buy/PriceLabel").text = "SELECT";
        LocalLabel(panel, "SelectedMessage/PriceLabel").text = "SELECTED";
        Find(panel, "Price").gameObject.SetActive(false);
        Find(panel, "UpgradeBar").gameObject.SetActive(false);
        int shown = 0;
        int selected = 0;
        Button("Prev SmallButtonBased", () =>
        {
            shown = (shown + samples.Length - 1) % samples.Length;
            Refresh();
        });
        Button("Next SmallButtonBased", () =>
        {
            shown = (shown + 1) % samples.Length;
            Refresh();
        });
        Button("Buy SmallButtonBased", () =>
        {
            selected = shown;
            Refresh();
        });
        Refresh();

        void Refresh() => display.UpdateSkinPrreview(samples[shown].name, samples[shown], shown == selected);
    }

    private void BindDataBench()
    {
        Transform screen = Find(transform, ScreenPath);
        LocalLabel(screen, "TItlePanel/Title").text = "DIAGNOSTICS";
        TMP_Text record = LocalLabel(screen, "Title (1)");
        TMP_Text reading = LocalLabel(screen, "Title (2)");
        Space.PointLight indicator = Require<Space.PointLight>(transform, "PointLight");
        Space.Button[] buttons = GetComponentsInChildren<Space.Button>(true);
        if (buttons.Length != 3) throw new InvalidDataException("The data bench requires three stock buttons.");
        Array.Sort(buttons, (a, b) => a.transform.localPosition.x.CompareTo(b.transform.localPosition.x));
        string[] channels = ["HULL INTEGRITY", "AIR SENSORS", "COMM ARRAY"];
        string[] samples = ["CHECK PASSED", "SIGNAL STABLE", "LINK READY"];
        int selected = 0;
        float remaining = 0f;
        buttons[0].OnInteracted.AddListener(_ => Select(-1));
        buttons[2].OnInteracted.AddListener(_ => Select(1));
        buttons[1].OnInteracted.AddListener(_ =>
        {
            remaining = 1f;
            reading.text = "CHECKING";
            indicator.Activated = false;
        });
        advance = dt =>
        {
            if (remaining <= 0f) return;
            remaining -= dt;
            if (remaining > 0f) return;
            reading.text = samples[selected];
            indicator.Activated = true;
        };
        Select(0);

        void Select(int offset)
        {
            remaining = 0f;
            selected = (selected + offset + channels.Length) % channels.Length;
            record.text = channels[selected];
            reading.text = "READY";
            indicator.Activated = false;
        }
    }

    private void BindEngine()
    {
        Switch boost = Require<Switch>(transform, "SwitchBased Afterburner");
        Switch generation = Require<Switch>(transform, "SwitchBased Generation");
        Transform middle = Find(transform, ScreenPath + "/Middle");
        Transform boostIcon = Find(middle, "Boost/BoostImage");
        Transform generationIcon = Find(middle, "Generation/BoostImage");
        TMP_Text consumption = Require<TMP_Text>(middle, "FuelConsumptionValue");
        TMP_Text output = Require<TMP_Text>(middle, "FuelGenerationValue");
        Slider thrust = Require<Slider>(transform, ScreenPath + "/Top/ThrustValue");
        Find(middle, "TemperatureAlert").gameObject.SetActive(false);
        Find(middle, "OxygenAlert").gameObject.SetActive(false);
        Find(transform, "BrokenSmoke").gameObject.SetActive(false);
        boost.OnStateChanged.AddListener(_ => Refresh());
        generation.OnStateChanged.AddListener(_ => Refresh());
        initialize = Refresh;

        void Refresh()
        {
            boostIcon.gameObject.SetActive(boost.Enabled);
            generationIcon.gameObject.SetActive(generation.Enabled);
            thrust.SetValueWithoutNotify(boost.Enabled ? 0.85f : 0f);
            consumption.text = boost.Enabled ? "8 / S" : "0 / S";
            output.text = generation.Enabled ? "5 / S" : "0 / S";
        }
    }

    private void BindGenerator(Transform source)
    {
        Switch power = Require<Switch>(transform, "SwitchBased");
        ShakeAnimator shake = Require<ShakeAnimator>(transform, "FuelGenerator");
        Find(transform, "Particle System").gameObject.SetActive(false);
        EventReference sound = StockDeviceBindings.GeneratorSound(source.GetComponent<FuelGenerator>());
        initialize = () => SetRunning(power.Enabled);
        power.OnStateChanged.AddListener(SetRunning);

        void SetRunning(bool enabled)
        {
            if (enabled)
            {
                shake.StartShake();
                StartSound(sound);
            }
            else
            {
                shake.StopShake();
                StopSound();
            }
        }
    }

    private void PlayOneShot(EventReference sound)
    {
        if (!sound.IsNull) RuntimeManager.PlayOneShot(sound, transform.position);
    }
}
