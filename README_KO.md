<!--!
\file README_KO.md
\brief Dreamine.MVVM.Generators - Dreamine MVVM용 Roslyn 소스 제너레이터
\details 현재 코드 기준의 패키지 목적, 설치 방법, 아키텍처 역할, 지원 Generator, 제약 사항, 사용 예제를 설명합니다.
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
[![Docs](https://img.shields.io/badge/Docs-dreamine.kr-38BDF8)](https://dreamine.kr/libraries)
[![Guide](https://img.shields.io/badge/Guide-dreamine.kr-38BDF8)](https://dreamine.kr/guide)
[![Playground](https://img.shields.io/badge/Playground-dreamine.kr-7C3AED)](https://dreamine.kr/playground)
[![Book](https://img.shields.io/badge/%EB%8F%84%EC%84%9C-%EB%AC%B4%EB%84%88%EC%A7%80%EC%A7%80_%EC%95%8A%EB%8A%94_%EA%B5%AC%EC%A1%B0%EB%A5%BC_%EB%A7%8C%EB%93%9C%EB%8A%94_%EB%B2%95-black)](https://bookk.co.kr/bookStore/69c0f1b41461ec1ae849a0f6)

**Dreamine.MVVM.Generators**는 Dreamine MVVM 생태계에서 사용하는 **Roslyn 증분 소스 제너레이터 패키지**입니다.

이 패키지는 Attribute로 선언한 의도를 기반으로 MVVM 보일러플레이트 코드를 **컴파일 타임에 생성**합니다.

현재 기준으로 다루는 주요 Attribute는 다음과 같습니다.

- `DreamineProperty`
- `DreamineEntry`
- `DreamineModel`
- `DreamineEvent`
- `DreamineCommand`

이 패키지의 목표는 반복 코드를 줄이되, 생성 규칙과 제약을 명시적으로 유지하는 것입니다.

[➡️ English Documentation](./README.md)

---

## 1.1.0 설치 및 빠른 시작

이 브랜치의 대상은 netstandard2.0입니다. 분석기는 SDK 8·9·10 컴파일러가 로드합니다. 플레이어 플러그인에는 넣지 마세요.

패키지 원본에서 아래 버전이 제공되는지 먼저 확인하세요. 공개 전에는 해당 버전을 포함한 로컬 피드를 사용합니다. 공개 버전은 상단 NuGet 배지에서 확인할 수 있습니다.

```sh
dotnet add package Dreamine.MVVM.Generators --version 1.1.0
dotnet add package Dreamine.MVVM.Attributes --version 1.0.7
dotnet add package Dreamine.MVVM.ViewModels --version 1.1.0
```

### 예제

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

### 업그레이드와 변경 사항

분석기는 SDK 컴파일러에서 실행합니다. 부분 타입의 접근성을 보존하고 중첩 선언의 생성 파일 이름을 구분합니다. Unity에 가져올 DLL은 SDK 프로젝트에서 미리 빌드합니다.

기존 공개 멤버를 제거하지 않았습니다. 이전 버전에서 올릴 때 아래 사항을 확인하세요.

### 문제 해결

CS9057이 발생하면 선택된 분석기와 컴파일러 버전을 확인하고 업그레이드 후 다시 빌드하세요. 아래 예제는 Attributes 1.0.7과 ViewModels 1.1.0을 사용합니다. 분석기는 사용하는 프로젝트에서만 참조합니다.

## 이 패키지가 하는 일

MVVM 프로젝트에서는 반복적으로 다음 코드가 필요합니다.

- backing field → property 노출
- method → `ICommand` 프로퍼티 생성
- model / event 참조 노출
- 앱 엔트리 부트스트랩 코드 생성
- 선언형 command forwarding 코드 생성

Dreamine.MVVM.Generators는 이 반복 코드를 **생성 계층**으로 이동시켜 ViewModel 및 App 코드 양을 줄입니다.

---

## 주요 특징

- Roslyn **Incremental Source Generator** 기반
- Analyzer 패키지 형태로 배포 가능
- Dreamine Attribute를 기준으로 코드 생성
- 엔트리 부트스트랩 코드 생성 지원
- 필드 기반 Auto Wiring 지원
- DreamineCommand 기반 직접 실행/forwarding command 생성 지원
- `analyzers/dotnet/cs` 경로로 패키징 가능
- `buildTransitive` 기반 자동 analyzer 등록 지원

---

## 요구 사항

- **대상 프레임워크**: `netstandard2.0`
- 일반적으로 함께 사용되는 패키지:
  - `Dreamine.MVVM.Attributes`
  - `Dreamine.MVVM.Core`
  - WPF / .NET MVVM 애플리케이션

---

## 설치

### 방법 A) NuGet

```bash
dotnet add package Dreamine.MVVM.Generators
```

### 방법 B) PackageReference

```xml
<ItemGroup>
  <PackageReference Include="Dreamine.MVVM.Generators" Version="1.1.0" />
</ItemGroup>
```

이 패키지는 Analyzer 패키지 형태로 사용되며, `buildTransitive`를 통해 소비 프로젝트에 자동 등록되는 구조를 권장합니다.

---

## 프로젝트 구조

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

## 아키텍처 역할

이 패키지는 Dreamine MVVM 스택의 **생성 계층**에 속합니다.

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

책임 분리는 다음과 같습니다.

- **Attributes**: 의도 선언
- **Generators**: 코드 생성
- **Core**: 런타임 동작 수행

---

## 지원 Generator

### 1) DreamineEntryGenerator

`[DreamineEntry]`가 적용된 타입을 기준으로 애플리케이션 부트스트랩 코드를 생성합니다.

#### 현재 역할

- 앱 시작 시 초기화 코드 생성
- `DMContainer.AutoRegisterAll(...)`
- `ViewModelLocator.RegisterAll(...)`
- `FrameworkElement.Loaded` 이벤트 기반 View ↔ ViewModel 자동 연결
- `RegisterBefore`, `RegisterAfter`, `ShowMainWindow` partial hook 생성

#### 현재 제약

- 대상 타입은 **partial** 이어야 함
- 대상 타입은 `System.Windows.Application`을 상속해야 함
- 유효한 엔트리 타입은 하나만 허용하는 방향을 전제로 함

#### 예시

```csharp
using Dreamine.MVVM.Attributes;

[DreamineEntry]
public partial class App : Application
{
}
```

---

### 2) DreamineAutoWiringGenerator

`[DreamineProperty]`, `[DreamineModel]`, `[DreamineEvent]`가 적용된 **필드**를 기준으로 보조 프로퍼티를 생성합니다.

#### 현재 역할

- `_title` → `Title`
- `_model` → `Model`
- `_event` → `Event`

#### 현재 기준

- **필드 기반 생성만 처리**
- 속성(Property) 선언 자체를 다시 생성 대상으로 보지 않음
- partial class에 보조 프로퍼티를 추가 생성
- 기존 멤버와 이름 충돌 시 생성 생략

#### 예시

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

#### 생성 의도

- `Title` → field-backed property
- `Model` → model access property
- `Event` → event access property

#### 주의 사항

- `[DreamineProperty]` 생성 코드는 `SetProperty(ref field, value)` 사용을 전제로 함  
  즉 대상 타입에 `SetProperty`가 존재해야 함
- `[DreamineModel]`, `[DreamineEvent]`는 현재 생성 정책상 **readonly 필드 사용을 권장하지 않음**
- `DreamineModel`은 `new T()` 초기화 경로를 사용함
- `DreamineEvent`는 객체를 만든 스코프를 사용하고, 스코프 밖에서는 `DMContainer.Resolve<T>()`를 사용함. 스코프가 없는 Core 버전에서는 항상 `DMContainer`를 사용함
- 생성 코드에서 더 이상 `ViewModelBase` 상속을 강제하지 않음

---

### 3) DreamineCommandSourceGenerator

`[DreamineCommand]`가 적용된 메서드를 기준으로 `ICommand` 프로퍼티를 생성합니다.

#### 현재 역할

- `{MethodName}Command` 프로퍼티 생성
- 필요 시 `CommandName` override 지원
- `TargetMethod`가 없으면 주석이 붙은 메서드를 직접 실행
- forwarding이 필요한 경우 `TargetMethod` 호출 코드 생성
- forwarding 결과값이 있으면 `BindTo` 프로퍼티에 대입
- `TargetMethod`가 지정되고 메서드 본문이 없을 때 forwarding body 생성
- 외부 `RelayCommand` 타입에 직접 의존하지 않도록 생성 파일 내부에 전용 `ICommand` 구현을 포함하는 방향 사용

#### 예시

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

#### 현재 제약

- containing type은 **partial** 이어야 함
- 대상 메서드는 **parameterless void** 여야 함
- 본문 없는 forwarding 메서드는 **partial** 이어야 함
- 생성될 command property 이름이 기존 멤버와 충돌하면 생성하지 않음

---

## 빠른 시작

### 1) 필요한 패키지 추가

```xml
<ItemGroup>
  <PackageReference Include="Dreamine.MVVM.Attributes" Version="1.0.7" />
  <PackageReference Include="Dreamine.MVVM.Core" Version="1.1.0" />
  <PackageReference Include="Dreamine.MVVM.Generators" Version="1.1.0" PrivateAssets="all" OutputItemType="Analyzer" />
</ItemGroup>
```

### 2) Attribute 선언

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

### 3) 빌드

빌드 시 partial source가 생성됩니다.

생성 예:

- `Title` property
- `SaveCommand`
- `LoadReadmeCommand`
- forwarding method body

---

## 현재 코드 기준 중요 메모

### 1) 생성기는 완전 독립형 런타임 프레임워크가 아니다

생성 코드가 참조하는 런타임 개념은 여전히 존재합니다.

예:

- `DMContainer`
- `ViewModelLocator`
- `SetProperty`

즉 이 패키지는 Dreamine MVVM 스택 안에서 사용하는 것을 전제로 합니다.

### 2) Attribute별 사용 범위가 동일하지 않다

현재 기준으로:

- `DreamineEntry` → App / bootstrap 계층
- `DreamineProperty` → `SetProperty` 가능한 ViewModel 계층
- `DreamineModel`, `DreamineEvent` → field access 생성
- `DreamineCommand` → method 기반 command 생성

### 3) 생성 규칙은 점진적으로 엄격해지는 방향이다

현재 Generator 구현은 단순 자동 생성보다 다음을 더 중시합니다.

- partial 타입 검증
- 메서드 시그니처 검증
- 이름 충돌 방지
- 잘못된 사용에 대한 Diagnostic 추가

---

## Packaging Notes

현재 프로젝트는 Analyzer 패키지 방향으로 구성하는 것을 전제로 합니다.

일반적인 구성 포인트:

- `PackageType=Analyzer`
- `OutputItemType=Analyzer`
- `IncludeBuildOutput=false`
- generator DLL을 `analyzers/dotnet/cs`에 패킹
- `buildTransitive`를 통한 자동 등록

---

## 비교

| 패키지 | 역할 | 런타임 로직 | 컴파일 타임 생성 |
|---|---|---:|---:|
| Dreamine.MVVM.Attributes | 선언 계층 | No | No |
| Dreamine.MVVM.Generators | 생성 계층 | No | Yes |
| Dreamine.MVVM.Core | 런타임 계층 | Yes | No |

이 분리는 시스템을 레이어 단위로 유지하기 위한 구조입니다.

---

## 권장 조합

이 패키지는 보통 아래와 함께 사용합니다.

```text
Dreamine.MVVM.Attributes
Dreamine.MVVM.Core
Dreamine WPF / UI / App packages
```

---

## 라이선스

MIT License
