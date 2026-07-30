using Dreamine.MVVM.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Dreamine.MVVM.Generators.Tests;

public sealed class GeneratorTests
{
    [Fact]
    public void Command_generates_direct_command_and_can_execute()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class MainViewModel
            {
                private bool CanSave() => true;
                [DreamineCommand(CommandName = "CommitCommand", CanExecute = nameof(CanSave))]
                private void Save() { }
            }
            """;

        var result = Run(source, new DreamineCommandSourceGenerator());

        var text = Assert.Single(result.GeneratedSources).SourceText.ToString();
        Assert.Contains("public ICommand CommitCommand", text);
        Assert.Contains("new __DreamineGeneratedCommand_Save(Save, CanSave)", text);
        Assert.Contains("public bool CanExecute(object? parameter) => _canExecute();", text);
    }

    [Fact]
    public void Command_generates_forwarder_and_normalizes_invocation()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class MainViewModel
            {
                private string Result { get; set; } = "";
                private string Load() => "ready";
                [DreamineCommand("Load", BindTo = nameof(Result))]
                private partial void LoadResult();
            }
            """;

        var text = Assert.Single(Run(source, new DreamineCommandSourceGenerator()).GeneratedSources).SourceText.ToString();

        Assert.Contains("var __result = Load();", text);
        Assert.Contains("Result = __result;", text);
    }

    [Theory]
    [InlineData("public class ViewModel", "private void Save()", "DMCMD002")]
    [InlineData("public partial class ViewModel", "private void Save(int value)", "DMCMD003")]
    [InlineData("public partial class ViewModel", "private void Save()", "DMCMD001")]
    public void Command_reports_invalid_declarations(string type, string method, string diagnosticId)
    {
        var source = $$"""
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            {{type}}
            {
                [DreamineCommand("Execute")]
                {{method}}
                private void Execute() { }
            }
            """;

        Assert.Contains(Run(source, new DreamineCommandSourceGenerator()).Diagnostics, d => d.Id == diagnosticId);
    }

    [Fact]
    public void Command_reports_name_conflict_and_missing_can_execute()
    {
        const string source = """
            using System.Windows.Input;
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class ViewModel
            {
                public ICommand SaveCommand => null!;
                [DreamineCommand(CanExecute = "Missing")]
                private void Save() { }
            }
            """;

        var diagnostics = Run(source, new DreamineCommandSourceGenerator()).Diagnostics;

        Assert.Contains(diagnostics, d => d.Id == "DMCMD004");
        Assert.Contains(diagnostics, d => d.Id == "DMCMD005");
    }

    [Theory]
    [InlineData("DreamineProperty", "private string _title = \"\";", "public string Title", "SetProperty(ref _title, value)")]
    [InlineData("DreamineProperty(\"Caption\")", "private string _title = \"\";", "public string Caption", "SetProperty(ref _title, value)")]
    [InlineData("DreamineModel", "private Model? _model;", "public global::Sample.Model Model", "_model = new global::Sample.Model()")]
    [InlineData("DreamineEvent", "private EventHub? _events;", "public global::Sample.EventHub Events", "DMContainer.Resolve<global::Sample.EventHub>()")]
    public void Auto_wiring_generates_expected_property(
        string attribute,
        string field,
        string expectedDeclaration,
        string expectedBody)
    {
        var source = $$"""
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public sealed class Model { }
            public sealed class EventHub { }
            public partial class ViewModel
            {
                [{{attribute}}]
                {{field}}
            }
            """;

        var text = Assert.Single(Run(source, new DreamineAutoWiringGenerator()).GeneratedSources).SourceText.ToString();

        Assert.Contains(expectedDeclaration, text);
        Assert.Contains(expectedBody, text);
    }

    [Fact]
    public void Auto_wiring_skips_nested_types_and_conflicting_members()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class Outer
            {
                public partial class Nested
                {
                    [DreamineProperty] private string _name = "";
                }
            }
            public partial class ViewModel
            {
                public string Name => "";
                [DreamineProperty] private string _name = "";
            }
            """;

        Assert.Empty(Run(source, new DreamineAutoWiringGenerator()).GeneratedSources);
    }

    [Fact]
    public void Entry_generates_bootstrap_for_valid_application()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace System.Windows { public class Application { } }
            namespace Sample
            {
                [DreamineEntry]
                public partial class App : System.Windows.Application { }
            }
            """;

        var text = Assert.Single(Run(source, new DreamineEntryGenerator()).GeneratedSources).SourceText.ToString();

        Assert.Contains("protected override void OnStartup", text);
        Assert.Contains("DreamineAppBuilder.Initialize(rootAssembly, options);", text);
        Assert.Contains("static partial void RegisterBefore();", text);
    }

    [Theory]
    [InlineData("[DreamineEntry] public class App : System.Windows.Application { }", "DMG001")]
    [InlineData("[DreamineEntry] public partial class App { }", "DMG002")]
    public void Entry_reports_invalid_entry(string declaration, string diagnosticId)
    {
        var source = $$"""
            using Dreamine.MVVM.Attributes;
            namespace System.Windows { public class Application { } }
            namespace Sample { {{declaration}} }
            """;

        Assert.Contains(Run(source, new DreamineEntryGenerator()).Diagnostics, d => d.Id == diagnosticId);
    }

    [Fact]
    public void Entry_reports_duplicate_valid_entries()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace System.Windows { public class Application { } }
            namespace Sample
            {
                [DreamineEntry] public partial class App1 : System.Windows.Application { }
                [DreamineEntry] public partial class App2 : System.Windows.Application { }
            }
            """;

        var result = Run(source, new DreamineEntryGenerator());

        Assert.Empty(result.GeneratedSources);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Id == "DMG003"));
    }

    [Fact]
    public void Generators_ignore_sources_without_matching_attributes()
    {
        const string source = "namespace Sample; public class PlainType { private int _value; }";

        Assert.Empty(Run(source, new DreamineAutoWiringGenerator()).GeneratedSources);
        Assert.Empty(Run(source, new DreamineCommandSourceGenerator()).GeneratedSources);
        Assert.Empty(Run(source, new DreamineEntryGenerator()).GeneratedSources);
    }

    private static GeneratorRunResult Run(string source, IIncrementalGenerator generator)
    {
        var compilation = CSharpCompilation.Create(
            "GeneratorTests",
            [CSharpSyntaxTree.ParseText(source)],
            GetReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _);
        return Assert.Single(driver.GetRunResult().Results);
    }

    private static IEnumerable<MetadataReference> GetReferences()
    {
        var trustedPlatformAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            ?.Split(Path.PathSeparator) ?? [];

        return trustedPlatformAssemblies
            .Append(typeof(DreamineCommandAttribute).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
    }
}
