<!--!
\file README.md
\brief Dreamine.MVVM.Generators - Roslyn source generators for Dreamine MVVM
\details Describes the package purpose, installation, architecture role, supported generators, constraints, and usage examples based on the current codebase.
\author Dreamine
\date 2026-04-20
\version 1.1.0
-->

# Dreamine.MVVM.Generators

[![CI](https://github.com/CodeMaru-Dreamine/Dreamine.MVVM.Generators/actions/workflows/ci.yml/badge.svg)](https://github.com/CodeMaru-Dreamine/Dreamine.MVVM.Generators/actions/workflows/ci.yml)
[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=CodeMaru-Dreamine_Dreamine.MVVM.Generators&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=CodeMaru-Dreamine_Dreamine.MVVM.Generators)
[![Security Rating](https://sonarcloud.io/api/project_badges/measure?project=CodeMaru-Dreamine_Dreamine.MVVM.Generators&metric=security_rating)](https://sonarcloud.io/summary/new_code?id=CodeMaru-Dreamine_Dreamine.MVVM.Generators)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=CodeMaru-Dreamine_Dreamine.MVVM.Generators&metric=coverage)](https://sonarcloud.io/summary/new_code?id=CodeMaru-Dreamine_Dreamine.MVVM.Generators)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![.NET Standard](https://img.shields.io/badge/.NET%20Standard-2.0-512BD4)
![Roslyn](https://img.shields.io/badge/Roslyn-Incremental%20Generators-512BD4)
[![NuGet](https://img.shields.io/nuget/v/Dreamine.MVVM.Generators.svg)](https://www.nuget.org/packages/Dreamine.MVVM.Generators)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Dreamine.MVVM.Generators.svg)](https://www.nuget.org/packages/Dreamine.MVVM.Generators)
[![Docs](https://img.shields.io/badge/Docs-dreamine.kr-38BDF8)](https://dreamine.kr/libraries?lang=en)
[![Guide](https://img.shields.io/badge/Guide-dreamine.kr-38BDF8)](https://dreamine.kr/guide?lang=en)
[![Playground](https://img.shields.io/badge/Playground-dreamine.kr-7C3AED)](https://dreamine.kr/playground?lang=en)
[![Book](https://img.shields.io/badge/Book-MVVM%20Architecture-black)](https://bookk.co.kr/bookStore/69c0f1b41461ec1ae849a0f6)

**Dreamine.MVVM.Generators** is a **Roslyn incremental source generator package** used by the Dreamine MVVM ecosystem.

This package generates MVVM boilerplate code at **compile time** based on declarative attributes.

The main attributes currently handled are:

- `DreamineProperty`
- `DreamineEntry`
- `DreamineModel`
- `DreamineEvent`
- `DreamineCommand`

The goal of this package is to reduce repetitive code while keeping generation rules and constraints explicit.

[➡️ 한국어 문서 보기](./README_KO.md)

---

## Install 1.1.0 and try it

This branch targets netstandard2.0. The analyzer is loaded by the compiler in SDK 8, 9 or 10. Keep it out of player plug-ins.

Check that your configured source contains the version below. Before publication, use a local feed containing the build. The NuGet badge links to the published versions.

```sh
dotnet add package Dreamine.MVVM.Generators --version 1.1.0
dotnet add package Dreamine.MVVM.Attributes --version 1.0.7
dotnet add package Dreamine.MVVM.ViewModels --version 1.1.0
```

### Example

```csharp
using Dreamine.MVVM.Attributes;
using Dreamine.MVVM.ViewModels;

internal partial class OrderModel : ViewModelBase
{
    [DreamineProperty] private int _quantity;
}
```

```mermaid
flowchart LR
    Application --> Attributes
    Compiler --> Generators
    Application --> ViewModels
```

### Upgrade and release notes

The analyzer runs in the SDK compiler. It preserves partial type accessibility and gives nested declarations distinct hint names. Use a normal SDK project to produce assemblies for a Unity import.

No public member was removed. Check the following when migrating.

### Troubleshooting

For CS9057, check the resolved analyzer and the compiler version. Rebuild after upgrading. Include Attributes 1.0.7 and ViewModels 1.1.0 for this example. Keep the analyzer private to the consuming project.

## What this package does

MVVM projects repeatedly need the following patterns:

- backing field → property exposure
- method → `ICommand` property generation
- model / event reference exposure
- application entry bootstrap generation
- declarative command forwarding generation

Dreamine.MVVM.Generators moves those repetitive patterns into the **generation layer** so ViewModel and App code can stay smaller.

---

## Key Features

- Built on Roslyn **Incremental Source Generators**
- Can be packaged as an analyzer package
- Generates code from Dreamine attributes
- Supports entry bootstrap generation
- Supports field-based auto wiring
- Supports DreamineCommand-based direct and forwarding command generation
- Can be packed into `analyzers/dotnet/cs`
- Supports automatic analyzer registration through `buildTransitive`

---

## Requirements

- **Target Framework**: `netstandard2.0`
- Usually used together with:
  - `Dreamine.MVVM.Attributes`
  - `Dreamine.MVVM.Core`
  - WPF / .NET MVVM applications

---

## Installation

### Option A) NuGet

```bash
dotnet add package Dreamine.MVVM.Generators
```

### Option B) PackageReference

```xml
<ItemGroup>
  <PackageReference Include="Dreamine.MVVM.Generators" Version="1.1.0" />
</ItemGroup>
```

This package is intended to be used as an analyzer package, and `buildTransitive` is the recommended way to register it automatically in consuming projects.

---

## Project Structure

```text
Dreamine.MVVM.Generators
├── DreamineAutoWiringGenerator.cs
├── DreamineCommandSourceGenerator.cs
├── DreamineEntryGenerator.cs
├── AnalyzerReleases.Shipped.md
├── AnalyzerReleases.Unshipped.md
├── buildTransitive/
│   └── Dreamine.MVVM.Generators.targets
└── Dreamine.MVVM.Generators.csproj
```

---

## Architecture Role

This package belongs to the **generation layer** of the Dreamine MVVM stack.

```text
ViewModel / App Source Code
        │
        ├─ Dreamine.MVVM.Attributes
        │     (markers / metadata)
        │
        ├─ Dreamine.MVVM.Generators
        │     (compile-time code generation)
        │
        └─ Dreamine.MVVM.Core
              (runtime MVVM infrastructure)
```

The responsibility split is:

- **Attributes**: declare intent
- **Generators**: emit source code
- **Core**: executes runtime behavior

---

## Supported Generators

### 1) DreamineEntryGenerator

Generates application bootstrap code for types marked with `[DreamineEntry]`.

#### Current responsibilities

- Generates application startup initialization code
- Calls `DMContainer.AutoRegisterAll(...)`
- Calls `ViewModelLocator.RegisterAll(...)`
- Hooks `FrameworkElement.Loaded` to attach View ↔ ViewModel automatically
- Generates `RegisterBefore`, `RegisterAfter`, and `ShowMainWindow` partial hooks

#### Current constraints

- The target type must be **partial**
- The target type must inherit `System.Windows.Application`
- The design assumes only one valid entry type

#### Example

```csharp
using Dreamine.MVVM.Attributes;

[DreamineEntry]
public partial class App : Application
{
}
```

---

### 2) DreamineAutoWiringGenerator

Generates helper properties from **fields** marked with `[DreamineProperty]`, `[DreamineModel]`, and `[DreamineEvent]`.

#### Current responsibilities

- `_title` → `Title`
- `_model` → `Model`
- `_event` → `Event`

#### Current behavior

- Handles **field-based generation only**
- Does not regenerate from property declarations
- Adds helper properties to a partial class
- Skips generation when a member name conflict already exists

#### Example

```csharp
using Dreamine.MVVM.Attributes;

public partial class MainViewModel
{
    [DreamineProperty]
    private string _title;

    [DreamineModel]
    private MainModel _model;

    [DreamineEvent]
    private MainEvent _event;
}
```

#### Generated intent

- `Title` → field-backed property
- `Model` → model access property
- `Event` → event access property

#### Notes

- `[DreamineProperty]` generation assumes `SetProperty(ref field, value)` is available  
  so the target type must provide `SetProperty`
- `[DreamineModel]` and `[DreamineEvent]` currently **should not be used on readonly fields**
- `DreamineModel` uses a `new T()` initialization path
- `DreamineEvent` uses the scope that created the object, or `DMContainer.Resolve<T>()` outside a scope. Versions of Core without scopes always use `DMContainer`
- Generated code no longer forces inheritance from `ViewModelBase`

---

### 3) DreamineCommandSourceGenerator

Generates `ICommand` properties from methods marked with `[DreamineCommand]`.

#### Current responsibilities

- Generates a `{MethodName}Command` property
- Supports `CommandName` override when provided
- Directly wraps the annotated method when `TargetMethod` is not specified
- Generates `TargetMethod` invocation code when forwarding is requested
- Assigns the result to the `BindTo` property when forwarding with a return value
- Generates a forwarding body when the method has no implementation body and `TargetMethod` is specified
- Avoids direct dependency on an external `RelayCommand` type by emitting an internal generated `ICommand` wrapper

#### Example

```csharp
using Dreamine.MVVM.Attributes;

public partial class MainViewModel
{
    [DreamineCommand]
    private void Save()
    {
    }

    [DreamineCommand("Event.ReadmeClick", BindTo = "Readme")]
    partial void LoadReadme();
}
```

#### Current constraints

- The containing type must be **partial**
- The target method must be **parameterless void**
- Forwarding methods without a body must be **partial**
- Generation is skipped when the command property name conflicts with an existing member

---

## Quick Start

### 1) Add the required packages

```xml
<ItemGroup>
  <PackageReference Include="Dreamine.MVVM.Attributes" Version="1.0.7" />
  <PackageReference Include="Dreamine.MVVM.Core" Version="1.1.0" />
  <PackageReference Include="Dreamine.MVVM.Generators" Version="1.1.0" PrivateAssets="all" OutputItemType="Analyzer" />
</ItemGroup>
```

### 2) Declare attributes

```csharp
using Dreamine.MVVM.Attributes;

public partial class MainViewModel
{
    [DreamineProperty]
    private string _title;

    [DreamineCommand]
    private void Save()
    {
    }

    [DreamineCommand("Event.ReadmeClick", BindTo = "Readme")]
    partial void LoadReadme();
}
```

### 3) Build

During build, partial source files are generated.

Typical outputs include:

- `Title` property
- `SaveCommand`
- `LoadReadmeCommand`
- forwarding method body

---

## Important Notes Based on the Current Code

### 1) The generator package is not a standalone runtime framework

Generated code still assumes some Dreamine runtime concepts exist.

Examples:

- `DMContainer`
- `ViewModelLocator`
- `SetProperty`

This package is intended to be used inside the Dreamine MVVM stack.

### 2) Not all attributes have the same usage scope

Under the current implementation:

- `DreamineEntry` → App / bootstrap layer
- `DreamineProperty` → ViewModel layer with `SetProperty`
- `DreamineModel`, `DreamineEvent` → field access generation
- `DreamineCommand` → method-based command generation

### 3) The generation rules are intentionally becoming stricter

The current generator implementations prioritize:

- partial type validation
- method signature validation
- name conflict prevention
- diagnostics for invalid usage

---

## Packaging Notes

The current project assumes analyzer-style packaging.

Typical configuration points are:

- `PackageType=Analyzer`
- `OutputItemType=Analyzer`
- `IncludeBuildOutput=false`
- package the generator DLL into `analyzers/dotnet/cs`
- use `buildTransitive` for automatic registration

---

## Comparison

| Package | Role | Runtime Logic | Compile-Time Generation |
|---|---|---:|---:|
| Dreamine.MVVM.Attributes | declaration layer | No | No |
| Dreamine.MVVM.Generators | generation layer | No | Yes |
| Dreamine.MVVM.Core | runtime layer | Yes | No |

This separation keeps the system layered by responsibility.

---

## Recommended Pairing

This package is usually used together with:

```text
Dreamine.MVVM.Attributes
Dreamine.MVVM.Core
Dreamine WPF / UI / App packages
```

---

## License

MIT License
