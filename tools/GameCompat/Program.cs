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
    .Where(reference => RuntimeAssembly(reference.DeclaringType.GetElementType().Scope.Name)).ToArray();
foreach (var reference in types) RequireResolved(reference.FullName, () => reference.Resolve());
foreach (var reference in members) RequireResolved(reference.FullName, () => reference.Resolve());
int restricted = CheckAccess(plugin, problems);

// BepInEx entrypoint, Harmony hook targets, and transpiler call sites.
FindMethod("SceneLoader", "Awake");
FindMethod("SceneLoader", "LoadScene", "System.Int32");
FindMethod("SceneLoader", "LoadGame", "System.String");
FindMethod("SceneLoader", "GetTranslatedText", "System.String");
FindMethod("GameManager", "FindObjectByID", "System.UInt32");
FindMethod("GameManager", "SaveGame", "System.String");
FindMethod("GameManager", "Autosave", "System.String");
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
FindMethod("ConsoleMenu", "InputCommand", "System.String");
FindMethod("PlayerController", "Leave");
FindMethod("PlayerController", "SwitchBuildMode");
FindMethod("PlayerController", "BuildFromInventory");
FindMethod("HealthSystem", "Die", "Space.Enums.DeathCause", "System.Boolean");
FindMethod("SaveParser", "WriteGlobalData", "Space.Data.GlobalData", "System.Boolean");
FindMethod("SaveData", "SaveObjectData", "Space.Data.SaveObjectData");
FindMethod("SaveData", "RemoveObjectData", "System.UInt32");
FindMethod("SaveData", "get_NextFreeID");
FindMethod("GameEventManager", "NotifyInteraction", "System.String");
FindMethod("SpaceShip", "SetContentEnabled", "System.Boolean");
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
FindMethod("Refiller", "RefreshRefillAmount");
FindMethod("PilotDisplay", "Scan");
var saveData = FindType("SaveData");
if (saveData != null)
{
    var writer = FindMethod("SaveParser", "WriteSaveFile", saveData.FullName);
    CheckSaveWrite(writer);
}
CheckCall(FindMethod("SaveParser", "ReadSaveFile", "System.String"), "SaveParser.ReadSaveFile",
    "Newtonsoft.Json.JsonConvert", "DeserializeObject", "System.String", "Newtonsoft.Json.JsonSerializerSettings");

foreach (string problem in problems) Console.Error.WriteLine($"Missing or changed: {problem}");
Console.WriteLine($"Checked {types.Length} type references, {members.Length} member references, " +
                  $"{restricted} restricted references, and the GameInternals hook contracts. {problems.Count} issues.");
return problems.Count == 0 ? 0 : 1;

static int CheckAccess(ModuleDefinition module, ISet<string> misses)
{
    HashSet<string> allowed = new(StringComparer.Ordinal);
    foreach (CustomAttribute attribute in module.Assembly.CustomAttributes)
    {
        if (attribute.AttributeType.FullName == "System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute" &&
            attribute.ConstructorArguments.Count == 1 &&
            attribute.ConstructorArguments[0].Value is string target)
            allowed.Add(target);
    }

    string caller = module.Assembly.Name.Name;
    HashSet<string> bases = BaseTypeNames(module);
    Dictionary<string, int> denied = new(StringComparer.Ordinal);
    int count = 0;

    void Require(string assembly)
    {
        count++;
        if (!allowed.Contains(assembly))
            denied[assembly] = denied.TryGetValue(assembly, out int present) ? present + 1 : 1;
    }

    foreach (TypeReference reference in module.GetTypeReferences())
    {
        if (!RuntimeAssembly(reference.Scope.Name) ||
            reference.FullName == "System.Runtime.CompilerServices.IsExternalInit") continue;
        TypeDefinition? type = TryResolve(reference.Resolve);
        if (type != null && !TypeAccessible(type, bases, caller))
            Require(type.Module.Assembly.Name.Name);
    }
    foreach (MemberReference member in module.GetMemberReferences())
    {
        if (member.DeclaringType is ArrayType) continue;
        if (!RuntimeAssembly(member.DeclaringType.GetElementType().Scope.Name)) continue;
        TypeDefinition? declaring;
        int visibility;
        if (member is MethodReference methodReference && TryResolve(methodReference.Resolve) is { } method)
        {
            declaring = method.DeclaringType;
            visibility = (int)(method.Attributes & MethodAttributes.MemberAccessMask);
        }
        else if (member is FieldReference fieldReference && TryResolve(fieldReference.Resolve) is { } field)
        {
            declaring = field.DeclaringType;
            visibility = (int)(field.Attributes & FieldAttributes.FieldAccessMask);
        }
        else continue;

        bool friend = InternalsVisible(declaring.Module.Assembly, caller);
        if (!TypeAccessible(declaring, bases, caller) ||
            !MemberAccessible(visibility, bases.Contains(declaring.FullName), friend))
            Require(declaring.Module.Assembly.Name.Name);
    }
    foreach (var (assemblyName, countDenied) in denied)
        misses.Add($"access checks {assemblyName}: {countDenied} restricted references without IgnoresAccessChecksToAttribute");
    return count;
}

static T? TryResolve<T>(Func<T?> resolve) where T : class
{
    try { return resolve(); }
    catch (AssemblyResolutionException) { return null; }
}

static HashSet<string> BaseTypeNames(ModuleDefinition module)
{
    HashSet<string> names = new(StringComparer.Ordinal);
    foreach (TypeDefinition type in module.GetTypes())
    {
        for (TypeReference? current = type.BaseType; current != null; current = TryResolve(current.Resolve)?.BaseType)
            names.Add(current.GetElementType().FullName);
    }
    return names;
}

static bool InternalsVisible(AssemblyDefinition target, string caller)
{
    foreach (CustomAttribute attribute in target.CustomAttributes)
    {
        if (attribute.AttributeType.FullName != "System.Runtime.CompilerServices.InternalsVisibleToAttribute" ||
            attribute.ConstructorArguments.Count != 1 ||
            attribute.ConstructorArguments[0].Value is not string granted) continue;
        int comma = granted.IndexOf(',');
        string name = (comma < 0 ? granted : granted[..comma]).Trim();
        if (string.Equals(name, caller, StringComparison.Ordinal)) return true;
    }
    return false;
}

static bool TypeAccessible(TypeDefinition type, HashSet<string> bases, string caller)
{
    bool friend = InternalsVisible(type.Module.Assembly, caller);
    if (type.IsNested)
    {
        if (!TypeAccessible(type.DeclaringType, bases, caller)) return false;
        bool derived = bases.Contains(type.DeclaringType.FullName);
        return (type.Attributes & TypeAttributes.VisibilityMask) switch
        {
            TypeAttributes.NestedPublic => true,
            TypeAttributes.NestedFamily => derived,
            TypeAttributes.NestedAssembly => friend,
            TypeAttributes.NestedFamORAssem => derived || friend,
            TypeAttributes.NestedFamANDAssem => derived && friend,
            _ => false,
        };
    }
    return (type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public || friend;
}

static bool MemberAccessible(int visibility, bool derived, bool friend) => (MethodAttributes)visibility switch
{
    MethodAttributes.Public => true,
    MethodAttributes.Family => derived,
    MethodAttributes.Assembly => friend,
    MethodAttributes.FamORAssem => derived || friend,
    MethodAttributes.FamANDAssem => derived && friend,
    _ => false,
};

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
        Calls(instruction, owner, name, parameters))) return;
    problems.Add($"{description} call to {owner}.{name}({string.Join(", ", parameters)})");
}

void CheckSaveWrite(MethodDefinition? writer)
{
    if (writer?.HasBody == true)
    {
        var serializers = writer.Body.Instructions.Where(instruction =>
            Calls(instruction, "Newtonsoft.Json.JsonConvert", "SerializeObject", "System.Object",
                "Newtonsoft.Json.Formatting", "Newtonsoft.Json.JsonSerializerSettings")).ToArray();
        if (serializers.Length == 1 && serializers[0].Next is { } write &&
            Calls(write, "System.IO.File", "WriteAllText", "System.String", "System.String")) return;
    }
    problems.Add("SaveParser.WriteSaveFile must call JsonConvert.SerializeObject directly before File.WriteAllText");
}

static bool Calls(Instruction instruction, string owner, string name, params string[] parameters) =>
    instruction.OpCode.Code is Code.Call or Code.Callvirt && instruction.Operand is MethodReference method &&
    method.DeclaringType.FullName == owner && method.Name == name && ParametersMatch(method, parameters);

static bool ParametersMatch(MethodReference method, string[] parameters) =>
    method.Parameters.Select(parameter => parameter.ParameterType.FullName).SequenceEqual(parameters);

static bool RuntimeAssembly(string name) =>
    name is "Assembly-CSharp" or "BepInEx" or "0Harmony" or "Newtonsoft.Json" or "FMODUnity" ||
    name.StartsWith("UnityEngine", StringComparison.Ordinal) ||
    name is "Unity.InputSystem" or "Unity.RenderPipelines.Universal.Runtime";
