using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;

namespace Dreamine.MVVM.Generators
{
    /// <summary>Shared syntax rules for re-opening a partial type without changing its identity.</summary>
    internal static class GeneratorShape
    {
        internal static string Escape(string name) =>
            SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ||
            SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

        internal static bool Identifier(string name) => SyntaxFacts.IsValidIdentifier(name) ||
            SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None;

        internal static bool IsPartial(INamedTypeSymbol type, CancellationToken token) =>
            !type.IsFileLocal && type.DeclaringSyntaxReferences.Length != 0 &&
            type.DeclaringSyntaxReferences.All(r => r.GetSyntax(token) is TypeDeclarationSyntax declaration &&
                declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

        internal static string Header(INamedTypeSymbol type)
        {
            string visibility = type.DeclaredAccessibility switch
            {
                Accessibility.Public => "public",
                Accessibility.Private => "private",
                Accessibility.Protected => "protected",
                Accessibility.ProtectedAndInternal => "private protected",
                Accessibility.ProtectedOrInternal => "protected internal",
                _ => "internal"
            };
            string kind = type.TypeKind == TypeKind.Struct ? "struct" : "class";
            string parameters = type.Arity == 0 ? "" :
                "<" + string.Join(", ", type.TypeParameters.Select(p => Escape(p.Name))) + ">";
            // Modifiers and constraints on the original declaration apply to all partial parts.
            return visibility + (type.IsStatic ? " static" : "") + " partial " +
                (type.IsRecord ? "record " : "") + kind + " " + Escape(type.Name) + parameters;
        }
    }

    /// <summary>Cache only output text for valid input. Diagnostics retain their source location.</summary>
    internal readonly struct GeneratedUnit : IEquatable<GeneratedUnit>
    {
        private readonly string _hint;
        private readonly string _text;
        private readonly Diagnostic? _diagnostic;

        internal GeneratedUnit(string hint, string text)
        {
            // An escaped namespace is legal C# but '@' is not legal in a Roslyn hint.
            _hint = new string(hint.Select(c => char.IsLetterOrDigit(c) || c == '.' ? c : '_').ToArray());
            _text = text;
            _diagnostic = null;
        }

        internal GeneratedUnit(Diagnostic diagnostic) : this("", "") => _diagnostic = diagnostic;

        /// <inheritdoc />
        public bool Equals(GeneratedUnit other) =>
            _hint == other._hint && _text == other._text && Equals(_diagnostic, other._diagnostic);

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is GeneratedUnit unit && Equals(unit);
        /// <inheritdoc />
        public override int GetHashCode() => (_hint?.GetHashCode() ?? 0) ^ (_text?.GetHashCode() ?? 0);

        internal static void Register(IncrementalGeneratorInitializationContext context,
            IncrementalValuesProvider<GeneratedUnit> units)
        {
            var outputs = units.Collect().SelectMany(static (items, token) => UniqueHints(items, token))
                .WithTrackingName("DreamineOutputs");
            context.RegisterSourceOutput(outputs, static (production, unit) =>
            {
                production.CancellationToken.ThrowIfCancellationRequested();
                if (unit._diagnostic is not null)
                {
                    production.ReportDiagnostic(unit._diagnostic);
                }
                else
                {
                    production.AddSource(unit._hint, Microsoft.CodeAnalysis.Text.SourceText.From(unit._text, Encoding.UTF8));
                }
            });
        }

        private static ImmutableArray<GeneratedUnit> UniqueHints(ImmutableArray<GeneratedUnit> items, CancellationToken token)
        {
            var result = ImmutableArray.CreateBuilder<GeneratedUnit>(items.Length);
            foreach (var group in items.GroupBy(x => x._hint, StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                if (group.Key.Length == 0 || group.Count() == 1)
                {
                    result.AddRange(group);
                    continue;
                }
                // Keep established hint names unless two generated files would collide on Windows.
                int number = 0;
                foreach (var unit in group.OrderBy(x => x._text, StringComparer.Ordinal))
                {
                    string suffix = (++number).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    result.Add(new GeneratedUnit(suffix + "." + unit._hint, unit._text));
                }
            }
            return result.MoveToImmutable();
        }
    }
}
