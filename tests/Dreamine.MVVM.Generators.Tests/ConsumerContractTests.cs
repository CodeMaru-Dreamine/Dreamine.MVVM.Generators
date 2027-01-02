using System.Collections.Immutable;
using Dreamine.MVVM.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Dreamine.MVVM.Generators.Tests;

/// <summary>Compiles consumer shapes and verifies diagnostics against the user's syntax tree.</summary>
public sealed class ConsumerContractTests
{
    private const string Imports = "using Dreamine.MVVM.Attributes;\n";
    private const string Set = "void SetProperty<T>(ref T field, T value) => field = value;";
    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(DreaminePropertyAttribute).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(file => (MetadataReference)MetadataReference.CreateFromFile(file))
            .ToImmutableArray();

    private static CSharpCompilation Source(params string[] sources) => CSharpCompilation.Create(
        "Consumer", sources.Select((source, i) => CSharpSyntaxTree.ParseText(Imports + source, path: $"Input{i}.cs")),
        References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static CSharpGeneratorDriver Driver(bool track = false) => CSharpGeneratorDriver.Create(
        [new DreamineAutoWiringGenerator().AsSourceGenerator(), new DreamineCommandSourceGenerator().AsSourceGenerator(),
         new DreamineEntryGenerator().AsSourceGenerator()],
        driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, track));

    private static GeneratorDriverRunResult Generate(params string[] sources)
    {
        var result = Driver().RunGeneratorsAndUpdateCompilation(Source(sources), out var output, out _).GetRunResult();
        Assert.All(result.Results, g => Assert.Null(g.Exception));
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        return result;
    }

    /// <summary>Verifies declared accessibility, type parameters, constraints and escaped names.</summary>
    [Theory]
    [InlineData("internal partial class Item")]
    [InlineData("abstract partial class Item<T> where T : class")]
    [InlineData("internal sealed partial record class @struct<T> where T : notnull")]
    [InlineData("public partial record struct Item<T> where T : struct")]
    [InlineData("public sealed partial class 공개클래스")]
    public void PropertyPreservesContainerAndNullableValue(string header)
    {
        var result = Generate($"namespace @namespace; {header} {{ {Set} [DreamineProperty(\"class\")] private string? @event; }}");
        var generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("string? @class", generated);
        Assert.Contains("ref @event", generated);
    }

    /// <summary>Preserves naming and notifications across files without requiring Core for a plain property.</summary>
    [Fact]
    public void PartialPropertyDoesNotDependOnCoreOrShadowValue()
    {
        var result = Generate("partial class Screen { [DreamineProperty] private int value; }",
            $"partial class Screen {{ {Set} int Read() => Value; }}");
        Assert.Contains("ref this.value", Assert.Single(result.GeneratedTrees).ToString());
    }

    /// <summary>Verifies that the method and the generated class use the exact original identifiers.</summary>
    [Theory]
    [InlineData("partial class Outer { private protected partial class Inner<T> where T : class", "}")]
    [InlineData("internal partial record @struct<T> where T : struct", "")]
    [InlineData("public partial class @namespace", "")]
    public void CommandPreservesContainerAndMethod(string header, string close)
    {
        var result = Generate($"{header} {{ [DreamineCommand(CommandName=\"class\")] private void @return() {{ }} }} {close}");
        Assert.Contains("@class", Assert.Single(result.GeneratedTrees).ToString());
    }

    /// <summary>Two unrelated symbols with formerly identical hint names must both compile.</summary>
    [Theory]
    [InlineData("namespace A.B { public partial class X", "namespace A_B { public partial class X", "}")]
    [InlineData("public partial class X", "public partial class X<T>", "")]
    [InlineData("public partial class Item", "public partial class item", "")]
    public void HintsAreUniqueAndDeterministic(string left, string right, string close)
    {
        string Body(string header) => $"{header} {{ {Set} [DreamineProperty] int _count; [DreamineCommand] void Run() {{ }} }}{close}";
        var first = Generate(Body(left), Body(right));
        var second = Generate(Body(right), Body(left));
        static string[] Hints(GeneratorDriverRunResult r) =>
            r.GeneratedTrees.Select(t => t.FilePath + "\n" + t).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        Assert.Equal(4, first.GeneratedTrees.Length);
        Assert.Equal(Hints(first), Hints(second));
    }

    /// <summary>Reports bad inputs at the originating declaration without crashing Roslyn.</summary>
    [Theory]
    [InlineData("partial record @class<T> { [DreamineProperty(\"class\")] int _x; }", "DMW004")]
    [InlineData("partial record @class<T> { [DreamineCommand(CommandName=\"class\")] void Run(){} }", "DMCMD007")]
    [InlineData("file partial class A { [DreamineProperty] int _x; }", "DMW001")]
    [InlineData("file partial class A { [DreamineCommand] void Click(){} }", "DMCMD002")]
    [InlineData("partial class A { [DreamineCommand] partial void Missing(); }", "DMCMD007")]
    [InlineData("partial class A { [DreamineCommand(BindTo=\"Value\")] void Missing(){} }", "DMCMD007")]
    [InlineData("partial class A { [DreamineCommand(\"Get\", BindTo=\"Value;\")] partial void Missing(); }", "DMCMD007")]
    [InlineData("class Base { private bool Allow() => true; } partial class A : Base { [DreamineCommand(CanExecute=\"Allow\")] void Go(){} }", "DMCMD005")]
    [InlineData("partial class A { [DreamineCommand(CanExecute=\"Try\")] void Go(){} bool Try(int i) => true; }", "DMCMD005")]
    [InlineData("partial class A { [DreamineCommand(CanExecute=\"Value\")] void Go(){} int Value() => 2; }", "DMCMD005")]
    [InlineData("class A { [DreamineProperty] int _x; }", "DMW001")]
    [InlineData("partial class A { [DreamineProperty] readonly int _x; }", "DMW002")]
    [InlineData("partial class A { [DreamineProperty] static int _x; }", "DMW002")]
    [InlineData("partial class A { [DreamineProperty(\"bad name\")] int _x; }", "DMW003")]
    [InlineData("partial class A { [DreamineProperty] int _x; [DreamineProperty(\"X\")] int _y; }", "DMW004")]
    [InlineData("partial class A { [DreamineProperty] int _x; int X; }", "DMW004")]
    [InlineData("partial class A { [DreamineModel, DreamineEvent] object _x; }", "DMW005")]
    [InlineData("partial class A { [DreamineProperty, DreamineProperty] int _x; }", "DMW005")]
    [InlineData("partial class A { partial class B { [DreamineProperty] int _x; } }", "DMW006")]
    [InlineData("partial class A { [DreamineProperty(\"GoCommand\")] int _x; [DreamineCommand] void Go(){} }", "DMW004")]
    [InlineData("class Parent { partial class Child { [DreamineCommand] void Run(){} } }", "DMCMD002")]
    [InlineData("partial class A { [DreamineCommand] async void Go(){ await System.Threading.Tasks.Task.Yield(); } }", "DMCMD003")]
    [InlineData("static partial class A { [DreamineCommand] static void Run(){} }", "DMCMD003")]
    [InlineData("partial class A { [DreamineCommand(CommandName=\"x y\")] void Run(){} }", "DMCMD007")]
    [InlineData("partial class A { [DreamineCommand(\"Run(); Stop()\")] partial void Go(); }", "DMCMD007")]
    [InlineData("partial class A { [DreamineCommand] void Run(System.Threading.CancellationToken token){} }", "DMCMD003")]
    [InlineData("partial class A { [DreamineCommand] void Run(){} [DreamineCommand] void Run(int arg){} }", "DMCMD003")]
    [InlineData("partial class A { [DreamineCommand(CanExecute=nameof(Ok))] void Run(){} bool Ok<T>() => true; }", "DMCMD005")]
    [InlineData("[DreamineEntry] partial class A {}", "DMG002")]
    public void InvalidInputHasStableSourceDiagnostic(string source, string id)
    {
        var run = Driver().RunGenerators(Source(source)).GetRunResult();
        Assert.All(run.Results, result => Assert.Null(result.Exception));
        var diagnostic = Assert.Contains(id, run.Diagnostics.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First()));
        Assert.True(diagnostic.Location.IsInSource);
        Assert.Equal("Input0.cs", diagnostic.Location.GetLineSpan().Path);
        Assert.True(diagnostic.Location.SourceSpan.Length > 0);
    }

    /// <summary>Validation considers inherited callable members and respects hiding.</summary>
    [Fact]
    public void InheritedCanExecuteIsBound()
    {
        var run = Generate("""
            public class Parent { protected bool Allowed() => true; }
            internal partial class Screen : Parent
            {
                [DreamineCommand(CanExecute = nameof(Allowed))]
                void Save() { }
            }
            """);
        Assert.Empty(run.Diagnostics);
        Assert.Contains("Save, Allowed", Assert.Single(run.GeneratedTrees).ToString());
    }

    /// <summary>A second annotated partial file is not a second application entry.</summary>
    [Fact]
    public void EntryUsesDeclaringAttributeAndActualAccessibility()
    {
        var run = Driver().RunGenerators(Source(
            "namespace System.Windows { public class Application {} } [DreamineEntry] internal partial class App : System.Windows.Application {}",
            "[System.Obsolete] internal partial class App {}")).GetRunResult();
        Assert.Empty(run.Diagnostics);
        Assert.Contains("internal partial class App", Assert.Single(run.GeneratedTrees).ToString());
    }

    /// <summary>Checks cached source outputs after an edit to an unrelated syntax tree.</summary>
    [Fact]
    public void UnrelatedEditReusesOutput()
    {
        var initial = Source("public partial class M { [DreamineProperty] int _n; [DreamineCommand] void Run() {} }", "class Other {}");
        var first = Driver(true).RunGenerators(initial);
        var updated = initial.ReplaceSyntaxTree(initial.SyntaxTrees.Last(), CSharpSyntaxTree.ParseText("class Other { int n; }"));
        var run = first.RunGenerators(updated).GetRunResult();
        Assert.Equal(2, run.GeneratedTrees.Length);
        var outputs = run.Results.SelectMany(g => g.TrackedOutputSteps.Values)
            .SelectMany(o => o).SelectMany(step => step.Outputs).ToArray();
        Assert.NotEmpty(outputs);
        Assert.All(outputs, output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
    }

    /// <summary>Emits the correct nested access modifier and preserves a static outer type.</summary>
    [Theory]
    [InlineData("private")]
    [InlineData("internal")]
    [InlineData("public")]
    [InlineData("protected")]
    [InlineData("protected internal")]
    [InlineData("private protected")]
    public void PreservesNestedVisibility(string access)
    {
        var result = Generate($"partial class Host {{ {access} partial class Dialog {{ [DreamineCommand] void Submit() {{ }} }} }}");
        Assert.Contains(access + " partial class Dialog", Assert.Single(result.GeneratedTrees).ToString());
    }

    /// <summary>Checks an inheritance boundary and ignores unrelated attributes and local variables.</summary>
    [Fact]
    public void KeepsStaticOuterAndInAssemblyAccessibility()
    {
        var result = Generate("""
            class Parent { internal bool Permit() => true; }
            static partial class Container
            {
                private partial class Worker : Parent
                {
                    [System.Obsolete] private int _metadata;
                    [DreamineCommand(CanExecute = nameof(Permit))]
                    private void Invoke() { int flag = 1; _metadata = flag; }
                }
            }
            """);
        string output = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("static partial class Container", output);
        Assert.Contains("Invoke, Permit", output);
    }

    /// <summary>Events use the scope of their object only if the referenced Core supports it.</summary>
    [Theory]
    [InlineData("partial class", true, "DreamineObjectServices.Resolve<global::Hub>(this)")]
    [InlineData("partial record", true, "DreamineObjectServices.Resolve<global::Hub>(this)")]
    [InlineData("partial struct", true, "global::Dreamine.MVVM.Core.DMContainer.Resolve<global::Hub>()")]
    [InlineData("partial class", false, "global::Dreamine.MVVM.Core.DMContainer.Resolve<global::Hub>()")]
    public void EventFollowsTheScopeWhenCoreSupportsIt(string kind, bool supported, string expected)
    {
        string core = "namespace Dreamine.MVVM.Core { public static class DMContainer { public static T Resolve<T>() where T : class => null!; } }";
        if (supported)
        {
            core += "namespace Dreamine.MVVM.Core.DependencyInjection { public static class DreamineObjectServices { public static T Resolve<T>(object owner) where T : class => null!; } }";
        }

        var result = Generate($"public class Hub {{ }} public {kind} Screen {{ [DreamineEvent] private Hub? _hub; }}", core);
        Assert.Contains(expected, Assert.Single(result.GeneratedTrees).ToString());
    }

    /// <summary>Read-only model and value-type event references must not be assigned by generated getters.</summary>
    [Fact]
    public void KeepsReferenceOwnershipForReadOnlyAndValueFields()
    {
        var result = Generate("""
            partial class Details
            {
                [DreamineModel] private readonly object _model = new();
                [DreamineEvent] private int _index;
            }
            """);
        Assert.Equal(2, result.GeneratedTrees.Length);
        Assert.All(result.GeneratedTrees, tree => Assert.DoesNotContain("DMContainer.Resolve", tree.ToString()));
    }

    /// <summary>Entry points with user startup hooks or unconstructable containers are diagnosed.</summary>
    [Theory]
    [InlineData("partial class App<T> : System.Windows.Application {}")]
    [InlineData("partial class App : System.Windows.Application { void OnStartup(System.Windows.StartupEventArgs e){} }")]
    public void DiagnosesUnsupportedEntry(string entry)
    {
        var run = Driver().RunGenerators(Source(
            "namespace System.Windows { public class Application {} public class StartupEventArgs {} } [DreamineEntry] " + entry)).GetRunResult();
        Assert.Contains(run.Diagnostics, diagnostic => diagnostic.Id == "DMG004" && diagnostic.Location.IsInSource);
        Assert.Empty(run.GeneratedTrees);
    }

    /// <summary>Refuses generators when the caller has cancelled the compilation.</summary>
    [Fact]
    public void HonorsCancellationBeforeProducingOutputs()
    {
        var compilation = Source("partial class A { [DreamineCommand] void Click(){} }");
        using var token = new CancellationTokenSource();
        token.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Driver().RunGenerators(compilation, token.Token));
    }
}
