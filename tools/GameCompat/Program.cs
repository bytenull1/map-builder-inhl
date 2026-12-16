using Mono.Cecil;
using Mono.Cecil.Cil;

bool explicitPaths = args is ["--paths", _, _, _];
if (args.Length != 2 && !explicitPaths)
{
    Console.Error.WriteLine("Usage: GameCompat <game-root> <MapBuilder.dll>");
    Console.Error.WriteLine("       GameCompat --paths <managed-dir> <bepinex-core-dir> <MapBuilder.dll>");
    return 2;
}

string managed = explicitPaths ? args[1] : Path.Combine(args[0], "Isolated Inhale_Data", "Managed");
string core = explicitPaths ? args[2] : Path.Combine(args[0], "BepInEx", "core");
string pluginPath = args[^1];
string gameAssembly = Path.Combine(managed, "Assembly-CSharp.dll");
if (!File.Exists(gameAssembly) || !Directory.Exists(core) || !File.Exists(pluginPath))
{
    Console.Error.WriteLine("Supply the Mono game installation with BepInEx and the built MapBuilder.dll.");
    return 2;
}

using var resolver = new DefaultAssemblyResolver();
foreach (string path in resolver.GetSearchDirectories()) resolver.RemoveSearchDirectory(path);
resolver.AddSearchDirectory(managed);
resolver.AddSearchDirectory(core);
var reader = new ReaderParameters { AssemblyResolver = resolver };
using var plugin = ModuleDefinition.ReadModule(pluginPath, reader);
using var game = ModuleDefinition.ReadModule(gameAssembly, reader);
var problems = new SortedSet<string>(StringComparer.Ordinal);

var types = plugin.GetTypeReferences().Where(reference => RuntimeAssembly(reference.Scope.Name)).ToArray();
var members = plugin.GetMemberReferences()
    .Where(reference => RuntimeAssembly(reference.DeclaringType.Scope.Name)).ToArray();
foreach (var reference in types) RequireResolved(reference.FullName, () => reference.Resolve());
foreach (var reference in members) RequireResolved(reference.FullName, () => reference.Resolve());

// Reflection and transpiler contracts from GameInternals*.cs have no direct metadata references.
(string Type, string Field)[] fields =
[
    ("Room", "content"), ("Room", "detector"), ("InstantItemDetector", "detectionBoxes"), ("Gate", "gateAnchors"),
    ("Gate", "startPos"), ("Gate", "openedWidth"), ("Powerable", "id"), ("Powerable", "endlessPowered"),
    ("AntiCrasher", "onCollision"), ("AntiCrasher", "gate"), ("EntryDetector", "door"),
    ("EntryDetector", "innerRoom"), ("EntryDetector", "outerRoom"), ("EntryDetector", "optimize"),
    ("PlayerDetector", "onPlayerEnter"), ("PlayerDetector", "onPlayerExit"), ("PlayerDetector", "helmetRequired"), ("SaveObject`1", "id"),
    ("SpaceObject", "mapIcon"), ("SpaceObject", "iconColor"), ("SpaceObject", "areaColor"),
    ("SpaceObject", "richPresenceName"), ("SpaceObject", "richPresenceImage"), ("SpaceObject", "randomAngle"),
    ("SpaceObject", "teleportPosition"), ("SpaceObject", "contentParent"), ("SpaceObject", "optimizedParent"),
    ("SpaceObject", "LODParent"), ("SpaceStation", "docker"), ("SpaceStation", "rooms"),
    ("SpaceStation", "exitAirlock"), ("SpaceStation", "environment"), ("Docker", "dockingPoint"), ("Docker", "door"),
    ("Docker", "entryRoom"), ("Docker", "fuelRefiller"), ("Docker", "oxygenRefiller"),
    ("PilotDisplay", "mapIcons"), ("PilotDisplay", "mapIconPrefab"), ("PilotDisplay", "mapIconsParent"),
    ("Furniture", "cachedParentRoom"), ("Detector", "onEnabled"),
    ("Switch", "onEnabled"), ("Switch", "onDisabled"), ("Switch", "onStateChanged"),
    ("PlayerController", "controller"), ("PlayerController", "buildMode"),
    ("PlayerController", "focusedInteractable"),
    ("PlayerController", "focusedFurniture"), ("PlacePreview", "targetRoom"),
    ("PlayerController", "controlledInteractable"), ("PlayerController", "primaryControlledInteractable"),
    ("PlayerController", "currentCameraLean"), ("PlayerController", "currentCameraTilt"),
    ("PlayerController", "gravityDirection"), ("PlayerController", "inertiaVector"),
    ("PlayerController", "isCrouched"), ("PlayerController", "isSprinting"),
    ("PlayerController", "wantsToCrouch"), ("PlayerController", "airTime"),
    ("PlayerController", "wasJumpButtonDown"), ("PlayerController", "wasCrouchButtonDown"),
    ("PlayerController", "lastSprintInputState"),
    ("PlayerData", "equipmentSystemData"), ("PlayerData", "healthSystemData"),
    ("PlayerData", "buffSystemData"), ("PlayerData", "cashSystemData"),
    ("PlayerData", "gameObjectData"), ("EquipmentSystemData", "charge"),
    ("HealthSystemData", "satiety"), ("HealthSystemData", "sleep"),
    ("HealthSystemData", "caffeine"), ("BuffSystemData", "buffs"), ("BuffData", "strength"),
    ("SaveData", "shipCash"), ("EquipmentSystem", "helmetMesh"), ("EquipmentSystem", "chestplateMesh"),
    ("EquipmentSystem", "beltMesh"), ("EquipmentSystem", "backpackMesh"), ("EquipmentSystem", "moving"),
    ("Switch", "switchEvent"), ("LightSource", "switchEvent"),
    ("RoomAmbience", "ambienceSound"), ("RoomAmbience", "reverbType"),
    ("PlantSpot", "plantMeshRenderer"), ("PlantSpot", "stage2Materials"), ("EquipmentHolder", "itemDetector"), ("SellStation", "scanningSoundInstance"),
    ("HealthSystem", "currentSpeedModifier"),
    ("GameManager", "playerPrefab"), ("PlayerController", "animator"),
    ("Grabbable", "cachedParentRoom"), ("Grabbable", "impactEvent"), ("Grabbable", "initiallyDisabled"),
    ("ChipStand", "chips"), ("ChipDispenser", "chipPrefab"), ("ChipDispenser", "spawnPoint"),
    ("SkinChanger", "shipMaterial"), ("SkinChanger", "currentSkinID"), ("ShipEditor", "touchPad"),
    ("DecryptionTable", "chipPlacer"), ("CryoPod", "hasOpened"),
    ("ChipDispenser", "display"), ("ChipDispenserDisplay", "printedTaskMessage"),
    ("ChipDispenserDisplay", "startedTaskMessage"), ("ChipDispenserDisplay", "completedTaskMessage"),
    ("MaintenanceBot", "initiallyEnabled"), ("Cleanable", "initiallyDirty"), ("Drill", "id"),
    ("Interactable", "outlines"), ("Interactable", "labelTarget"), ("Interactable", "onInteracted"),
    ("Interactable", "onConfirmed"), ("Interactable", "onClicked"), ("Interactable", "onLeft"),
    ("Drill", "progress"), ("LifecareController", "scanningSound"), ("RefillController", "refillSound"),
    ("FuelGenerator", "workingSound"), ("RefillController", "insertSound"), ("RefillController", "ejectSound"),
    ("SeedPack", "contents"), ("SkinChanger", "skinPreviews"), ("CryoPodDisplay", "nickname"),
    ("CryoPodAnimator", "openAnimationCurve"), ("CryoPodAnimator", "animationSpeed"), ("CryoPodAnimator", "slideRange"),
    ("CryoPodAnimator", "openRange"), ("CryoPodAnimator", "openEvent"), ("CryoPodAnimator", "closeEvent"),
    ("Interactable", "labelSignature"), ("SaveObjectData", "id"), ("Notepad", "inputField"),
    ("PilotDisplay", "alerts"), ("Switch", "initiallyEnabled"),
    ("Radio", "radioInstanceEvent"), ("Radio", "volumeDelta"),
    ("Radio", "autoplayLight"), ("Radio", "shuffleLight"), ("Radio", "replayLight"),
    ("PinCodeTemp", "inputField")
];
foreach (var (owner, name) in fields)
{
    var type = FindType(owner);
    while (type != null && !type.Fields.Any(field => field.Name == name))
        type = type.BaseType?.Resolve();
    if (type == null) problems.Add($"Field {owner}.{name}");
}

FindMethod("SceneLoader", "LoadScene", "System.Int32");
FindMethod("SceneLoader", "LoadGame", "System.String");
FindMethod("SceneLoader", "GetTranslatedText", "System.String");
FindMethod("GameManager", "FindObjectByID", "System.UInt32");
FindMethod("GameManager", "SaveGame", "System.String");
FindMethod("GameManager", "FixedUpdate");
FindMethod("GameManager", "SetGravity", "System.Single");
FindMethod("GameManager", "SetSpaceMute", "System.Single");
FindMethod("Airlock", "OnDestroy");
FindMethod("MusicManager", "StopMusic");
FindMethod("Menu", "Open");
FindMethod("Menu", "set_OnClosed", "UnityEngine.Events.UnityEvent`1<Menu>");
using var unityCore = ModuleDefinition.ReadModule(Path.Combine(managed, "UnityEngine.CoreModule.dll"), reader);
var prepareEvent = unityCore.GetType("UnityEngine.Events.UnityEventBase")?.Methods.SingleOrDefault(method =>
    method.Name == "PrepareInvoke" && !method.HasParameters);
if (prepareEvent?.ReturnType is not GenericInstanceType calls || calls.GenericArguments.Count != 1 ||
    !calls.GenericArguments[0].Resolve().Methods.Any(method =>
        method.Name == "Invoke" && ParametersMatch(method, ["System.Object[]"])))
    problems.Add("UnityEventBase.PrepareInvoke with invokable listeners");
FindMethod("ConsoleMenu", "Open");
FindMethod("PlayerController", "Leave");
FindMethod("PlayerController", "SwitchBuildMode");
FindMethod("PlayerController", "BuildFromInventory");
FindMethod("HealthSystem", "Die", "Space.Enums.DeathCause", "System.Boolean");
FindMethod("SaveParser", "WriteGlobalData", "Space.Data.GlobalData", "System.Boolean");
FindMethod("SaveData", "SaveObjectData", "Space.Data.SaveObjectData");
FindMethod("SaveData", "RemoveObjectData", "System.UInt32");
FindMethod("SaveData", "get_NextFreeID");
FindMethod("GameEventManager", "NotifyInteraction", "System.String");
string playerType = FindType("Player")?.FullName ?? "Player";
FindMethod("Switch", "SwitchState", playerType);
FindMethod("SellStation", "Scan", playerType);
FindMethod("Furniture", "ApplyData");
FindMethod("Grabbable", "ApplyData");
FindMethod("Refiller", "TryRefill", playerType);
FindMethod("Refiller", "IncreaseRefill", playerType);
FindMethod("Refiller", "DecreaseRefill", playerType);
FindMethod("Grabbable", "get_Title");
FindMethod("Grabbable", "SetParentRoom", "Room");
FindMethod("SkinChanger", "Select", playerType);
FindMethod("ChipDispenser", "Dispense");
FindMethod("ChipDispenserDisplay", "UpdateSelectedSequence", FindType("Sequence")?.FullName ?? "Sequence");
FindMethod("PlantSpot", "Tick");
FindMethod("Chip", "Load", playerType);
FindMethod("DecryptionTable", "Load", playerType);
FindMethod("NoteChipSequence", "RegisterChip", "System.UInt32");
FindMethod("CryoPod", "Close", playerType);
CheckCall(FindMethod("GameManager", "Awake"), "GameManager.Awake", "Grabbable", "OverrideIDs", "System.UInt32", "System.UInt32");
FindMethod("SpaceObject", "CreateData");
FindMethod("SpaceObject", "ApplyData");
FindMethod("AntiCrasher", "OnTriggerEnter", "UnityEngine.Collider");
FindMethod("Docker", "get_DockingOffset");
FindMethod("Refiller", "RefreshRefillAmountInstantly");
FindMethod("PilotDisplay", "Scan");
var saveData = FindType("SaveData");
if (saveData != null)
{
    CheckCall(FindMethod("SaveParser", "WriteSaveFile", saveData.FullName), "SaveParser.WriteSaveFile",
        "Newtonsoft.Json.JsonConvert", "SerializeObject", "System.Object", "Newtonsoft.Json.Formatting",
        "Newtonsoft.Json.JsonSerializerSettings");
}
CheckCall(FindMethod("SaveParser", "ReadSaveFile", "System.String"), "SaveParser.ReadSaveFile",
    "Newtonsoft.Json.JsonConvert", "DeserializeObject", "System.String", "Newtonsoft.Json.JsonSerializerSettings");

foreach (string problem in problems) Console.Error.WriteLine($"Missing or changed: {problem}");
Console.WriteLine($"Checked {types.Length} type references, {members.Length} member references, " +
                  $"and the GameInternals hook contracts. {problems.Count} issues.");
return problems.Count == 0 ? 0 : 1;

void RequireResolved(string name, Func<IMemberDefinition?> resolve)
{
    try
    {
        if (resolve() == null) problems.Add(name);
    }
    catch (AssemblyResolutionException error)
    {
        problems.Add($"{name} ({error.AssemblyReference.Name})");
    }
}

TypeDefinition? FindType(string name)
{
    var matches = game.Types.Where(type => type.Name == name).ToArray();
    if (matches.Length == 1) return matches[0];
    problems.Add($"Expected one game type named {name}, found {matches.Length}");
    return null;
}

MethodDefinition? FindMethod(string owner, string name, params string[] parameters)
{
    var type = FindType(owner);
    if (type == null) return null;
    var matches = type.Methods.Where(method => method.Name == name && ParametersMatch(method, parameters)).ToArray();
    if (matches.Length == 1) return matches[0];
    problems.Add($"Expected one {owner}.{name}({string.Join(", ", parameters)}), found {matches.Length}");
    return null;
}

void CheckCall(MethodDefinition? body, string description, string owner, string name, params string[] parameters)
{
    if (body?.HasBody == true && body.Body.Instructions.Any(instruction =>
        instruction.OpCode.Code is Code.Call or Code.Callvirt && instruction.Operand is MethodReference method &&
        method.DeclaringType.FullName == owner && method.Name == name && ParametersMatch(method, parameters))) return;
    problems.Add($"{description} call to {owner}.{name}({string.Join(", ", parameters)})");
}

static bool ParametersMatch(MethodReference method, string[] parameters) =>
    method.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(parameters);

static bool RuntimeAssembly(string name) =>
    name is "Assembly-CSharp" or "BepInEx" or "0Harmony" or "Newtonsoft.Json" or "FMODUnity" ||
    name.StartsWith("UnityEngine", StringComparison.Ordinal) ||
    name is "Unity.InputSystem" or "Unity.RenderPipelines.Universal.Runtime";
