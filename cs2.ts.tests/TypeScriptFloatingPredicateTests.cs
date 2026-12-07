using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Checks CLR floating-point classification against JavaScript without coercion or repeated argument evaluation.</summary>
    public sealed class TypeScriptFloatingPredicateTests {
        /// <summary>Executes special values and a side-effecting numeric argument using the emitted production expression.</summary>
        [Theory]
        [InlineData("double", "IsNaN", "[[NaN,true],[Infinity,false],[-Infinity,false],[0,false],[1,false]]")]
        [InlineData("double", "IsInfinity", "[[NaN,false],[Infinity,true],[-Infinity,true],[0,false],[1,false]]")]
        [InlineData("float", "IsNaN", "[[NaN,true],[Infinity,false],[-Infinity,false],[0,false],[1,false]]")]
        [InlineData("float", "IsInfinity", "[[NaN,false],[Infinity,true],[-Infinity,true],[0,false],[1,false]]")]
        public void Classification_PreservesSpecialValuesAndSingleEvaluation(string type, string method, string cases) {
            var compilation = RoslynTestHelper.CreateCompilation("class C { bool M(System.Func<" + type + "> read) => " + type + "." + method + "(read()); }");
            Assert.DoesNotContain(compilation.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            var invocation = compilation.Root.DescendantNodes().OfType<InvocationExpressionSyntax>().First();
            var harness = TsProcessorTestHarness.Create();
            TsProcessorTestHarness.PushClassAndFunction(harness.Context);
            var lines = new List<string>();
            harness.Processor.ProcessExpression(compilation.Model, harness.Context, invocation, lines);
            var start = new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add("const check=read=>" + string.Concat(lines) + ";for(const [value,expected] of " + cases + "){let reads=0;const result=check(()=>{reads++;return value;});if(result!==expected||reads!==1)throw new Error('Wrong classification or repeated evaluation: '+String(value));}");
            using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start floating classification regression.");
            string output = process.StandardOutput.ReadToEnd(), error = process.StandardError.ReadToEnd(); process.WaitForExit();
            Assert.True(process.ExitCode == 0, error + output);
        }
    }
}
