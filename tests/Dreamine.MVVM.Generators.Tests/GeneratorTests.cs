using Dreamine.MVVM.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Reflection;
using System.Windows.Input;
using Xunit;

namespace Dreamine.MVVM.Generators.Tests;

public sealed class GeneratorTests
{
    private static readonly string[] CommandNames = { "SaveCommand", "SendCommand", "CheckCommand" };

    /// <summary>Both synchronous and async commands respect the current predicate on direct calls.</summary>
    [Fact]
    public void GeneratedCommandsRecheckEligibilityOnExecute()
    {
        const string source = """
            using System.Threading.Tasks;
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            internal partial class EditViewModel
            {
                public bool Enabled { get; set; }
                public int Calls { get; private set; }
                private bool CanSave() => Enabled;
                [DreamineCommand(CanExecute = nameof(CanSave))]
                private void Save() => Calls++;
                [DreamineCommand(CanExecute = nameof(CanSave))]
                private Task Send() { Calls++; return Task.CompletedTask; }
                [DreamineCommand(CanExecute = nameof(CanSave))]
                private ValueTask Check() { Calls++; return ValueTask.CompletedTask; }
            }
            """;
        var assembly = CompileGeneratedAssembly(source);
        var type = GetRequiredType(assembly, "Sample.EditViewModel");
        var vm = Activator.CreateInstance(type)!;
        var commands = CommandNames
            .Select(name => Assert.IsType<ICommand>(GetRequiredProperty(type, name).GetValue(vm), exactMatch: false))
            .ToList();
        Assert.All(commands, cmd => { Assert.False(cmd.CanExecute(null)); cmd.Execute(null); });
        Assert.Equal(0, GetRequiredProperty(type, "Calls").GetValue(vm));
        GetRequiredProperty(type, "Enabled").SetValue(vm, true);
        Assert.All(commands, cmd => cmd.Execute(null));
        Assert.Equal(3, GetRequiredProperty(type, "Calls").GetValue(vm));
    }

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

    [Fact]
    public void Command_generates_void_forwarder_without_a_binding_target()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class MainViewModel
            {
                private void Execute() { }

                [DreamineCommand("Execute()")]
                private partial void Run();
            }
            """;

        var (result, outputCompilation) = RunWithCompilation(source, new DreamineCommandSourceGenerator());

        var text = Assert.Single(result.GeneratedSources).SourceText.ToString();
        AssertNoCompilationErrors(outputCompilation);
        Assert.Contains("private partial void Run()", text);
        Assert.Contains("Execute();", text);
        Assert.DoesNotContain("var __result", text);
    }

    [Fact]
    public void Command_generates_task_command_with_can_execute_reentry_and_failure_surfaces()
    {
        const string source = """
            using System.Threading.Tasks;
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class MainViewModel
            {
                private bool CanLoad() => true;

                [DreamineCommand(CommandName = "LoadCommand", CanExecute = nameof(CanLoad))]
                private Task LoadAsync() => Task.CompletedTask;
            }
            """;

        var (result, outputCompilation) = RunWithCompilation(source, new DreamineCommandSourceGenerator());

        var text = Assert.Single(result.GeneratedSources).SourceText.ToString();
        AssertNoCompilationErrors(outputCompilation);
        Assert.Contains("using System.Threading.Tasks;", text);
        Assert.Contains("new __DreamineGeneratedCommand_LoadAsync(LoadAsync, CanLoad)", text);
        Assert.Contains("private readonly Func<global::System.Threading.Tasks.Task> _execute;", text);
        Assert.Contains("public void NotifyLoadCommandCanExecuteChanged()", text);
        Assert.Contains("public Exception? LoadCommandLastException =>", text);
        Assert.Contains("public event EventHandler<Exception>? LoadCommandExecutionFailed", text);
        Assert.Contains("Volatile.Read(ref _isExecuting) == 0 && _canExecute()", text);
        Assert.Contains("Interlocked.CompareExchange(ref _isExecuting, 1, 0)", text);
        Assert.Contains("await _execute().ConfigureAwait(true);", text);
        Assert.Contains("ReportExecutionFailure(exception);", text);
        Assert.Contains("foreach (EventHandler<Exception> handler in handlers.GetInvocationList())", text);
        Assert.DoesNotContain("LoadAsync().AsTask()", text);
    }

    [Fact]
    public void Command_generates_value_task_forwarder_and_adapts_it_to_task()
    {
        const string source = """
            using System.Threading.Tasks;
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class MainViewModel
            {
                private ValueTask FetchAsync() => ValueTask.CompletedTask;

                [DreamineCommand("FetchAsync()")]
                private partial ValueTask RefreshAsync();
            }
            """;

        var (result, outputCompilation) = RunWithCompilation(source, new DreamineCommandSourceGenerator());

        var text = Assert.Single(result.GeneratedSources).SourceText.ToString();
        AssertNoCompilationErrors(outputCompilation);
        Assert.Contains("new __DreamineGeneratedCommand_RefreshAsync(() => RefreshAsync().AsTask())", text);
        Assert.Contains("private partial ValueTask RefreshAsync()", text);
        Assert.Contains("return FetchAsync();", text);
        Assert.Contains("Volatile.Read(ref _isExecuting) == 0;", text);
        Assert.DoesNotContain("private readonly Func<bool> _canExecute;", text);
    }

    [Theory]
    [InlineData("private int Save() => 0;")]
    [InlineData("private System.Threading.Tasks.Task<int> Save() => System.Threading.Tasks.Task.FromResult(0);")]
    [InlineData("private System.Threading.Tasks.ValueTask<int> Save() => new(0);")]
    [InlineData("private void Save<T>() { }")]
    public void Command_reports_DMCMD003_for_unsupported_parameterless_signatures(string method)
    {
        var source = $$"""
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class ViewModel
            {
                [DreamineCommand]
                {{method}}
            }
            """;

        var result = Run(source, new DreamineCommandSourceGenerator());

        Assert.Empty(result.GeneratedSources);
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "DMCMD003");
        Assert.Contains("parameterless void, Task, or ValueTask", diagnostic.GetMessage());
    }

    [Theory]
    [InlineData("private object _saveCommand = new();", "private void Save() { }", "_saveCommand")]
    [InlineData("private sealed class __DreamineGeneratedCommand_Save { }", "private void Save() { }", "__DreamineGeneratedCommand_Save")]
    [InlineData("private void NotifySaveCommandCanExecuteChanged() { }", "private void Save() { }", "NotifySaveCommandCanExecuteChanged")]
    [InlineData("private System.Exception? SaveCommandLastException => null;", "private System.Threading.Tasks.Task Save() => System.Threading.Tasks.Task.CompletedTask;", "SaveCommandLastException")]
    [InlineData("private event System.EventHandler<System.Exception>? SaveCommandExecutionFailed;", "private System.Threading.Tasks.Task Save() => System.Threading.Tasks.Task.CompletedTask;", "SaveCommandExecutionFailed")]
    public void Command_reports_DMCMD006_when_a_generated_support_member_already_exists(
        string existingMember,
        string commandMethod,
        string conflictingName)
    {
        var source = $$"""
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class ViewModel
            {
                {{existingMember}}

                [DreamineCommand]
                {{commandMethod}}
            }
            """;

        var result = Run(source, new DreamineCommandSourceGenerator());

        Assert.Empty(result.GeneratedSources);
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "DMCMD006");
        Assert.Contains($"'{conflictingName}'", diagnostic.GetMessage());
    }

    [Fact]
    public void Command_reports_property_and_support_conflicts_between_candidates()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class ViewModel
            {
                [DreamineCommand(CommandName = "SharedCommand")]
                private void Save() { }

                [DreamineCommand(CommandName = "SharedCommand")]
                private void Load() { }
            }
            """;

        var result = Run(source, new DreamineCommandSourceGenerator());

        Assert.Empty(result.GeneratedSources);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Id == "DMCMD004"));
        Assert.Equal(4, result.Diagnostics.Count(d => d.Id == "DMCMD006"));
        Assert.All(
            result.Diagnostics.Where(d => d.Id == "DMCMD004"),
            diagnostic => Assert.Contains("'SharedCommand'", diagnostic.GetMessage()));
    }

    [Fact]
    public void Command_reports_DMCMD006_when_a_property_claims_another_commands_support_name()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class ViewModel
            {
                [DreamineCommand(CommandName = "_saveCommand")]
                private void Load() { }

                [DreamineCommand]
                private void Save() { }
            }
            """;

        var result = Run(source, new DreamineCommandSourceGenerator());

        Assert.Empty(result.GeneratedSources);
        Assert.Equal(2, result.Diagnostics.Count(d => d.Id == "DMCMD006"));
        Assert.All(
            result.Diagnostics.Where(d => d.Id == "DMCMD006"),
            diagnostic => Assert.Contains("'_saveCommand'", diagnostic.GetMessage()));
    }

    [Fact]
    public void Commands_with_the_same_generated_names_in_different_types_do_not_conflict()
    {
        const string source = """
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class FirstViewModel
            {
                [DreamineCommand]
                private void Save() { }
            }

            public partial class SecondViewModel
            {
                [DreamineCommand]
                private void Save() { }
            }
            """;

        var result = Run(source, new DreamineCommandSourceGenerator());

        Assert.Equal(2, result.GeneratedSources.Length);
        Assert.DoesNotContain(result.Diagnostics, d => d.Id is "DMCMD004" or "DMCMD006");
    }

    [Fact]
    public async Task Generated_task_command_blocks_reentry_and_raises_can_execute_changes()
    {
        const string source = """
            using System.Threading.Tasks;
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class AsyncViewModel
            {
                public bool AllowExecution { get; set; } = true;
                public int ExecutionCount { get; private set; }
                public TaskCompletionSource<bool> Gate { get; } =
                    new(TaskCreationOptions.RunContinuationsAsynchronously);

                private bool CanRun() => AllowExecution;

                [DreamineCommand(CanExecute = nameof(CanRun))]
                private async Task RunAsync()
                {
                    ExecutionCount++;
                    await Gate.Task.ConfigureAwait(false);
                }
            }
            """;

        var assembly = CompileGeneratedAssembly(source);
        var viewModelType = GetRequiredType(assembly, "Sample.AsyncViewModel");
        var viewModel = Activator.CreateInstance(viewModelType)!;
        var command = Assert.IsAssignableFrom<ICommand>(
            GetRequiredProperty(viewModelType, "RunAsyncCommand").GetValue(viewModel));
        var gate = Assert.IsType<TaskCompletionSource<bool>>(
            GetRequiredProperty(viewModelType, "Gate").GetValue(viewModel));
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var canExecuteChangeCount = 0;
        command.CanExecuteChanged += (_, _) =>
        {
            if (Interlocked.Increment(ref canExecuteChangeCount) == 2)
            {
                completed.TrySetResult(true);
            }
        };

        Assert.True(command.CanExecute(null));
        command.Execute(null);

        Assert.False(command.CanExecute(null));
        command.Execute(null);
        Assert.Equal(1, GetRequiredProperty(viewModelType, "ExecutionCount").GetValue(viewModel));

        gate.SetResult(true);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(command.CanExecute(null));
        Assert.Equal(1, GetRequiredProperty(viewModelType, "ExecutionCount").GetValue(viewModel));
        GetRequiredProperty(viewModelType, "AllowExecution").SetValue(viewModel, false);
        GetRequiredMethod(viewModelType, "NotifyRunAsyncCommandCanExecuteChanged").Invoke(viewModel, null);
        Assert.False(command.CanExecute(null));
        Assert.Equal(3, Volatile.Read(ref canExecuteChangeCount));
    }

    [Fact]
    public async Task Generated_task_command_exposes_failures_and_isolates_throwing_subscribers()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Dreamine.MVVM.Attributes;
            namespace Sample;
            public partial class AsyncViewModel
            {
                public int InvocationCount { get; private set; }

                [DreamineCommand]
                private Task FailAsync()
                {
                    InvocationCount++;
                    return Task.FromException(new InvalidOperationException($"boom-{InvocationCount}"));
                }
            }
            """;

        var assembly = CompileGeneratedAssembly(source);
        var viewModelType = GetRequiredType(assembly, "Sample.AsyncViewModel");
        var viewModel = Activator.CreateInstance(viewModelType)!;
        var command = Assert.IsAssignableFrom<ICommand>(
            GetRequiredProperty(viewModelType, "FailAsyncCommand").GetValue(viewModel));
        var executionFailed = GetRequiredEvent(viewModelType, "FailAsyncCommandExecutionFailed");
        var observedFailure = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<Exception> throwingSubscriber = (_, _) => throw new ApplicationException("subscriber failed");
        EventHandler<Exception> observingSubscriber = (_, exception) => observedFailure.TrySetResult(exception);
        executionFailed.AddEventHandler(viewModel, throwingSubscriber);
        executionFailed.AddEventHandler(viewModel, observingSubscriber);

        command.Execute(null);

        var firstFailure = await observedFailure.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("boom-1", firstFailure.Message);
        Assert.Same(
            firstFailure,
            GetRequiredProperty(viewModelType, "FailAsyncCommandLastException").GetValue(viewModel));

        executionFailed.RemoveEventHandler(viewModel, throwingSubscriber);
        executionFailed.RemoveEventHandler(viewModel, observingSubscriber);
        command.Execute(null);

        await WaitUntilAsync(() =>
            GetRequiredProperty(viewModelType, "FailAsyncCommandLastException").GetValue(viewModel) is Exception exception &&
            exception.Message == "boom-2");
        Assert.Equal(2, GetRequiredProperty(viewModelType, "InvocationCount").GetValue(viewModel));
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

    private static GeneratorRunResult Run(string source, IIncrementalGenerator generator) =>
        RunWithCompilation(source, generator).Result;

    private static (GeneratorRunResult Result, Compilation OutputCompilation) RunWithCompilation(
        string source,
        IIncrementalGenerator generator)
    {
        var compilation = CSharpCompilation.Create(
            "GeneratorTests_" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source)],
            GetReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);
        return (Assert.Single(driver.GetRunResult().Results), outputCompilation);
    }

    private static Assembly CompileGeneratedAssembly(string source)
    {
        var (result, outputCompilation) = RunWithCompilation(source, new DreamineCommandSourceGenerator());
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        AssertNoCompilationErrors(outputCompilation);

        using var stream = new MemoryStream();
        var emitResult = outputCompilation.Emit(stream);
        Assert.True(
            emitResult.Success,
            string.Join(Environment.NewLine, emitResult.Diagnostics.Select(diagnostic => diagnostic.ToString())));
        return Assembly.Load(stream.ToArray());
    }

    private static void AssertNoCompilationErrors(Compilation compilation)
    {
        var errors = compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        Assert.True(
            errors.Length == 0,
            string.Join(Environment.NewLine, errors.Select(diagnostic => diagnostic.ToString())));
    }

    private static Type GetRequiredType(Assembly assembly, string typeName)
    {
        var type = assembly.GetType(typeName);
        Assert.NotNull(type);
        return type!;
    }

    private static PropertyInfo GetRequiredProperty(Type type, string propertyName)
    {
        var property = type.GetProperty(propertyName);
        Assert.NotNull(property);
        return property!;
    }

    private static MethodInfo GetRequiredMethod(Type type, string methodName)
    {
        var method = type.GetMethod(methodName);
        Assert.NotNull(method);
        return method!;
    }

    private static EventInfo GetRequiredEvent(Type type, string eventName)
    {
        var eventInfo = type.GetEvent(eventName);
        Assert.NotNull(eventInfo);
        return eventInfo!;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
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
