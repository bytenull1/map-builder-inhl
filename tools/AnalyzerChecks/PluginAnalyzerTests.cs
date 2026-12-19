using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Custom.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

public sealed class PluginAnalyzerTests
{
    private static readonly MetadataReference[] References = CreateReferences();

    private static MetadataReference[] CreateReferences()
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is "System.Private.CoreLib.dll" or "System.Runtime.dll")
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        var game = CSharpCompilation.Create("Game", [CSharpSyntaxTree.ParseText("""
            public class GameState { public int Value; public int Count { get; set; } public void Save() {} }
            """)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        return [.. references, game.ToMetadataReference()];
    }

    private const string Prelude = """
        #nullable enable
        using System;
        using System.Reflection;
        using HarmonyLib;
        [assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("Game")]
        namespace System.Runtime.CompilerServices
        {
            public class IgnoresAccessChecksToAttribute(string name) : Attribute { }
        }
        namespace UnityEngine { public class Object {} }
        class Component : UnityEngine.Object { public int Count => 1; }
        class Widget : Component {}
        class Model
        {
            public int Value;
            public readonly int Locked;
            private int Hidden;
            public int Count { get; private set; }
            public void Save() {}
            public void Run() {}
            public void Run(int i) {}
        }
        namespace HarmonyLib
        {
            static class AccessTools
            {
                public static FieldInfo Field(Type type, string name) => throw new Exception();
                public static MethodInfo Method(Type type, string name) => throw new Exception();
            }
            class Traverse
            {
                public static Traverse Create(Type type) => new();
                public Traverse Field(string name) => this;
                public T GetValue<T>() => default;
            }
        }
        class Probe
        {
            static readonly FieldInfo Cached = AccessTools.Field(typeof(GameState), "Value");
            void Check(Model model, Widget? widget, Type dynamicType, string name, GameState game)
            {
        """;

    private static async Task<ImmutableArray<Diagnostic>> Analyze(string body)
    {
        var tree = CSharpSyntaxTree.ParseText(Prelude + "\n" + body + "\n}}");
        var compilation = CSharpCompilation.Create("Plugin", [tree], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        return await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new PluginAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    [Theory]
    [InlineData("CUST001", "Cached.GetValue(game);")]
    [InlineData("CUST001", "typeof(GameState).GetProperty(nameof(GameState.Count))?.SetValue(game, 1);")]
    [InlineData("CUST001", "AccessTools.Method(typeof(GameState), \"Save\").Invoke(game, null);")]
    [InlineData("CUST001", "Traverse.Create(typeof(GameState)).Field(\"Value\").GetValue<int>();")]
    [InlineData("CUST002", "bool Alive<T>(T value) where T : Component => value is { };")]
    [InlineData("CUST002", "_ = widget is { };")]
    [InlineData("CUST002", "_ = widget is not { Count: 1 };")]
    [InlineData("CUST002", "_ = (object)widget is Component { Count: > 0 };")]
    [InlineData("CUST002", "_ = widget switch { { } w => w.Count, _ => 0 };")]
    [InlineData("CUST003", "_ = widget!.Count;")]
    [InlineData("CUST003", "string missing = null!;")]
    [InlineData("CUST004", "var f = typeof(Model).GetField(\"Value\"); f?.GetValue(model);")]
    [InlineData("CUST004", "typeof(Model).GetProperty(\"Count\")?.GetValue(model);")]
    [InlineData("CUST004", "typeof(Model).GetMethod(\"Save\")?.Invoke(model, null);")]
    public async Task ReportsExpectedRule(string id, string code)
    {
        var diagnostic = Assert.Single(await Analyze(code));
        Assert.Equal(id, diagnostic.Id);
        Assert.True(diagnostic.Location.IsInSource);
    }

    [Theory]
    [InlineData("var f = typeof(Model).GetField(\"Value\"); f = dynamicType.GetField(name); f?.GetValue(model);")]
    [InlineData("typeof(GameState).GetField(name)?.GetValue(game);")]
    [InlineData("typeof(Model).GetField(\"Missing\")?.GetValue(model);")]
    [InlineData("typeof(Model).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);")]
    [InlineData("dynamicType.GetField(\"Value\")?.GetValue(model);")]
    [InlineData("typeof(Model).GetField(name)?.GetValue(model);")]
    [InlineData("typeof(Model).GetField(\"Hidden\", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(model);")]
    [InlineData("typeof(Model).GetField(\"Locked\")?.SetValue(model, 1);")]
    [InlineData("typeof(Model).GetProperty(\"Count\")?.SetValue(model, 1);")]
    [InlineData("typeof(Model).GetMethod(\"Run\")?.Invoke(model, null);")]
    [InlineData("var target = AccessTools.Method(typeof(GameState), \"Save\"); _ = target.Name;")]
    [InlineData("Action callback = model.Save; callback.Invoke();")]
    [InlineData("_ = model is { Count: 0 };")]
    [InlineData("_ = widget != null && widget.Count != 0;")]
    [InlineData("if (widget != null) _ = widget.Count;")]
    [InlineData("string value = null!; // Initialized by the caller before use.")]
    [InlineData("// The caller has already validated widget.\n_ = widget!.Count;")]
    public async Task LeavesLegitimateUsesAlone(string code) => Assert.Empty(await Analyze(code));
}
