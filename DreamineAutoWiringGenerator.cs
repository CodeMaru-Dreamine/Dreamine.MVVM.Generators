using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Dreamine.MVVM.Generators
{
    /// <summary>
    /// <c>DreamineModelAttribute</c>, <c>DreamineEventAttribute</c>,
    /// <c>DreaminePropertyAttribute</c>가 적용된 필드를 기반으로
    /// 보조 프로퍼티 코드를 생성하는 증분 생성기입니다.
    /// </summary>
    [Generator]
    public sealed class DreamineAutoWiringGenerator : IIncrementalGenerator
    {
        private const string ModelAttributeMetadataName = "Dreamine.MVVM.Attributes.DreamineModelAttribute";
        private const string EventAttributeMetadataName = "Dreamine.MVVM.Attributes.DreamineEventAttribute";
        private const string PropertyAttributeMetadataName = "Dreamine.MVVM.Attributes.DreaminePropertyAttribute";

        /// <summary>
        /// 객체가 속한 스코프에서 서비스를 해결하는 Core 타입의 메타데이터 이름입니다.
        /// </summary>
        private const string ObjectServicesMetadataName = "Dreamine.MVVM.Core.DependencyInjection.DreamineObjectServices";

        /// <summary>
        /// 증분 생성기 파이프라인을 초기화합니다.
        /// </summary>
        /// <param name="context">생성기 초기화 컨텍스트입니다.</param>
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var units = context.SyntaxProvider.CreateSyntaxProvider(
                    static (node, _) => IsCandidateSyntax(node),
                    static (syntax, token) => CreateOutput(syntax, token))
                .Where(static unit => unit.HasValue)
                .Select(static (unit, _) => unit!.Value);
            GeneratedUnit.Register(context, units);
        }

        /// <summary>
        /// 후보가 될 수 있는 구문인지 확인합니다.
        /// </summary>
        /// <param name="node">검사할 구문 노드입니다.</param>
        /// <returns>후보 구문이면 <see langword="true"/>이고, 아니면 <see langword="false"/>입니다.</returns>
        private static bool IsCandidateSyntax(SyntaxNode node)
        {
            if (node is not VariableDeclaratorSyntax variable)
            {
                return false;
            }

            if (variable.Parent is not VariableDeclarationSyntax variableDeclaration)
            {
                return false;
            }

            if (variableDeclaration.Parent is not FieldDeclarationSyntax fieldDeclaration)
            {
                return false;
            }

            return fieldDeclaration.AttributeLists.Count > 0;
        }

        private static DiagnosticDescriptor Rule(string id, string title, string message, DiagnosticSeverity severity = DiagnosticSeverity.Error) =>
            new DiagnosticDescriptor(id, title, message, "Dreamine.MVVM.Generators", severity, isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor PartialRequired = Rule("DMW001", "Partial declaration required",
            "Field '{0}' must be declared in a non-file-local partial class or struct");
        private static readonly DiagnosticDescriptor UnsupportedField = Rule("DMW002", "Unsupported field",
            "Field '{0}' must be an instance field compatible with the generated accessor");
        private static readonly DiagnosticDescriptor InvalidName = Rule("DMW003", "Invalid property name",
            "Field '{0}' must specify a valid property identifier");
        private static readonly DiagnosticDescriptor NameConflict = Rule("DMW004", "Property name conflict",
            "The property name derived from '{0}' conflicts with an existing or generated member");
        private static readonly DiagnosticDescriptor Ambiguous = Rule("DMW005", "Conflicting field attributes",
            "Field '{0}' must declare exactly one Dreamine property, model or event attribute");
        private static readonly DiagnosticDescriptor Nested = Rule("DMW006", "Nested fields are not generated",
            "Move '{0}' into a top-level partial type or declare its property explicitly", DiagnosticSeverity.Warning);

        private static GeneratedUnit? CreateOutput(GeneratorSyntaxContext context, System.Threading.CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var syntax = (VariableDeclaratorSyntax)context.Node;
            if (context.SemanticModel.GetDeclaredSymbol(syntax, token) is not IFieldSymbol field)
            {
                return null;
            }

            var compilation = context.SemanticModel.Compilation;
            var symbols = new AttributeSymbolSet(
                compilation.GetTypeByMetadataName(ModelAttributeMetadataName),
                compilation.GetTypeByMetadataName(EventAttributeMetadataName),
                compilation.GetTypeByMetadataName(PropertyAttributeMetadataName));
            var kind = GetCandidateKind(field, symbols, out var attribute);
            if (kind is null || attribute is null)
            {
                return null;
            }

            var name = ResolveGeneratedPropertyName(field.Name, GetConfiguredPropertyName(attribute));
            var issue = Validate(field, kind.Value, name, symbols, compilation, token);
            if (issue is not null)
            {
                return new GeneratedUnit(Diagnostic.Create(issue, syntax.Identifier.GetLocation(), field.Name));
            }

            // 이전 버전의 Core에는 이 타입이 없으므로 기존 코드를 생성합니다. 구조체는 스코프를 기억할 수 없습니다.
            bool usesScope = field.ContainingType.IsReferenceType &&
                compilation.GetTypeByMetadataName(ObjectServicesMetadataName) is not null;
            var candidate = new AutoWiringCandidate(field, field.ContainingType, kind.Value, name!, usesScope);
            return new GeneratedUnit(BuildFileName(candidate), BuildSource(candidate));
        }

        private static DiagnosticDescriptor? Validate(IFieldSymbol field, CandidateKind kind, string? name,
            AttributeSymbolSet symbols, Compilation compilation, System.Threading.CancellationToken token)
        {
            var type = field.ContainingType;
            if (type.ContainingType is not null) return Nested;
            if (!GeneratorShape.IsPartial(type, token) || type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
                return PartialRequired;
            if (field.IsStatic || field.IsConst || field.IsFixedSizeBuffer ||
                (kind == CandidateKind.Property && (field.IsReadOnly || field.Type.IsRefLikeType || field.IsVolatile)))
                return UnsupportedField;
            if (name is null || !GeneratorShape.Identifier(name)) return InvalidName;
            if (field.GetAttributes().Count(a => symbols.Matches(a.AttributeClass)) != 1) return Ambiguous;
            if (type.Name == name || type.GetMembers(name).Length != 0 ||
                IsGeneratedElsewhere(type, field, name, symbols, compilation, token))
                return NameConflict;
            return null;
        }

        private static bool IsGeneratedElsewhere(INamedTypeSymbol type, IFieldSymbol field, string name,
            AttributeSymbolSet symbols, Compilation compilation, System.Threading.CancellationToken token)
        {
            var command = compilation.GetTypeByMetadataName("Dreamine.MVVM.Attributes.DreamineCommandAttribute");
            foreach (var member in type.GetMembers())
            {
                token.ThrowIfCancellationRequested();
                if (member is IFieldSymbol other && !SymbolEqualityComparer.Default.Equals(other, field) &&
                    GetCandidateKind(other, symbols, out var attribute) != null && attribute != null &&
                    ResolveGeneratedPropertyName(other.Name, GetConfiguredPropertyName(attribute)) == name)
                    return true;
                if (member is IMethodSymbol method && command != null &&
                    DreamineCommandSourceGenerator.Claims(method, command, name))
                    return true;
            }
            return false;
        }


        /// <summary>
        /// 필드에 적용된 Attribute 종류를 판별합니다.
        /// </summary>
        /// <param name="fieldSymbol">검사할 필드 심볼입니다.</param>
        /// <param name="attributeSymbols">비교할 Attribute 심볼 집합입니다.</param>
        /// <param name="matchedAttribute">일치한 Attribute 데이터입니다.</param>
        /// <returns>일치한 종류가 있으면 해당 <see cref="CandidateKind"/>를 반환하고, 아니면 <see langword="null"/>을 반환합니다.</returns>
        private static CandidateKind? GetCandidateKind(
            IFieldSymbol fieldSymbol,
            AttributeSymbolSet attributeSymbols,
            out AttributeData? matchedAttribute)
        {
            foreach (AttributeData attribute in fieldSymbol.GetAttributes())
            {
                INamedTypeSymbol? attributeClass = attribute.AttributeClass;
                if (attributeClass is null)
                {
                    continue;
                }

                if (SymbolEqualityComparer.Default.Equals(attributeClass, attributeSymbols.ModelAttribute))
                {
                    matchedAttribute = attribute;
                    return CandidateKind.Model;
                }

                if (SymbolEqualityComparer.Default.Equals(attributeClass, attributeSymbols.EventAttribute))
                {
                    matchedAttribute = attribute;
                    return CandidateKind.Event;
                }

                if (SymbolEqualityComparer.Default.Equals(attributeClass, attributeSymbols.PropertyAttribute))
                {
                    matchedAttribute = attribute;
                    return CandidateKind.Property;
                }
            }

            matchedAttribute = null;
            return null;
        }

        /// <summary>
        /// Attribute에 지정된 명시적 프로퍼티 이름을 가져옵니다.
        /// </summary>
        /// <param name="attribute">검사할 Attribute 데이터입니다.</param>
        /// <returns>설정된 이름이 있으면 반환하고, 없으면 <see langword="null"/>을 반환합니다.</returns>
        private static string? GetConfiguredPropertyName(AttributeData attribute)
        {
            foreach (KeyValuePair<string, TypedConstant> namedArgument in attribute.NamedArguments)
            {
                if (namedArgument.Key == "PropertyName" &&
                    namedArgument.Value.Value is string namedValue &&
                    !string.IsNullOrWhiteSpace(namedValue))
                {
                    return namedValue;
                }
            }

            if (attribute.ConstructorArguments.Length > 0 &&
                attribute.ConstructorArguments[0].Value is string ctorValue &&
                !string.IsNullOrWhiteSpace(ctorValue))
            {
                return ctorValue;
            }

            return null;
        }

        /// <summary>
        /// 생성할 프로퍼티 이름을 결정합니다.
        /// </summary>
        /// <param name="fieldName">원본 필드 이름입니다.</param>
        /// <param name="configuredPropertyName">명시적으로 지정된 프로퍼티 이름입니다.</param>
        /// <returns>유효한 프로퍼티 이름이면 반환하고, 아니면 <see langword="null"/>을 반환합니다.</returns>
        private static string? ResolveGeneratedPropertyName(string fieldName, string? configuredPropertyName)
        {
            if (!string.IsNullOrWhiteSpace(configuredPropertyName))
            {
                return configuredPropertyName;
            }

            string normalized = fieldName.TrimStart('_');
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return null;
            }

            if (normalized.Length == 1)
            {
                return normalized.ToUpperInvariant();
            }

            return char.ToUpperInvariant(normalized[0]) + normalized.Substring(1);
        }



        /// <summary>
        /// 생성 파일 이름을 만듭니다.
        /// </summary>
        /// <param name="candidate">대상 후보입니다.</param>
        /// <returns>생성 파일 이름입니다.</returns>
        private static string BuildFileName(AutoWiringCandidate candidate)
        {
            string namespaceName = candidate.ContainingType.ContainingNamespace.IsGlobalNamespace
                ? "Global"
                : Sanitize(candidate.ContainingType.ContainingNamespace.ToDisplayString());

            return namespaceName + "_" +
                   candidate.ContainingType.Name + "_" +
                   candidate.GeneratedPropertyName + "_AutoWiring.g.cs";
        }

        /// <summary>
        /// 생성 코드를 만듭니다.
        /// </summary>
        /// <param name="candidate">생성 대상 후보입니다.</param>
        /// <returns>생성된 C# 소스 문자열입니다.</returns>
        private static string BuildSource(AutoWiringCandidate candidate)
        {
            string namespaceName = candidate.ContainingType.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : candidate.ContainingType.ContainingNamespace.ToDisplayString();

            bool nullable = candidate.Kind == CandidateKind.Property || candidate.FieldSymbol.IsReadOnly;
            var format = nullable ? SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier) : SymbolDisplayFormat.FullyQualifiedFormat;
            string typeName = candidate.FieldSymbol.Type.ToDisplayString(format);
            string fieldName = candidate.FieldSymbol.Name == "value" ? "this.value" : GeneratorShape.Escape(candidate.FieldSymbol.Name);
            string propertyName = GeneratorShape.Escape(candidate.GeneratedPropertyName);

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("#nullable enable");

            if (!string.IsNullOrWhiteSpace(namespaceName))
            {
                builder.AppendLine("namespace " + namespaceName);
                builder.AppendLine("{");
            }

            builder.AppendLine("    " + GeneratorShape.Header(candidate.ContainingType));
            builder.AppendLine("    {");

            AppendPropertyCode(builder, candidate, typeName, fieldName, propertyName);

            builder.AppendLine("    }");

            if (!string.IsNullOrWhiteSpace(namespaceName))
            {
                builder.AppendLine("}");
            }

            return builder.ToString();
        }

        /// <summary>
        /// 종류에 맞는 프로퍼티 코드를 생성합니다.
        /// </summary>
        /// <param name="builder">대상 문자열 빌더입니다.</param>
        /// <param name="candidate">생성 대상 정보입니다.</param>
        /// <param name="typeName">필드 타입 이름입니다.</param>
        /// <param name="fieldName">필드 이름입니다.</param>
        /// <param name="propertyName">생성할 프로퍼티 이름입니다.</param>
        private static void AppendPropertyCode(
            StringBuilder builder,
            AutoWiringCandidate candidate,
            string typeName,
            string fieldName,
            string propertyName)
        {
            IFieldSymbol fieldSymbol = candidate.FieldSymbol;
            switch (candidate.Kind)
            {
                case CandidateKind.Property:
                    builder.AppendLine("        /// <summary>");
                    builder.AppendLine("        /// 생성된 프로퍼티입니다.");
                    builder.AppendLine("        /// </summary>");
                    builder.AppendLine("        public " + typeName + " " + propertyName);
                    builder.AppendLine("        {");
                    builder.AppendLine("            get => " + fieldName + ";");
                    builder.AppendLine("            set => SetProperty(ref " + fieldName + ", value);");
                    builder.AppendLine("        }");
                    break;

                case CandidateKind.Model:
                    AppendLazyAccessPropertyCode(
                        builder,
                        fieldSymbol,
                        typeName,
                        fieldName,
                        propertyName,
                        "new " + typeName + "()");
                    break;

                case CandidateKind.Event:
                    AppendLazyAccessPropertyCode(
                        builder,
                        fieldSymbol,
                        typeName,
                        fieldName,
                        propertyName,
                        candidate.UsesScope
                            ? "global::" + ObjectServicesMetadataName + ".Resolve<" + typeName + ">(this)"
                            : "global::Dreamine.MVVM.Core.DMContainer.Resolve<" + typeName + ">()");
                    break;
            }
        }

        /// <summary>
        /// 지연 초기화 기반 읽기 전용 프로퍼티 코드를 생성합니다.
        /// </summary>
        /// <param name="builder">대상 문자열 빌더입니다.</param>
        /// <param name="fieldSymbol">원본 필드 심볼입니다.</param>
        /// <param name="typeName">필드 타입 이름입니다.</param>
        /// <param name="fieldName">필드 이름입니다.</param>
        /// <param name="propertyName">프로퍼티 이름입니다.</param>
        /// <param name="initializerExpression">초기화 식입니다.</param>
        private static void AppendLazyAccessPropertyCode(
            StringBuilder builder,
            IFieldSymbol fieldSymbol,
            string typeName,
            string fieldName,
            string propertyName,
            string initializerExpression)
        {
            builder.AppendLine("        /// <summary>");
            builder.AppendLine("        /// 생성된 참조 프로퍼티입니다.");
            builder.AppendLine("        /// </summary>");

            if (fieldSymbol.IsReadOnly || fieldSymbol.Type.IsValueType)
            {
                builder.AppendLine("        public " + typeName + " " + propertyName + " => " + fieldName + ";");
                return;
            }

            builder.AppendLine("        public " + typeName + " " + propertyName);
            builder.AppendLine("        {");
            builder.AppendLine("            get");
            builder.AppendLine("            {");
            builder.AppendLine("                if (" + fieldName + " is null)");
            builder.AppendLine("                {");
            builder.AppendLine("                    " + fieldName + " = " + initializerExpression + ";");
            builder.AppendLine("                }");
            builder.AppendLine();
            builder.AppendLine("                return " + fieldName + ";");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
        }

        /// <summary>
        /// 파일 이름에 안전한 문자열로 변환합니다.
        /// </summary>
        /// <param name="name">원본 문자열입니다.</param>
        /// <returns>정리된 문자열입니다.</returns>
        private static string Sanitize(string name)
        {
            return name.Replace('.', '_').Replace('+', '_');
        }

        /// <summary>
        /// 생성 대상 종류를 나타냅니다.
        /// </summary>
        private enum CandidateKind
        {
            Model,
            Event,
            Property
        }

        /// <summary>
        /// Attribute 심볼 집합을 나타냅니다.
        /// </summary>
        private sealed class AttributeSymbolSet
        {
            /// <summary>
            /// <see cref="AttributeSymbolSet"/> 클래스의 새 인스턴스를 초기화합니다.
            /// </summary>
            /// <param name="modelAttribute">Model Attribute 심볼입니다.</param>
            /// <param name="eventAttribute">Event Attribute 심볼입니다.</param>
            /// <param name="propertyAttribute">Property Attribute 심볼입니다.</param>
            public AttributeSymbolSet(
                INamedTypeSymbol? modelAttribute,
                INamedTypeSymbol? eventAttribute,
                INamedTypeSymbol? propertyAttribute)
            {
                ModelAttribute = modelAttribute;
                EventAttribute = eventAttribute;
                PropertyAttribute = propertyAttribute;
            }

            /// <summary>
            /// Model Attribute 심볼을 가져옵니다.
            /// </summary>
            public INamedTypeSymbol? ModelAttribute { get; }

            /// <summary>
            /// Event Attribute 심볼을 가져옵니다.
            /// </summary>
            public INamedTypeSymbol? EventAttribute { get; }

            /// <summary>
            /// Property Attribute 심볼을 가져옵니다.
            /// </summary>
            public INamedTypeSymbol? PropertyAttribute { get; }

            internal bool Matches(INamedTypeSymbol? type) => type != null &&
                (SymbolEqualityComparer.Default.Equals(type, ModelAttribute) ||
                 SymbolEqualityComparer.Default.Equals(type, EventAttribute) ||
                 SymbolEqualityComparer.Default.Equals(type, PropertyAttribute));
        }

        /// <summary>
        /// 자동 생성 대상 필드 메타데이터를 나타냅니다.
        /// </summary>
        private sealed class AutoWiringCandidate
        {
            /// <summary>
            /// <see cref="AutoWiringCandidate"/> 클래스의 새 인스턴스를 초기화합니다.
            /// </summary>
            /// <param name="fieldSymbol">대상 필드 심볼입니다.</param>
            /// <param name="containingType">필드를 포함하는 타입입니다.</param>
            /// <param name="kind">후보 종류입니다.</param>
            /// <param name="generatedPropertyName">생성할 프로퍼티 이름입니다.</param>
            /// <param name="usesScope">객체가 속한 스코프에서 이벤트를 해결할지 여부입니다.</param>
            public AutoWiringCandidate(
                IFieldSymbol fieldSymbol,
                INamedTypeSymbol containingType,
                CandidateKind kind,
                string generatedPropertyName,
                bool usesScope)
            {
                FieldSymbol = fieldSymbol;
                ContainingType = containingType;
                Kind = kind;
                GeneratedPropertyName = generatedPropertyName;
                UsesScope = usesScope;
            }

            /// <summary>
            /// 대상 필드 심볼을 가져옵니다.
            /// </summary>
            public IFieldSymbol FieldSymbol { get; }

            /// <summary>
            /// 필드를 포함하는 타입을 가져옵니다.
            /// </summary>
            public INamedTypeSymbol ContainingType { get; }

            /// <summary>
            /// 후보 종류를 가져옵니다.
            /// </summary>
            public CandidateKind Kind { get; }

            /// <summary>
            /// 생성할 프로퍼티 이름을 가져옵니다.
            /// </summary>
            public string GeneratedPropertyName { get; }

            /// <summary>
            /// 객체가 속한 스코프에서 이벤트를 해결할지 여부를 가져옵니다.
            /// </summary>
            public bool UsesScope { get; }
        }
    }
}