using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace cs2.cpp;

/// <summary>Recognizes a complete nonthrowing local swap whose temporary has no escaping or later uses.</summary>
static class CPPOwnedLocalSwapPattern {
    /// <summary>Finds either assignment in the adjacent declaration/assignment/assignment permutation.</summary>
    public static bool TryMatch(AssignmentExpressionSyntax assignment, SemanticModel semantic, out ILocalSymbol first, out ILocalSymbol second) {
        first = null; second = null;
        if (assignment.Parent is not ExpressionStatementSyntax statement || statement.Parent is not BlockSyntax block) { return false; }
        int index = block.Statements.IndexOf(statement);
        return Match(block, index - 1, semantic, out first, out second) || Match(block, index - 2, semantic, out first, out second);
    }

    /// <summary>Requires identical local types, distinct owners and a temporary read only by the final assignment.</summary>
    static bool Match(BlockSyntax block, int index, SemanticModel semantic, out ILocalSymbol first, out ILocalSymbol second) {
        first = null; second = null;
        if (index < 0 || index + 2 >= block.Statements.Count
            || block.Statements[index] is not LocalDeclarationStatementSyntax declaration || declaration.Declaration.Variables.Count != 1
            || block.Statements[index + 1] is not ExpressionStatementSyntax firstStatement
            || firstStatement.Expression is not AssignmentExpressionSyntax firstAssignment || !firstAssignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
            || block.Statements[index + 2] is not ExpressionStatementSyntax secondStatement
            || secondStatement.Expression is not AssignmentExpressionSyntax secondAssignment || !secondAssignment.IsKind(SyntaxKind.SimpleAssignmentExpression)) { return false; }
        VariableDeclaratorSyntax temporary = declaration.Declaration.Variables[0];
        if (temporary.Initializer?.Value is not IdentifierNameSyntax initial
            || firstAssignment.Left is not IdentifierNameSyntax firstTarget || firstAssignment.Right is not IdentifierNameSyntax firstValue
            || secondAssignment.Left is not IdentifierNameSyntax secondTarget || secondAssignment.Right is not IdentifierNameSyntax secondValue) { return false; }
        first = semantic.GetSymbolInfo(initial).Symbol as ILocalSymbol;
        second = semantic.GetSymbolInfo(firstValue).Symbol as ILocalSymbol;
        ILocalSymbol temporarySymbol = semantic.GetDeclaredSymbol(temporary) as ILocalSymbol;
        if (first == null || second == null || temporarySymbol == null
            || SymbolEqualityComparer.Default.Equals(first, second)
            || !SymbolEqualityComparer.Default.Equals(first.Type, second.Type)
            || !SymbolEqualityComparer.Default.Equals(first.Type, temporarySymbol.Type)
            || !SymbolEqualityComparer.Default.Equals(first, semantic.GetSymbolInfo(firstTarget).Symbol)
            || !SymbolEqualityComparer.Default.Equals(second, semantic.GetSymbolInfo(secondTarget).Symbol)
            || !SymbolEqualityComparer.Default.Equals(temporarySymbol, semantic.GetSymbolInfo(secondValue).Symbol)) { return false; }
        foreach (IdentifierNameSyntax use in block.DescendantNodes().OfType<IdentifierNameSyntax>()) {
            if (SymbolEqualityComparer.Default.Equals(temporarySymbol, semantic.GetSymbolInfo(use).Symbol) && use.Span != secondValue.Span) { return false; }
        }
        return true;
    }
}
