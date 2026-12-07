using cs2.cpp.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace cs2.cpp.tests;

/// <summary>Analyzes the real engine registration declaration so its caller-owned registry cannot cross an unclassified native boundary.</summary>
public sealed class CPPRegistryNativeBoundaryTests {
    /// <summary>The production registration hook borrows the owned factory local only for the synchronous registration call.</summary>
    [Fact]
    public void Analyze_ActualGeneratedRegistrationBoundary_PreservesCallerOwnedRegistry() {
        string source = File.ReadAllText(ResolveRegistrySourcePath());
        MethodDeclarationSyntax declaration = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.Text == "RegisterGeneratedRuntimeComponentDeserializers");
        CSharpCompilation compilation = OwnershipRoslynTestHelper.CreateCompilation("""
            using System;
            [AttributeUsage(AttributeTargets.Method)]
            public sealed class NativeFreeFunctionAttribute : Attribute {
                public NativeFreeFunctionAttribute(string name, string include) { }
            }
            [AttributeUsage(AttributeTargets.Parameter)]
            public sealed class NativeNoEscapeAttribute : Attribute { }
            public sealed class RuntimeComponentRegistry {
            """ + declaration.ToFullString() + """
                public static RuntimeComponentRegistry Create() {
                    RuntimeComponentRegistry registry = new RuntimeComponentRegistry();
                    RegisterGeneratedRuntimeComponentDeserializers(registry);
                    return registry;
                }
            }
            """);
        Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        CPPMethodOwnershipSummaryResolution summaries = new CPPMethodOwnershipSummaryResolver().Resolve([compilation]);
        CPPOwnershipAnalysisResult analysis = new CPPLocalOwnershipAnalyzer().Analyze([compilation], summaries);
        Assert.DoesNotContain(analysis.Diagnostics, diagnostic => diagnostic.Code == "CPPOWN001");
    }

    /// <summary>Locates the actual vendored engine declaration from this test source without exporting or copying the checkout.</summary>
    /// <param name="callerFilePath">Compiler-provided source location inside the codegen checkout.</param>
    /// <returns>The source-owned registry file whose native lifetime contract is analyzed.</returns>
    static string ResolveRegistrySourcePath([System.Runtime.CompilerServices.CallerFilePath] string callerFilePath = "") {
        string engine = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(callerFilePath), "..", "..", ".."));
        string path = Path.Combine(engine, "helengine.core", "scene", "runtime", "RuntimeComponentRegistry.cs");
        if (!File.Exists(path)) {
            throw new FileNotFoundException("The registry boundary regression requires the actual enclosing engine checkout.", path);
        }
        return path;
    }
}
