using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Avalonia.Analyzers;

/// <summary>
/// Reports misplaced calls to the generic StyledProperty&lt;T&gt;.OverrideDefaultValue/OverrideMetadata and
/// DirectPropertyBase&lt;T&gt;.OverrideMetadata overloads.
/// These methods mutate the metadata of a property for a given type, meaning they should run
/// exactly once, from the static initialization of the type they override for.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AvaloniaPropertyOverrideAnalyzer : DiagnosticAnalyzer
{
    private const string Category = "Usage";

    private static readonly DiagnosticDescriptor s_notStaticInitialization = new(
        DiagnosticIds.AvaloniaPropertyOverrideNotInStaticInitialization,
        "OverrideDefaultValue and OverrideMetadata should be called from a static constructor",
        "'{0}' should be called from a static constructor of the type it overrides for, otherwise the metadata is mutated on every instance",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        "OverrideDefaultValue and OverrideMetadata mutate the metadata of a property for a type. They have to run exactly once, which a static constructor guarantees.");

    private static readonly DiagnosticDescriptor s_typeArgumentMismatch = new(
        DiagnosticIds.AvaloniaPropertyOverrideTypeArgumentMismatch,
        "OverrideDefaultValue and OverrideMetadata should override for the containing type",
        "Type mismatch: '{0}' is overridden for '{1}', which is not the containing type '{2}'",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        "The type argument of OverrideDefaultValue and OverrideMetadata selects the type the overridden metadata belongs to. It should be the type declaring the call.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [s_notStaticInitialization, s_typeArgumentMismatch];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static start =>
        {
            var compilation = start.Compilation;
            if (compilation.GetTypeByMetadataName("Avalonia.StyledProperty`1") is not { } styledProperty
                || compilation.GetTypeByMetadataName("Avalonia.DirectPropertyBase`1") is not { } directProperty)
            {
                return;
            }

            start.RegisterOperationAction(
                context => AnalyzeInvocation(context, styledProperty, directProperty),
                OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(
        OperationAnalysisContext context,
        INamedTypeSymbol styledProperty,
        INamedTypeSymbol directProperty)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;

        if (method.Name is not ("OverrideDefaultValue" or "OverrideMetadata")
            || !IsOverrideForPropertyMethod(method.ContainingType, styledProperty, directProperty)
            // Only the generic overloads take part: OverrideMetadata(Type, ...) receives the target at runtime.
            || method.TypeArguments.Length != 1)
        {
            return;
        }

        var typeArgument = method.TypeArguments[0];

        // The property types forward the type argument through generic helpers (e.g. AddOwner<TOwner>).
        // Such pass-throughs cannot be validated against a concrete type and are not user overrides.
        if (typeArgument is ITypeParameterSymbol)
        {
            return;
        }

        if (!IsStaticInitialization(invocation.Syntax))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                s_notStaticInitialization,
                invocation.Syntax.GetLocation(),
                method.Name));
        }

        if (FindContainingType(context.ContainingSymbol) is { } containingType
            && !SymbolEqualityComparer.Default.Equals(typeArgument, containingType))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                s_typeArgumentMismatch,
                invocation.Syntax.GetLocation(),
                method.Name,
                typeArgument.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                containingType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static bool IsOverrideForPropertyMethod(
        INamedTypeSymbol? type,
        INamedTypeSymbol styledProperty,
        INamedTypeSymbol directProperty)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            var definition = current.OriginalDefinition;
            if (SymbolEqualityComparer.Default.Equals(definition, styledProperty)
                || SymbolEqualityComparer.Default.Equals(definition, directProperty))
            {
                return true;
            }
        }

        return false;
    }

    private static INamedTypeSymbol? FindContainingType(ISymbol? symbol)
    {
        for (var current = symbol; current is not null; current = current.ContainingSymbol)
        {
            if (current is INamedTypeSymbol type)
            {
                return type;
            }
        }

        return null;
    }

    // A static constructor (or a static initializer) is the only place guaranteed to run exactly once.
    private static bool IsStaticInitialization(SyntaxNode syntax)
    {
        for (var node = syntax; node is not null; node = node.Parent)
        {
            switch (node)
            {
                case ConstructorDeclarationSyntax constructor:
                    return constructor.Modifiers.Any(SyntaxKind.StaticKeyword);
                case FieldDeclarationSyntax field:
                    return field.Modifiers.Any(SyntaxKind.StaticKeyword);
                case PropertyDeclarationSyntax property:
                    return property.Modifiers.Any(SyntaxKind.StaticKeyword);
                case MemberDeclarationSyntax:
                    return false;
            }
        }

        return false;
    }
}
