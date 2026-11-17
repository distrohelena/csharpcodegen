using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace cs2.cpp;

/// <summary>Proves a nonthrowing local alias/null/return handoff before an owned-return boundary.</summary>
static class CPPOwnedLocalReturnAliasPattern {
    /// <summary>Requires adjacent statements, identical local types and a single unchanged returned alias.</summary>
    public static bool TryMatch(AssignmentExpressionSyntax assignment, SemanticModel semantic,
        out ILocalSymbol owner, out ILocalSymbol alias) {
        owner = null; alias = null;
        if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
            || !assignment.Right.IsKind(SyntaxKind.NullLiteralExpression)
            || assignment.Left is not IdentifierNameSyntax target
            || assignment.Parent is not ExpressionStatementSyntax statement
            || statement.Parent is not BlockSyntax block) { return false; }
        int index = block.Statements.IndexOf(statement);
        if (index < 1 || index + 1 >= block.Statements.Count
            || block.Statements[index - 1] is not LocalDeclarationStatementSyntax declaration
            || declaration.Declaration.Variables.Count != 1
            || !declaration.UsingKeyword.IsKind(SyntaxKind.None)
            || !declaration.AwaitKeyword.IsKind(SyntaxKind.None)
            || block.Statements[index + 1] is not ReturnStatementSyntax returned
            || returned.Expression is not IdentifierNameSyntax returnedName) { return false; }
        VariableDeclaratorSyntax variable = declaration.Declaration.Variables[0];
        if (variable.Initializer?.Value is not IdentifierNameSyntax initial) { return false; }
        owner = semantic.GetSymbolInfo(target).Symbol as ILocalSymbol;
        alias = semantic.GetDeclaredSymbol(variable) as ILocalSymbol;
        if (owner == null || alias == null
            || SymbolEqualityComparer.Default.Equals(owner, alias)
            || !SymbolEqualityComparer.Default.Equals(owner.Type, alias.Type)
            || semantic.GetEnclosingSymbol(assignment.SpanStart) is not IMethodSymbol method
            || !SymbolEqualityComparer.Default.Equals(owner.Type, method.ReturnType)
            || !SymbolEqualityComparer.Default.Equals(owner, semantic.GetSymbolInfo(initial).Symbol)
            || !SymbolEqualityComparer.Default.Equals(alias, semantic.GetSymbolInfo(returnedName).Symbol)) { return false; }
        foreach (IdentifierNameSyntax use in block.DescendantNodes().OfType<IdentifierNameSyntax>()) {
            if (SymbolEqualityComparer.Default.Equals(alias, semantic.GetSymbolInfo(use).Symbol)
                && use.Span != returnedName.Span) { return false; }
        }
        return true;
    }
}
