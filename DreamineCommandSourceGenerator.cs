using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

namespace Dreamine.MVVM.Generators
{
    /// <summary>
    /// <c>DreamineCommandAttribute</c>가 적용된 메서드를 기반으로
    /// 커맨드 프로퍼티와 forwarding 메서드 구현을 생성하는 증분 생성기입니다.
    /// </summary>
    [Generator]
    public sealed class DreamineCommandSourceGenerator : IIncrementalGenerator
    {
        private const string DreamineCommandAttributeMetadataName = "Dreamine.MVVM.Attributes.DreamineCommandAttribute";
        private const string MemberBlockOpen = "    {";
        private const string MemberBlockClose = "    }";
        private const string BodyBlockOpen = "        {";
        private const string BodyBlockClose = "        }";
        private const string NestedBlockOpen = "            {";
        private const string NestedBlockClose = "            }";

        private static readonly DiagnosticDescriptor MethodMustBePartialDescriptor = new(
            id: "DMCMD001",
            title: "DreamineCommand method must be partial",
            messageFormat: "Method '{0}' marked with forwarding [DreamineCommand] must be declared partial",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor ContainingTypeMustBePartialDescriptor = new(
            id: "DMCMD002",
            title: "Containing type must be partial",
            messageFormat: "Containing type '{0}' for [DreamineCommand] method must be declared partial",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor MethodMustBeSupportedParameterlessDescriptor = new(
            id: "DMCMD003",
            title: "DreamineCommand method must use a supported parameterless signature",
            messageFormat: "Method '{0}' marked with [DreamineCommand] must be a parameterless void, Task, or ValueTask method",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor CommandNameConflictDescriptor = new(
            id: "DMCMD004",
            title: "Generated command property name conflicts with an existing member",
            messageFormat: "Generated command property '{0}' conflicts with an existing member in type '{1}'",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor CanExecuteMethodNotFoundDescriptor = new(
            id: "DMCMD005",
            title: "CanExecute method not found",
            messageFormat: "CanExecute method '{0}' specified on [DreamineCommand] was not found in type '{1}'. The method must be a parameterless bool method.",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        private static readonly DiagnosticDescriptor GeneratedSupportMemberConflictDescriptor = new(
            id: "DMCMD006",
            title: "Generated command support member conflicts with another member",
            messageFormat: "Generated command support member '{0}' conflicts with another member in type '{1}'",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        /// <summary>
        /// 증분 생성기 파이프라인을 초기화합니다.
        /// </summary>
        /// <param name="context">생성기 초기화 컨텍스트입니다.</param>
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var candidates = context.SyntaxProvider.ForAttributeWithMetadataName(
                    DreamineCommandAttributeMetadataName,
                    static (node, _) => node is MethodDeclarationSyntax,
                    static (syntax, token) => TryCreateCandidate(syntax, token))
                .Where(static candidate => candidate is not null)
                .Select(static (candidate, _) => candidate!)
                .Collect();
            GeneratedUnit.Register(context, candidates.SelectMany(static (items, token) => BuildUnits(items, token)));
        }

        private static CommandCandidateModel? TryCreateCandidate(
            GeneratorAttributeSyntaxContext context, System.Threading.CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var methodSyntax = (MethodDeclarationSyntax)context.TargetNode;
            var methodSymbol = (IMethodSymbol)context.TargetSymbol;
            var attributeSymbol = context.SemanticModel.Compilation.GetTypeByMetadataName(DreamineCommandAttributeMetadataName);
            var attributeData = context.Attributes.FirstOrDefault(a =>
                SymbolEqualityComparer.Default.Equals(a.AttributeClass, attributeSymbol));
            if (attributeData == null) return null;

            string? targetMethod = GetConstructorStringArgument(attributeData, 0);
            string? bindTo = GetNamedStringArgument(attributeData, "BindTo");
            string? commandNameOverride = GetNamedStringArgument(attributeData, "CommandName");
            string? canExecuteMethod = GetNamedStringArgument(attributeData, "CanExecute");

            string commandPropertyName = BuildCommandPropertyName(methodSymbol.Name, commandNameOverride);

            return new CommandCandidateModel(
                methodSyntax,
                methodSymbol,
                targetMethod,
                bindTo,
                commandPropertyName,
                canExecuteMethod);
        }

        private static readonly DiagnosticDescriptor InvalidOptionDescriptor = new(
            id: "DMCMD007",
            title: "Invalid command option",
            messageFormat: "Check the command name, target, binding or partial implementation for '{0}'",
            category: "Dreamine.MVVM.Generators",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        private static bool ValidOptions(CommandCandidateModel candidate)
        {
            if (!GeneratorShape.Identifier(candidate.CommandPropertyName) ||
                candidate.CommandPropertyName == candidate.MethodSymbol.ContainingType.Name)
                return false;

            bool forward = candidate.TargetMethod != null;
            bool declaration = candidate.MethodSyntax.Body is null && candidate.MethodSyntax.ExpressionBody is null;
            if (forward && (string.IsNullOrWhiteSpace(candidate.TargetMethod) ||
                !declaration || candidate.MethodSymbol.PartialImplementationPart is not null ||
                !IsInvocation(candidate.TargetMethod!))) return false;
            if (!forward && declaration && candidate.MethodSymbol.PartialImplementationPart is null) return false;

            return candidate.BindTo is null || (forward && candidate.MethodSymbol.ReturnsVoid &&
                IsPath(SyntaxFactory.ParseExpression(candidate.BindTo!)));
        }

        private static bool IsInvocation(string value)
        {
            var parsed = SyntaxFactory.ParseExpression(NormalizeInvocation(value));
            return parsed is InvocationExpressionSyntax invocation && !parsed.ContainsDiagnostics &&
                !parsed.ContainsDirectives && IsPath(invocation.Expression);
        }

        private static bool IsPath(ExpressionSyntax expression)
        {
            if (expression.ContainsDiagnostics || expression.ContainsDirectives) return false;
            while (expression is MemberAccessExpressionSyntax member) expression = member.Expression;
            return expression is IdentifierNameSyntax or GenericNameSyntax or ThisExpressionSyntax or BaseExpressionSyntax or AliasQualifiedNameSyntax;
        }

        internal static bool Claims(IMethodSymbol method, INamedTypeSymbol command, string name)
        {
            var attribute = method.GetAttributes().FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, command));
            if (attribute == null) return false;
            var property = BuildCommandPropertyName(method.Name, GetNamedStringArgument(attribute, "CommandName"));
            return GetGeneratedMemberClaims(method, property).Any(c => c.Name == name);
        }

        private static ImmutableArray<GeneratedUnit> BuildUnits(ImmutableArray<CommandCandidateModel> candidates,
            System.Threading.CancellationToken token)
        {
            var result = ImmutableArray.CreateBuilder<GeneratedUnit>();
            foreach (var group in candidates.GroupBy(c => c.MethodSymbol.ContainingType, SymbolEqualityComparer.Default))
            {
                token.ThrowIfCancellationRequested();
                var members = group.ToImmutableArray();
                var claims = members.SelectMany(c => GetGeneratedMemberClaims(c.MethodSymbol, c.CommandPropertyName))
                    .ToLookup(c => c.Name, StringComparer.Ordinal);
                foreach (var candidate in members)
                {
                    token.ThrowIfCancellationRequested();
                    var diagnostics = ValidateCandidate(candidate, claims, token);
                    if (diagnostics.Count == 0)
                        result.Add(new GeneratedUnit(BuildFileName(candidate), BuildSource(candidate)));
                    else
                        result.AddRange(diagnostics.Select(d => new GeneratedUnit(d)));
                }
            }
            return result.ToImmutable();
        }


        /// <summary>
        /// 후보의 유효성을 검증합니다.
        /// </summary>
        /// <param name="candidate">검사할 후보입니다.</param>
        /// <param name="token">생성 취소 토큰입니다.</param>
        /// <param name="claims">해당 형식에서 예정된 멤버 이름의 인덱스입니다.</param>
        /// <returns>발견된 진단 목록입니다.</returns>
        private static List<Diagnostic> ValidateCandidate(
            CommandCandidateModel candidate,
            ILookup<string, GeneratedMemberClaim> claims, System.Threading.CancellationToken token)
        {
            List<Diagnostic> diagnostics = new List<Diagnostic>();

            bool hasTargetMethod = !string.IsNullOrWhiteSpace(candidate.TargetMethod);

            if (hasTargetMethod && !IsPartialMethod(candidate.MethodSyntax))
            {
                diagnostics.Add(Diagnostic.Create(
                    MethodMustBePartialDescriptor,
                    candidate.MethodSyntax.Identifier.GetLocation(),
                    candidate.MethodSymbol.ToDisplayString()));
            }

            if (GetContainingTypeChain(candidate.MethodSymbol.ContainingType)
                .Any(type => !GeneratorShape.IsPartial(type, token) || type.TypeKind is not (TypeKind.Class or TypeKind.Struct)))
            {
                diagnostics.Add(Diagnostic.Create(
                    ContainingTypeMustBePartialDescriptor,
                    candidate.MethodSyntax.Identifier.GetLocation(),
                    candidate.MethodSymbol.ContainingType.ToDisplayString()));
            }

            if (candidate.MethodSymbol.ContainingType.IsStatic || candidate.MethodSymbol.ContainingType.TypeKind != TypeKind.Class ||
                !IsSupportedParameterlessMethod(candidate.MethodSymbol))
            {
                diagnostics.Add(Diagnostic.Create(
                    MethodMustBeSupportedParameterlessDescriptor,
                    candidate.MethodSyntax.Identifier.GetLocation(),
                    candidate.MethodSymbol.ToDisplayString()));
            }

            if (HasConflictingMember(candidate.MethodSymbol.ContainingType, candidate.CommandPropertyName))
            {
                diagnostics.Add(Diagnostic.Create(
                    CommandNameConflictDescriptor,
                    candidate.MethodSyntax.Identifier.GetLocation(),
                    candidate.CommandPropertyName,
                    candidate.MethodSymbol.ContainingType.ToDisplayString()));
            }

            if (!ValidOptions(candidate))
            {
                diagnostics.Add(Diagnostic.Create(InvalidOptionDescriptor, candidate.MethodSyntax.Identifier.GetLocation(),
                    candidate.MethodSymbol.Name));
            }
            ValidateGeneratedMemberClaims(candidate, claims, diagnostics);

            if (!string.IsNullOrWhiteSpace(candidate.CanExecuteMethod) &&
                !HasValidCanExecuteMethod(candidate.MethodSymbol.ContainingType, candidate.CanExecuteMethod!))
            {
                diagnostics.Add(Diagnostic.Create(
                    CanExecuteMethodNotFoundDescriptor,
                    candidate.MethodSyntax.Identifier.GetLocation(),
                    candidate.CanExecuteMethod,
                    candidate.MethodSymbol.ContainingType.ToDisplayString()));
            }

            return diagnostics;
        }

        /// <summary>
        /// 후보가 생성하는 멤버와 기존/다른 생성 후보 사이의 이름 충돌을 검증합니다.
        /// </summary>
        /// <param name="candidate">검사할 command 후보입니다.</param>
        /// <param name="claims">해당 형식에서 예정된 멤버 이름의 인덱스입니다.</param>
        /// <param name="diagnostics">발견된 진단을 추가할 목록입니다.</param>
        private static void ValidateGeneratedMemberClaims(
            CommandCandidateModel candidate,
            ILookup<string, GeneratedMemberClaim> claims,
            ICollection<Diagnostic> diagnostics)
        {
            IReadOnlyList<GeneratedMemberClaim> generatedClaims = GetGeneratedMemberClaims(candidate.MethodSymbol, candidate.CommandPropertyName);
            foreach (IGrouping<string, GeneratedMemberClaim> claimGroup in generatedClaims
                .GroupBy(claim => claim.Name, StringComparer.Ordinal))
            {
                string generatedName = claimGroup.Key;
                bool isOnlyCommandProperty = claimGroup.All(claim => claim.IsCommandProperty);

                if (!isOnlyCommandProperty &&
                    HasConflictingMember(candidate.MethodSymbol.ContainingType, generatedName))
                {
                    diagnostics.Add(Diagnostic.Create(
                        GeneratedSupportMemberConflictDescriptor,
                        candidate.MethodSyntax.Identifier.GetLocation(),
                        generatedName,
                        candidate.MethodSymbol.ContainingType.ToDisplayString()));
                }

                var competingClaims = claims[generatedName];
                if (competingClaims.Count() <= claimGroup.Count())
                {
                    continue;
                }

                DiagnosticDescriptor descriptor = isOnlyCommandProperty &&
                    competingClaims.All(claim => claim.IsCommandProperty)
                    ? CommandNameConflictDescriptor
                    : GeneratedSupportMemberConflictDescriptor;
                diagnostics.Add(Diagnostic.Create(
                    descriptor,
                    candidate.MethodSyntax.Identifier.GetLocation(),
                    generatedName,
                    candidate.MethodSymbol.ContainingType.ToDisplayString()));
            }
        }

        /// <summary>
        /// 후보 하나가 생성할 owner-level 멤버 이름을 반환합니다.
        /// </summary>
        /// <param name="method">명령 메서드입니다.</param>
        /// <param name="commandPropertyName">생성할 속성의 이름입니다.</param>
        /// <returns>command property와 지원 멤버 이름 목록입니다.</returns>
        private static IReadOnlyList<GeneratedMemberClaim> GetGeneratedMemberClaims(IMethodSymbol method, string commandPropertyName)
        {
            List<GeneratedMemberClaim> claims = new List<GeneratedMemberClaim>
            {
                new GeneratedMemberClaim(commandPropertyName, isCommandProperty: true),
                new GeneratedMemberClaim("_" + ToCamel(commandPropertyName), isCommandProperty: false),
                new GeneratedMemberClaim(
                    "__DreamineGeneratedCommand_" + method.Name,
                    isCommandProperty: false),
                new GeneratedMemberClaim(
                    "Notify" + commandPropertyName + "CanExecuteChanged",
                    isCommandProperty: false)
            };

            CommandReturnKind returnKind = GetCommandReturnKind(method);
            if (returnKind is CommandReturnKind.Task or CommandReturnKind.ValueTask)
            {
                claims.Add(new GeneratedMemberClaim(
                    commandPropertyName + "LastException",
                    isCommandProperty: false));
                claims.Add(new GeneratedMemberClaim(
                    commandPropertyName + "ExecutionFailed",
                    isCommandProperty: false));
            }

            return claims;
        }

        /// <summary>
        /// partial 메서드 여부를 확인합니다.
        /// </summary>
        /// <param name="methodSyntax">검사할 메서드 구문입니다.</param>
        /// <returns>partial 메서드이면 <see langword="true"/>이고, 아니면 <see langword="false"/>입니다.</returns>
        private static bool IsPartialMethod(MethodDeclarationSyntax methodSyntax)
        {
            return methodSyntax.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PartialKeyword));
        }



        /// <summary>
        /// 메서드가 지원되는 parameterless command 형식인지 확인합니다.
        /// </summary>
        /// <param name="methodSymbol">검사할 메서드 심볼입니다.</param>
        /// <returns>조건을 만족하면 <see langword="true"/>이고, 아니면 <see langword="false"/>입니다.</returns>
        private static bool IsSupportedParameterlessMethod(IMethodSymbol methodSymbol)
        {
            return methodSymbol.Parameters.Length == 0 &&
                   GetCommandReturnKind(methodSymbol) != CommandReturnKind.Unsupported &&
                   !methodSymbol.IsGenericMethod && !methodSymbol.ReturnsByRef && !methodSymbol.ReturnsByRefReadonly &&
                   !(methodSymbol.ReturnsVoid && methodSymbol.IsAsync);
        }

        /// <summary>
        /// command 메서드의 반환 종류를 확인합니다.
        /// </summary>
        /// <param name="methodSymbol">검사할 메서드 심볼입니다.</param>
        /// <returns>지원되는 반환 종류 또는 <see cref="CommandReturnKind.Unsupported"/>입니다.</returns>
        private static CommandReturnKind GetCommandReturnKind(IMethodSymbol methodSymbol)
        {
            if (methodSymbol.ReturnsVoid)
            {
                return CommandReturnKind.Void;
            }

            string returnTypeName = methodSymbol.ReturnType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            if (string.Equals(returnTypeName, "global::System.Threading.Tasks.Task", StringComparison.Ordinal))
            {
                return CommandReturnKind.Task;
            }

            if (string.Equals(returnTypeName, "global::System.Threading.Tasks.ValueTask", StringComparison.Ordinal))
            {
                return CommandReturnKind.ValueTask;
            }

            return CommandReturnKind.Unsupported;
        }

        /// <summary>
        /// 같은 이름의 멤버가 이미 존재하는지 확인합니다.
        /// </summary>
        /// <param name="typeSymbol">검사할 타입입니다.</param>
        /// <param name="memberName">검사할 멤버 이름입니다.</param>
        /// <returns>같은 이름의 멤버가 있으면 <see langword="true"/>이고, 아니면 <see langword="false"/>입니다.</returns>
        private static bool HasConflictingMember(INamedTypeSymbol typeSymbol, string memberName)
        {
            return typeSymbol.GetMembers(memberName).Any();
        }

        private static bool HasValidCanExecuteMethod(INamedTypeSymbol typeSymbol, string methodName)
        {
            for (INamedTypeSymbol? type = typeSymbol; type != null; type = type.BaseType)
            {
                var members = type.GetMembers(methodName);
                if (members.Length == 0) continue;
                return members.OfType<IMethodSymbol>().Any(m =>
                    !m.IsGenericMethod && m.Parameters.Length == 0 && !m.ReturnsByRef && !m.ReturnsByRefReadonly &&
                    m.ReturnType.SpecialType == SpecialType.System_Boolean &&
                    (SymbolEqualityComparer.Default.Equals(type, typeSymbol) ||
                     m.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal ||
                     (SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, typeSymbol.ContainingAssembly) &&
                      m.DeclaredAccessibility != Accessibility.Private)));
            }
            return false;
        }

        /// <summary>
        /// 생성할 커맨드 프로퍼티 이름을 결정합니다.
        /// </summary>
        /// <param name="methodName">원본 메서드 이름입니다.</param>
        /// <param name="commandNameOverride">명시적으로 지정한 커맨드 이름입니다.</param>
        /// <returns>생성할 커맨드 프로퍼티 이름입니다.</returns>
        private static string BuildCommandPropertyName(string methodName, string? commandNameOverride)
        {
            if (!string.IsNullOrWhiteSpace(commandNameOverride))
            {
                return commandNameOverride!;
            }

            return methodName + "Command";
        }

        /// <summary>
        /// 생성 파일 이름을 만듭니다.
        /// </summary>
        /// <param name="candidate">대상 후보입니다.</param>
        /// <returns>생성 파일 이름입니다.</returns>
        private static string BuildFileName(CommandCandidateModel candidate)
        {
            string namespaceName = candidate.MethodSymbol.ContainingNamespace.IsGlobalNamespace
                ? "Global"
                : Sanitize(candidate.MethodSymbol.ContainingNamespace.ToDisplayString());

            string typeName = string.Join("_", GetContainingTypeChain(candidate.MethodSymbol.ContainingType).Select(type => type.Name));
            string methodName = candidate.MethodSymbol.Name;

            return namespaceName + "_" + typeName + "_" + methodName + "_DreamineCommand.g.cs";
        }

        /// <summary>
        /// 생성 코드를 만듭니다.
        /// </summary>
        /// <param name="candidate">생성 대상 후보입니다.</param>
        /// <returns>생성된 C# 소스 문자열입니다.</returns>
        private static string BuildSource(CommandCandidateModel candidate)
        {
            string namespaceName = candidate.MethodSymbol.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : candidate.MethodSymbol.ContainingNamespace.ToDisplayString();

            List<INamedTypeSymbol> typeChain = GetContainingTypeChain(candidate.MethodSymbol.ContainingType);
            string commandFieldName = "_" + ToCamel(candidate.CommandPropertyName);
            string helperTypeName = "__DreamineGeneratedCommand_" + candidate.MethodSymbol.Name;
            CommandReturnKind returnKind = GetCommandReturnKind(candidate.MethodSymbol);
            bool isAsyncCommand = returnKind is CommandReturnKind.Task or CommandReturnKind.ValueTask;
            bool hasTargetMethod = !string.IsNullOrWhiteSpace(candidate.TargetMethod);
            string? normalizedInvocation = hasTargetMethod
                ? NormalizeInvocation(candidate.TargetMethod!)
                : null;

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("#nullable enable");
            builder.AppendLine("using System;");
            builder.AppendLine("using global::System.Windows.Input;");
            if (isAsyncCommand)
            {
                builder.AppendLine("using System.Threading.Tasks;");
            }
            builder.AppendLine();

            if (!string.IsNullOrWhiteSpace(namespaceName))
            {
                builder.AppendLine("namespace " + namespaceName);
                builder.AppendLine("{");
            }

            for (int i = 0; i < typeChain.Count; i++)
            {
                string indent = new string(' ', 4 * (i + 1));
                builder.AppendLine(indent + GeneratorShape.Header(typeChain[i]));
                builder.AppendLine(indent + "{");
            }

            string memberIndent = new string(' ', 4 * (typeChain.Count + 1));

            builder.AppendLine(memberIndent + "/// <summary>");
            builder.AppendLine(memberIndent + "/// 생성된 ICommand 프로퍼티입니다.");
            builder.AppendLine(memberIndent + "/// </summary>");
            builder.AppendLine(memberIndent + "private ICommand? " + commandFieldName + ";");
            string ctorArgs = !string.IsNullOrWhiteSpace(candidate.CanExecuteMethod)
                ? BuildExecuteArgument(GeneratorShape.Escape(candidate.MethodSymbol.Name), returnKind) + ", " + GeneratorShape.Escape(candidate.CanExecuteMethod!)
                : BuildExecuteArgument(GeneratorShape.Escape(candidate.MethodSymbol.Name), returnKind);
            builder.AppendLine(memberIndent + "/// <summary>Gets the command for this action.</summary>");
            builder.AppendLine(memberIndent + "public ICommand " + GeneratorShape.Escape(candidate.CommandPropertyName) + " => " + commandFieldName + " ??= new " + helperTypeName + "(" + ctorArgs + ");");
            builder.AppendLine(memberIndent + "/// <summary>Raises CanExecuteChanged if the command has been requested.</summary>");
            builder.AppendLine(memberIndent + "public void Notify" + candidate.CommandPropertyName + "CanExecuteChanged()");
            builder.AppendLine(memberIndent + "{");
            builder.AppendLine(memberIndent + "    if (" + commandFieldName + " is " + helperTypeName + " command)");
            builder.AppendLine(memberIndent + MemberBlockOpen);
            builder.AppendLine(memberIndent + "        command.RaiseCanExecuteChanged();");
            builder.AppendLine(memberIndent + MemberBlockClose);
            builder.AppendLine(memberIndent + "}");
            builder.AppendLine();

            if (isAsyncCommand)
            {
                builder.AppendLine(memberIndent + "/// <summary>Gets the exception from the last failed execution, if any.</summary>");
                builder.AppendLine(memberIndent + "public Exception? " + candidate.CommandPropertyName + "LastException =>");
                builder.AppendLine(memberIndent + "    " + commandFieldName + " is " + helperTypeName + " command ? command.LastException : null;");
                builder.AppendLine(memberIndent + "/// <summary>Raised when an asynchronous execution fails.</summary>");
                builder.AppendLine(memberIndent + "public event EventHandler<Exception>? " + candidate.CommandPropertyName + "ExecutionFailed");
                builder.AppendLine(memberIndent + "{");
                builder.AppendLine(memberIndent + "    add => ((" + helperTypeName + ")" + GeneratorShape.Escape(candidate.CommandPropertyName) + ").ExecutionFailed += value;");
                builder.AppendLine(memberIndent + "    remove");
                builder.AppendLine(memberIndent + MemberBlockOpen);
                builder.AppendLine(memberIndent + "        if (" + commandFieldName + " is " + helperTypeName + " command)");
                builder.AppendLine(memberIndent + BodyBlockOpen);
                builder.AppendLine(memberIndent + "            command.ExecutionFailed -= value;");
                builder.AppendLine(memberIndent + BodyBlockClose);
                builder.AppendLine(memberIndent + MemberBlockClose);
                builder.AppendLine(memberIndent + "}");
                builder.AppendLine();
            }

            bool hasBody = candidate.MethodSyntax.Body is not null || candidate.MethodSyntax.ExpressionBody is not null;
            if (hasTargetMethod && !hasBody)
            {
                builder.AppendLine(memberIndent + GetMethodSignatureWithoutAttributes(candidate.MethodSyntax));
                builder.AppendLine(memberIndent + "{");

                if (isAsyncCommand)
                {
                    builder.AppendLine(memberIndent + "    return " + normalizedInvocation + ";");
                }
                else if (!string.IsNullOrWhiteSpace(candidate.BindTo))
                {
                    builder.AppendLine(memberIndent + "    var __result = " + normalizedInvocation + ";");
                    builder.AppendLine(memberIndent + "    " + candidate.BindTo + " = __result;");
                }
                else
                {
                    builder.AppendLine(memberIndent + "    " + normalizedInvocation + ";");
                }

                builder.AppendLine(memberIndent + "}");
                builder.AppendLine();
            }

            bool hasCanExecute = !string.IsNullOrWhiteSpace(candidate.CanExecuteMethod);

            builder.AppendLine(memberIndent + "private sealed class " + helperTypeName + " : ICommand");
            builder.AppendLine(memberIndent + "{");
            builder.AppendLine(memberIndent + (isAsyncCommand
                ? "    private readonly Func<global::System.Threading.Tasks.Task> _execute;"
                : "    private readonly Action _execute;"));
            if (isAsyncCommand)
            {
                builder.AppendLine(memberIndent + "    private int _isExecuting;");
                builder.AppendLine(memberIndent + "    private Exception? _lastException;");
            }
            if (hasCanExecute)
            {
                builder.AppendLine(memberIndent + "    private readonly Func<bool> _canExecute;");
                builder.AppendLine(memberIndent + "    public " + helperTypeName + "(" +
                    (isAsyncCommand ? "Func<global::System.Threading.Tasks.Task>" : "Action") +
                    " execute, Func<bool> canExecute)");
                builder.AppendLine(memberIndent + MemberBlockOpen);
                builder.AppendLine(memberIndent + "        _execute = execute ?? throw new ArgumentNullException(nameof(execute));");
                builder.AppendLine(memberIndent + "        _canExecute = canExecute ?? throw new ArgumentNullException(nameof(canExecute));");
                builder.AppendLine(memberIndent + MemberBlockClose);
            }
            else
            {
                builder.AppendLine(memberIndent + "    public " + helperTypeName + "(" +
                    (isAsyncCommand ? "Func<global::System.Threading.Tasks.Task>" : "Action") + " execute)");
                builder.AppendLine(memberIndent + MemberBlockOpen);
                builder.AppendLine(memberIndent + "        _execute = execute ?? throw new ArgumentNullException(nameof(execute));");
                builder.AppendLine(memberIndent + MemberBlockClose);
            }

            builder.AppendLine(memberIndent + "    public event EventHandler? CanExecuteChanged;");
            if (isAsyncCommand)
            {
                builder.AppendLine(memberIndent + "    public event EventHandler<Exception>? ExecutionFailed;");
                builder.AppendLine(memberIndent + "    public Exception? LastException => _lastException;");
                AppendSafeEventDispatchMethod(
                    builder,
                    memberIndent,
                    SafeEventDispatchKind.CanExecuteChanged);
            }
            else
            {
                builder.AppendLine(memberIndent + "    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);");
            }
            if (isAsyncCommand && hasCanExecute)
            {
                builder.AppendLine(memberIndent + "    public bool CanExecute(object? parameter) => global::System.Threading.Volatile.Read(ref _isExecuting) == 0 && _canExecute();");
            }
            else if (isAsyncCommand)
            {
                builder.AppendLine(memberIndent + "    public bool CanExecute(object? parameter) => global::System.Threading.Volatile.Read(ref _isExecuting) == 0;");
            }
            else if (hasCanExecute)
            {
                builder.AppendLine(memberIndent + "    public bool CanExecute(object? parameter) => _canExecute();");
            }
            else
            {
                builder.AppendLine(memberIndent + "    public bool CanExecute(object? parameter) => true;");
            }

            if (!isAsyncCommand)
            {
                builder.AppendLine(memberIndent + "    public void Execute(object? parameter)");
                builder.AppendLine(memberIndent + MemberBlockOpen);
                builder.AppendLine(memberIndent + "        if (CanExecute(parameter)) _execute();");
                builder.AppendLine(memberIndent + MemberBlockClose);
            }
            else
            {
                builder.AppendLine(memberIndent + "    public async void Execute(object? parameter)");
                builder.AppendLine(memberIndent + MemberBlockOpen);
                builder.AppendLine(memberIndent + "        if (!CanExecute(parameter) || global::System.Threading.Interlocked.CompareExchange(ref _isExecuting, 1, 0) != 0)");
                builder.AppendLine(memberIndent + BodyBlockOpen);
                builder.AppendLine(memberIndent + "            return;");
                builder.AppendLine(memberIndent + BodyBlockClose);
                builder.AppendLine();
                builder.AppendLine(memberIndent + "        try");
                builder.AppendLine(memberIndent + BodyBlockOpen);
                builder.AppendLine(memberIndent + "            RaiseCanExecuteChanged();");
                builder.AppendLine(memberIndent + "            await _execute().ConfigureAwait(true);");
                builder.AppendLine(memberIndent + BodyBlockClose);
                builder.AppendLine(memberIndent + "        catch (Exception exception)");
                builder.AppendLine(memberIndent + BodyBlockOpen);
                builder.AppendLine(memberIndent + "            ReportExecutionFailure(exception);");
                builder.AppendLine(memberIndent + BodyBlockClose);
                builder.AppendLine(memberIndent + "        finally");
                builder.AppendLine(memberIndent + BodyBlockOpen);
                builder.AppendLine(memberIndent + "            global::System.Threading.Interlocked.Exchange(ref _isExecuting, 0);");
                builder.AppendLine(memberIndent + "            RaiseCanExecuteChanged();");
                builder.AppendLine(memberIndent + BodyBlockClose);
                builder.AppendLine(memberIndent + MemberBlockClose);
                builder.AppendLine();
                AppendSafeEventDispatchMethod(
                    builder,
                    memberIndent,
                    SafeEventDispatchKind.ExecutionFailed);
            }
            builder.AppendLine(memberIndent + "}");
            builder.AppendLine();

            for (int i = typeChain.Count - 1; i >= 0; i--)
            {
                string indent = new string(' ', 4 * (i + 1));
                builder.AppendLine(indent + "}");
            }

            if (!string.IsNullOrWhiteSpace(namespaceName))
            {
                builder.AppendLine("}");
            }

            return builder.ToString();
        }

        /// <summary>
        /// 생성 코드에 구독자 예외를 격리하는 event dispatch 메서드를 추가합니다.
        /// </summary>
        /// <param name="builder">생성 소스 builder입니다.</param>
        /// <param name="memberIndent">소유 타입 멤버의 기본 들여쓰기입니다.</param>
        /// <param name="dispatchKind">생성할 event dispatch 종류입니다.</param>
        private static void AppendSafeEventDispatchMethod(
            StringBuilder builder,
            string memberIndent,
            SafeEventDispatchKind dispatchKind)
        {
            bool isExecutionFailure = dispatchKind == SafeEventDispatchKind.ExecutionFailed;
            string methodDeclaration = isExecutionFailure
                ? "    private void ReportExecutionFailure(Exception exception)"
                : "    public void RaiseCanExecuteChanged()";
            string? preamble = isExecutionFailure ? "_lastException = exception;" : null;
            string eventExpression = isExecutionFailure ? "ExecutionFailed" : "CanExecuteChanged";
            string? noSubscriberStatement = isExecutionFailure
                ? "global::System.Diagnostics.Debug.WriteLine($\"[DreamineCommand] Unhandled asynchronous command exception: {exception}\");"
                : null;
            string handlerType = isExecutionFailure ? "EventHandler<Exception>" : "EventHandler";
            string invocation = isExecutionFailure ? "handler(this, exception);" : "handler(this, EventArgs.Empty);";
            string catchVariable = isExecutionFailure ? "callbackException" : "exception";
            string catchStatement = isExecutionFailure
                ? "global::System.Diagnostics.Debug.WriteLine($\"[DreamineCommand] ExecutionFailed subscriber threw: {callbackException}\");"
                : "ReportExecutionFailure(exception);";

            builder.AppendLine(memberIndent + methodDeclaration);
            builder.AppendLine(memberIndent + MemberBlockOpen);
            if (!string.IsNullOrEmpty(preamble))
            {
                builder.AppendLine(memberIndent + "        " + preamble);
            }
            builder.AppendLine(memberIndent + "        var handlers = " + eventExpression + ";");
            builder.AppendLine(memberIndent + "        if (handlers is null)");
            builder.AppendLine(memberIndent + BodyBlockOpen);
            if (!string.IsNullOrEmpty(noSubscriberStatement))
            {
                builder.AppendLine(memberIndent + "            " + noSubscriberStatement);
            }
            builder.AppendLine(memberIndent + "            return;");
            builder.AppendLine(memberIndent + BodyBlockClose);
            builder.AppendLine();
            builder.AppendLine(memberIndent + "        foreach (" + handlerType + " handler in handlers.GetInvocationList())");
            builder.AppendLine(memberIndent + BodyBlockOpen);
            builder.AppendLine(memberIndent + "            try");
            builder.AppendLine(memberIndent + NestedBlockOpen);
            builder.AppendLine(memberIndent + "                " + invocation);
            builder.AppendLine(memberIndent + NestedBlockClose);
            builder.AppendLine(memberIndent + "            catch (Exception " + catchVariable + ")");
            builder.AppendLine(memberIndent + NestedBlockOpen);
            builder.AppendLine(memberIndent + "                " + catchStatement);
            builder.AppendLine(memberIndent + NestedBlockClose);
            builder.AppendLine(memberIndent + BodyBlockClose);
            builder.AppendLine(memberIndent + MemberBlockClose);
        }

        /// <summary>
        /// command 반환 종류에 맞는 실행 delegate 식을 만듭니다.
        /// </summary>
        /// <param name="methodName">command 메서드 이름입니다.</param>
        /// <param name="returnKind">command 메서드 반환 종류입니다.</param>
        /// <returns>생성자에 전달할 실행 delegate 식입니다.</returns>
        private static string BuildExecuteArgument(string methodName, CommandReturnKind returnKind)
        {
            return returnKind == CommandReturnKind.ValueTask
                ? "() => " + methodName + "().AsTask()"
                : methodName;
        }

        /// <summary>
        /// 원본 메서드에서 Attribute와 본문을 제거한 시그니처를 만듭니다.
        /// </summary>
        /// <param name="methodSyntax">원본 메서드 구문입니다.</param>
        /// <returns>생성용 메서드 시그니처 문자열입니다.</returns>
        private static string GetMethodSignatureWithoutAttributes(MethodDeclarationSyntax methodSyntax)
        {
            MethodDeclarationSyntax withoutBody = methodSyntax
                .WithAttributeLists(default)
                .WithBody(null)
                .WithExpressionBody(null)
                .WithSemicolonToken(default);

            return withoutBody.NormalizeWhitespace().ToFullString();
        }

        /// <summary>
        /// 생성자 문자열 인자를 가져옵니다.
        /// </summary>
        /// <param name="attribute">검사할 Attribute 데이터입니다.</param>
        /// <param name="index">가져올 생성자 인덱스입니다.</param>
        /// <returns>값이 있으면 문자열을 반환하고, 아니면 <see langword="null"/>을 반환합니다.</returns>
        private static string? GetConstructorStringArgument(AttributeData attribute, int index)
        {
            if (attribute.ConstructorArguments.Length <= index)
            {
                return null;
            }

            return attribute.ConstructorArguments[index].Value?.ToString();
        }

        /// <summary>
        /// named argument 문자열 값을 가져옵니다.
        /// </summary>
        /// <param name="attribute">검사할 Attribute 데이터입니다.</param>
        /// <param name="name">찾을 인자 이름입니다.</param>
        /// <returns>값이 있으면 문자열을 반환하고, 아니면 <see langword="null"/>을 반환합니다.</returns>
        private static string? GetNamedStringArgument(AttributeData attribute, string name)
        {
            return attribute.NamedArguments
                .Where(argument => string.Equals(argument.Key, name, StringComparison.Ordinal))
                .Select(argument => argument.Value.Value?.ToString())
                .FirstOrDefault();
        }

        /// <summary>
        /// TargetMethod 문자열을 호출 형태로 정규화합니다.
        /// </summary>
        /// <param name="targetMethod">원본 대상 메서드 문자열입니다.</param>
        /// <returns>호출 형태로 정규화된 문자열입니다.</returns>
        private static string NormalizeInvocation(string targetMethod)
        {
            string trimmed = targetMethod.Trim();

            if (trimmed.EndsWith(")", StringComparison.Ordinal))
            {
                return trimmed;
            }

            return trimmed + "()";
        }

        /// <summary>
        /// 바깥 타입부터 안쪽 타입까지의 체인을 반환합니다.
        /// </summary>
        /// <param name="innerMostType">가장 안쪽 타입입니다.</param>
        /// <returns>바깥쪽부터 정렬된 타입 체인입니다.</returns>
        private static List<INamedTypeSymbol> GetContainingTypeChain(INamedTypeSymbol innerMostType)
        {
            Stack<INamedTypeSymbol> stack = new Stack<INamedTypeSymbol>();
            INamedTypeSymbol? current = innerMostType;

            while (current is not null)
            {
                stack.Push(current);
                current = current.ContainingType;
            }

            return stack.ToList();
        }



        /// <summary>
        /// 파일명에 안전한 형태로 문자열을 정리합니다.
        /// </summary>
        /// <param name="name">원본 문자열입니다.</param>
        /// <returns>정리된 문자열입니다.</returns>
        private static string Sanitize(string name)
        {
            return name.Replace('.', '_').Replace('+', '_');
        }

        /// <summary>
        /// PascalCase 문자열을 camelCase로 변환합니다.
        /// </summary>
        /// <param name="name">변환할 문자열입니다.</param>
        /// <returns>camelCase 문자열입니다.</returns>
        private static string ToCamel(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return name;
            }

            if (name.Length == 1)
            {
                return name.ToLowerInvariant();
            }

            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }

        /// <summary>
        /// command 메서드가 사용하는 반환 종류입니다.
        /// </summary>
        private enum CommandReturnKind
        {
            Unsupported,
            Void,
            Task,
            ValueTask
        }

        /// <summary>
        /// 생성할 안전한 event dispatch 메서드 종류입니다.
        /// </summary>
        private enum SafeEventDispatchKind
        {
            CanExecuteChanged,
            ExecutionFailed
        }

        /// <summary>
        /// 생성기가 소유할 멤버 이름과 command property 여부를 나타냅니다.
        /// </summary>
        private readonly struct GeneratedMemberClaim
        {
            /// <summary>
            /// <see cref="GeneratedMemberClaim"/> 구조체의 새 인스턴스를 초기화합니다.
            /// </summary>
            /// <param name="name">생성될 멤버 이름입니다.</param>
            /// <param name="isCommandProperty">command property이면 <see langword="true"/>입니다.</param>
            public GeneratedMemberClaim(string name, bool isCommandProperty)
            {
                Name = name;
                IsCommandProperty = isCommandProperty;
            }

            /// <summary>
            /// 생성될 멤버 이름을 가져옵니다.
            /// </summary>
            public string Name { get; }

            /// <summary>
            /// command property 여부를 가져옵니다.
            /// </summary>
            public bool IsCommandProperty { get; }
        }

        /// <summary>
        /// 생성 대상 메서드 메타데이터를 나타냅니다.
        /// </summary>
        private sealed class CommandCandidateModel
        {
            /// <summary>
            /// <see cref="CommandCandidateModel"/> 클래스의 새 인스턴스를 초기화합니다.
            /// </summary>
            /// <param name="methodSyntax">원본 메서드 구문입니다.</param>
            /// <param name="methodSymbol">원본 메서드 심볼입니다.</param>
            /// <param name="targetMethod">대상 메서드 경로입니다.</param>
            /// <param name="bindTo">반환값을 대입할 프로퍼티 이름입니다.</param>
            /// <param name="commandPropertyName">생성할 커맨드 프로퍼티 이름입니다.</param>
            /// <param name="canExecuteMethod">커맨드 실행 가능 여부를 확인할 메서드 이름입니다.</param>
            public CommandCandidateModel(
                MethodDeclarationSyntax methodSyntax,
                IMethodSymbol methodSymbol,
                string? targetMethod,
                string? bindTo,
                string commandPropertyName,
                string? canExecuteMethod = null)
            {
                MethodSyntax = methodSyntax;
                MethodSymbol = methodSymbol;
                TargetMethod = targetMethod;
                BindTo = bindTo;
                CommandPropertyName = commandPropertyName;
                CanExecuteMethod = canExecuteMethod;
            }

            /// <summary>
            /// 원본 메서드 구문을 가져옵니다.
            /// </summary>
            public MethodDeclarationSyntax MethodSyntax { get; }

            /// <summary>
            /// 원본 메서드 심볼을 가져옵니다.
            /// </summary>
            public IMethodSymbol MethodSymbol { get; }

            /// <summary>
            /// 대상 메서드 경로를 가져옵니다.
            /// </summary>
            public string? TargetMethod { get; }

            /// <summary>
            /// 반환값을 대입할 프로퍼티 이름을 가져옵니다.
            /// </summary>
            public string? BindTo { get; }

            /// <summary>
            /// 생성할 커맨드 프로퍼티 이름을 가져옵니다.
            /// </summary>
            public string CommandPropertyName { get; }

            /// <summary>
            /// CanExecute 판단 메서드 이름을 가져옵니다.
            /// </summary>
            public string? CanExecuteMethod { get; }
        }
    }
}
