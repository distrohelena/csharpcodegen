using cs2.cpp;
using cs2.cpp.tests.TestHelpers;
using Microsoft.CodeAnalysis.CSharp.Syntax;

#nullable disable

namespace cs2.cpp.tests;

/// <summary>Exercises explicit alias/null/return ownership handoffs without changing ordinary null-release semantics.</summary>
public sealed class CPPOwnedReturnAliasEmissionTests {
    /// <summary>The owner remains alive when a same-identity alias is returned across nested cleanup scopes.</summary>
    [Theory]
    [InlineData("double[] owner = new double[2];", "", 2)]
    [InlineData("double[] owner = null;", "owner = Create();", 2)]
    [InlineData("double[] owner = new double[0];", "", 0)]
    public void OwnedReturnAlias_NullDetachesInsteadOfDeleting(string declaration, string assignment, int expectedLength) {
        string output = CPPOwnershipEmissionTests.ConvertForTest(Fixture(declaration, assignment));
        string source = File.ReadAllText(Path.Combine(output, "AliasFactory.cpp"));
        int start = source.IndexOf(" *alias = owner;", StringComparison.Ordinal);
        int end = source.IndexOf("return alias;", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, source);
        string handoff = source[start..end];
        Assert.DoesNotContain("delete owner;", handoff, StringComparison.Ordinal);
        Assert.Contains("owner = nullptr", handoff, StringComparison.Ordinal);
        Assert.Contains(" = false;", handoff, StringComparison.Ordinal);
        CPPGeneratedProgramResult native = new CPPGeneratedProgramRunner(output).Run($$"""
            for (int run = 0; run < 100; ++run) {
                auto* values = AliasFactory::Build();
                if (values == nullptr || values->Length != {{expectedLength}}) return 11;
                for (int i = 0; i < values->Length; ++i) {
                    if (values->Data[i] != 0.0) return 12;
                    values->Data[i] = 42.0 + i;
                }
                delete values;
            }
            std::cout << "owned alias lifetime passed\n";
            """);
        Assert.True(native.CompilerExitCode == 0, native.CompilerOutput);
        Assert.True(native.ProgramExitCode == 0, native.ProgramOutput);
        Assert.Contains("owned alias lifetime passed", native.ProgramOutput, StringComparison.Ordinal);

    }

    /// <summary>A plain owned local cleared without a verified returned alias still releases its allocation.</summary>
    [Fact]
    public void OrdinaryNullAssignment_StillDeletesOwner() {
        string output = CPPOwnershipEmissionTests.ConvertForTest("""
            public static class Ordinary {
                public static int Run() { double[] owner = new double[2]; owner = null; return 1; }
            }
            """);
        string source = File.ReadAllText(Path.Combine(output, "Ordinary.cpp"));
        Assert.Contains("delete owner;", source, StringComparison.Ordinal);
    }

    /// <summary>An explicit Release remains destructive and never becomes a returned-alias transfer.</summary>
    [Fact]
    public void ExplicitRelease_IsNotAnAliasDetach() {
        string output = null;
        Exception failure = Record.Exception(() => output = CPPOwnershipEmissionTests.ConvertForTest(
            Fixture("double[] owner = new double[2];", "").Replace("owner = null;", "NativeOwnership.Release(ref owner);", StringComparison.Ordinal)));
        if (failure != null) { Assert.Contains("CPPOWN", failure.Message, StringComparison.Ordinal); return; }
        string source = File.ReadAllText(Path.Combine(output, "AliasFactory.cpp"));
        int start = source.IndexOf(" *alias = owner;", StringComparison.Ordinal);
        int end = source.IndexOf("return alias;", start, StringComparison.Ordinal);
        Assert.Contains("delete owner;", source[start..end], StringComparison.Ordinal);
    }

    /// <summary>Borrowed storage cannot replace an owned slot before an alias/null/return sequence.</summary>
    [Fact]
    public void BorrowEscape_StillReportsOwnershipError() {
        var compilation = OwnershipRoslynTestHelper.CreateCompilation("""
            using System;
            [AttributeUsage(AttributeTargets.Method)] public sealed class NativeOwnedReturnAttribute : Attribute { }
            public static class Sink {
                [NativeOwnedReturn] public static double[] Build(double[] borrowed) {
                    double[] owner = new double[2]; owner = borrowed;
                    double[] alias = owner; owner = null; return alias;
                }
            }
            """);
        var summaries = new CPPMethodOwnershipSummaryResolver().Resolve([compilation]);
        var result = new CPPLocalOwnershipAnalyzer().Analyze([compilation], summaries);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "CPPOWN008");
    }

    /// <summary>A conversion or declaration cleanup can throw after detach and must keep the ordinary release path.</summary>
    [Theory]
    [InlineData("public static Result Build()", "Item alias = owner;")]
    [InlineData("public static Item Build()", "using Item alias = owner;")]
    [InlineData("public static async Task<Item> Build()", "await using Item alias = owner;")]
    public void UnsafeReturnBoundary_DoesNotMatch(string signature, string declaration) {
        string source = """
            using System;
            using System.Threading.Tasks;
            [AttributeUsage(AttributeTargets.Method)] public sealed class NativeOwnedReturnAttribute : Attribute { }
            public class Item : IDisposable, IAsyncDisposable {
                public void Dispose() { }
                public ValueTask DisposeAsync() { return default; }
                public static implicit operator Result(Item item) { throw new Exception(); }
            }
            public class Result { }
            public static class Factory {
                [NativeOwnedReturn] SIGNATURE {
                    Item owner = new Item(); DECLARATION owner = null; return alias;
                }
            }
            """.Replace("SIGNATURE", signature, StringComparison.Ordinal).Replace("DECLARATION", declaration, StringComparison.Ordinal);
        // Syntax matching is deliberately conservative even before converter support for async cleanup.
        var compilation = OwnershipRoslynTestHelper.CreateCompilation(source);
        var tree = compilation.SyntaxTrees.Single();
        var assignment = tree.GetRoot().DescendantNodes().OfType<AssignmentExpressionSyntax>().Single();
        var summaries = new CPPMethodOwnershipSummaryResolver().Resolve([compilation]);
        var analysis = new CPPLocalOwnershipAnalyzer().Analyze([compilation], summaries);
        Assert.DoesNotContain(analysis.EmissionPlan.Transitions, transition =>
            transition.Kind == CPPOwnershipTransitionKind.Transfer && transition.Syntax.Span == assignment.Span);
    }

    /// <summary>Builds a source fixture using real owned-return and explicit finally cleanup contracts.</summary>
    static string Fixture(string declaration, string assignment) {
        return """
            using System;
            [AttributeUsage(AttributeTargets.Method)] public sealed class NativeOwnedReturnAttribute : Attribute { }
            public static class NativeOwnership { public static void Release<T>(ref T value) where T : class { value = null; } }
            public static class AliasFactory {
                [NativeOwnedReturn] static double[] Create() { return new double[2]; }
                [NativeOwnedReturn] public static double[] Build() {
                    DECLARATION
                    double[] other = new double[1];
                    try {
                        try { ASSIGNMENT double[] alias = owner; owner = null; return alias; }
                        finally { NativeOwnership.Release(ref other); }
                    } finally { NativeOwnership.Release(ref owner); }
                }
            }
            """.Replace("DECLARATION", declaration, StringComparison.Ordinal).Replace("ASSIGNMENT", assignment, StringComparison.Ordinal);
    }
}
