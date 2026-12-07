using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Checks that CLR object construction emits a real JavaScript object constructor, including target-typed syntax.</summary>
    public sealed class TypeScriptObjectCreationTests {
        /// <summary>Executes repeated emitted construction and requires fresh reference identities.</summary>
        [Theory]
        [InlineData("new object()")]
        [InlineData("new System.Object()")]
        [InlineData("new()")]
        public void SystemObjectConstruction_CreatesDistinctRuntimeObjects(string expression) {
            var compilation = RoslynTestHelper.CreateCompilation("class C { object M() => " + expression + "; }");
            Assert.DoesNotContain(compilation.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            var creation = compilation.Root.DescendantNodes().OfType<ExpressionSyntax>().Single(node => node is ObjectCreationExpressionSyntax || node is ImplicitObjectCreationExpressionSyntax);
            var harness = TsProcessorTestHarness.Create();
            TsProcessorTestHarness.PushClassAndFunction(harness.Context);
            var lines = new List<string>();
            harness.Processor.ProcessExpression(compilation.Model, harness.Context, creation, lines);
            var start = new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add("const create=()=>" + string.Concat(lines) + "; const left=create(),right=create();if(typeof left!=='object'||left===null||left===right)throw new Error('Construction did not create fresh objects');");
            using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start object construction regression.");
            string output = process.StandardOutput.ReadToEnd(), error = process.StandardError.ReadToEnd(); process.WaitForExit();
            Assert.True(process.ExitCode == 0, error + output);
        }
    }
}
