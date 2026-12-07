using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using cs2.core;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Retains original failures while attaching one precise source context and excluding cancellation from error reporting.</summary>
    public sealed class TypeScriptEmissionContextTests {
        /// <summary>Unsupported syntax keeps its original exception type and inner exception while gaining source coordinates.</summary>
        [Fact]
        public void UnsupportedExpression_RetainsOriginalExceptionAndSourceContext() {
            var compilation = RoslynTestHelper.CreateCompilation("class C { bool M(object value) { return value is int matched and > 0; } }", "diagnostic.cs");
            var pattern = compilation.Root.DescendantNodes().OfType<IsPatternExpressionSyntax>().Single();
            var harness = TsProcessorTestHarness.Create();
            TsProcessorTestHarness.PushClassAndFunction(harness.Context, className: "C", functionName: "M");
            var error = Assert.Throws<NotSupportedException>(() => harness.Processor.ProcessExpression(compilation.Model, harness.Context, pattern, new List<string>()));
            Assert.Null(error.InnerException);
            string context = Assert.IsType<string>(error.Data["cs2.ts.emission_context"]);
            Assert.Contains("C.M", context); Assert.Contains("diagnostic.cs", context); Assert.Contains("IsPatternExpression", context);
        }

        /// <summary>Cancellation never becomes an emission error or receives error-context metadata.</summary>
        [Fact]
        public void Cancellation_IsNotReportedAsEmissionError() {
            var compilation = RoslynTestHelper.CreateCompilation("class C { int M() => 1; }", "cancel.cs");
            var expression = compilation.Root.DescendantNodes().OfType<LiteralExpressionSyntax>().Single();
            var report = typeof(TypeScriptFunction).GetMethod("ReportEmissionFailure", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(report);
            var cancelled = new OperationCanceledException();
            report.Invoke(null, new object[] { cancelled, new ConversionClass { Name = "C" },
                new ConversionFunction { Name = "M" }, expression, compilation.Model });
            Assert.Empty(cancelled.Data);
        }
    }
}
