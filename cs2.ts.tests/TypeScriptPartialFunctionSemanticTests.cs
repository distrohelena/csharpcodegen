using System;
using System.Diagnostics;
using System.Linq;
using cs2.core;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Preserves the semantic owner of each function when one partial class spans several syntax trees.</summary>
    public sealed class TypeScriptPartialFunctionSemanticTests {
        /// <summary>Executes block and arrow functions using symbols from the file that actually declares each body.</summary>
        /// <param name="member">Valid C# partial member containing the Boolean condition.</param>
        [Theory]
        [InlineData("bool Check(bool ready) { if (!ready) return true; return false; }")]
        [InlineData("bool Check(bool ready) => !ready;")]
        public void PartialMember_UsesItsOwnSemanticTree(string member) {
            var first = CSharpSyntaxTree.ParseText("partial class C { }", path: "declaration.cs");
            var second = CSharpSyntaxTree.ParseText("partial class C { " + member + " }", path: "member.cs");
            var compilation = CSharpCompilation.Create("PartialFixture", new[] { first, second },
                new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            var method = second.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
            var owner = new ConversionClass { Name = "C", Semantic = compilation.GetSemanticModel(first) };
            var function = new ConversionFunction { Name = "Check", RawBlock = method.Body, ArrowExpression = method.ExpressionBody,
                ReturnType = VariableUtil.GetVarType("bool") };
            function.InParameters.Add(new ConversionVariable { Name = "ready", VarType = VariableUtil.GetVarType("bool") });
            owner.Functions.Add(function);
            var harness = TsProcessorTestHarness.Create(); harness.Program.Classes.Add(owner);
            string output = string.Concat(function.WriteLines(harness.Processor, harness.Program, owner));
            var start = new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add("const run=Function('ready',process.argv[1]); if(run(true)!==false || run(false)!==true)throw new Error('Partial Boolean member output changed behavior');");
            start.ArgumentList.Add(output);
            var started = Process.Start(start);
            if (started == null) throw new InvalidOperationException("Could not execute partial semantic regression.");
            using Process process = started;
            string stdout = process.StandardOutput.ReadToEnd(), stderr = process.StandardError.ReadToEnd(); process.WaitForExit();
            Assert.True(process.ExitCode == 0, stderr + stdout);
        }
        /// <summary>Infers a called partial member using that member's source file rather than the caller or merged class file.</summary>
        /// <param name="member">The target member body whose parameter symbol belongs to the first file.</param>
        [Theory]
        [InlineData("static bool Echo(bool message) { var result = message; return result; }")]
        [InlineData("static bool Echo(bool message) => message;")]
        public void PartialCallInference_UsesCalleeSemanticTree(string member) {
            var first = CSharpSyntaxTree.ParseText("partial class C { " + member + " }", path: "callee.cs");
            var second = CSharpSyntaxTree.ParseText("partial class C { static bool Check(bool ready) { return Echo(ready); } }", path: "caller.cs");
            var compilation = CSharpCompilation.Create("PartialCallFixture", new[] { first, second },
                new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            var callee = first.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
            var caller = second.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
            var owner = new ConversionClass { Name = "C", Semantic = compilation.GetSemanticModel(second) };
            var echo = new ConversionFunction { Name = "Echo", RawBlock = callee.Body, ArrowExpression = callee.ExpressionBody,
                ReturnType = VariableUtil.GetVarType("bool"), IsStatic = true };
            echo.InParameters.Add(new ConversionVariable { Name = "message", VarType = VariableUtil.GetVarType("bool") });
            var check = new ConversionFunction { Name = "Check", RawBlock = caller.Body,
                ReturnType = VariableUtil.GetVarType("bool"), IsStatic = true };
            check.InParameters.Add(new ConversionVariable { Name = "ready", VarType = VariableUtil.GetVarType("bool") });
            owner.Functions.Add(check); owner.Functions.Add(echo);
            var harness = TsProcessorTestHarness.Create(); harness.Program.Classes.Add(owner);
            string output = string.Concat(check.WriteLines(harness.Processor, harness.Program, owner));
            Assert.Contains("Echo(", output); Assert.True(echo.AsyncAnalyzed);
        }
    }
}
