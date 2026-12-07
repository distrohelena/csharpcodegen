using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using cs2.core;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Executes logical and relational pattern output with null, boundaries, precedence and side effects.</summary>
    public sealed class TypeScriptLogicalPatternTests {
        /// <summary>Checks real emitted JavaScript against explicit C# pattern outcomes without installing dependencies.</summary>
        /// <param name="expression">Pattern expression whose operand is evaluated once.</param>
        /// <param name="valueType">Native operand type used for semantic analysis.</param>
        /// <param name="cases">JavaScript inputs and expected Boolean outcomes.</param>
        [Theory]
        [InlineData("value is > 0 and <= 10", "int?", "[[null,false],[-1,false],[0,false],[1,true],[10,true],[11,false],[NaN,false]]")]
        [InlineData("value is not (> 0 and <= 10)", "int?", "[[null,true],[undefined,true],[0,true],[1,false],[10,false],[11,true]]")]
        [InlineData("value is < 0 or > 10", "int?", "[[null,false],[0,false],[-1,true],[10,false],[11,true]]")]
        [InlineData("value is (< 0 or > 10) and not 99", "int?", "[[null,false],[-1,true],[1,false],[11,true],[99,false]]")]
        [InlineData("value is > 30 or > 10 and < 20", "int?", "[[null,false],[0,false],[15,true],[25,false],[40,true]]")]
        [InlineData("value is (> 30 or > 10) and < 20", "int?", "[[null,false],[15,true],[25,false],[40,false]]")]
        [InlineData("value is 1 or 2 and not 3", "int?", "[[null,false],[1,true],[2,true],[3,false]]")]
        [InlineData("value is not (\"activity\" or \"cancel\")", "string", "[[null,true],['activity',false],['cancel',false],['admin',true]]")]
        [InlineData("value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-'", "char?", "[[null,false],['a',true],['z',true],['A',true],['Z',true],['-',true],['[',false],['?',false]]")]
        [InlineData("read() is > 0 and <= 10", "int?", "[[null,false],[1,true],[11,false]]")]
        public void LogicalPattern_PreservesRuntimeSemantics(string expression, string valueType, string cases) {
            string source = "class C { bool M(" + valueType + " value, System.Func<" + valueType + "> read) { return " + expression + "; } }";
            string output = Emit(source);
            Execute(output, cases, expression.Contains("read()"));
        }

        /// <summary>Refuses declaration bindings nested under logical patterns until their flow scope can be represented correctly.</summary>
        [Theory]
        [InlineData("value is int number and > 0")]
        public void LogicalPattern_WithDeclarationBinding_FailsClosed(string expression) {
            Assert.Throws<NotSupportedException>(() => Emit("class C { bool M(object value) { return " + expression + "; } }"));
        }

        /// <summary>Refuses boxed numeric tests whose CLR numeric type cannot be distinguished after JavaScript number erasure.</summary>
        [Fact]
        public void RelationalPattern_WithBoxedObjectInput_FailsClosed() {
            Assert.Throws<NotSupportedException>(() => Emit("class C { bool M(object value) { return value is > 0; } }"));
        }

        /// <summary>Converts one semantically valid pattern using the production expression emitter.</summary>
        static string Emit(string source) {
            var compilation = RoslynTestHelper.CreateCompilation(source);
            Assert.DoesNotContain(compilation.Compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            var pattern = compilation.Root.DescendantNodes().OfType<IsPatternExpressionSyntax>().Single();
            var harness = TsProcessorTestHarness.Create();
            TsProcessorTestHarness.PushClassAndFunction(harness.Context, returnType: VariableUtil.GetVarType("bool"));
            var lines = new List<string>();
            harness.Processor.ProcessExpression(compilation.Model, harness.Context, pattern, lines);
            return string.Concat(lines);
        }

        /// <summary>Type-checks and executes the emitted expression using an existing TypeScript package and Node VM.</summary>
        static void Execute(string expression, string cases, bool readsOperand) {
            string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
            var start = new ProcessStartInfo("node") {
                WorkingDirectory = Path.Combine(root, "cs2.ts", ".net.ts"), UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add("const ts=require('typescript'); const source='function run(value:any,read:()=>any):boolean{return '+process.argv[1]+';}'; const options={strict:true,types:[],target:ts.ScriptTarget.ES2020}; const host=ts.createCompilerHost(options); const original=host.getSourceFile.bind(host); host.getSourceFile=(name,version,onError)=>name==='logical-pattern.ts'?ts.createSourceFile(name,source,version,true):original(name,version,onError); const diagnostics=ts.getPreEmitDiagnostics(ts.createProgram(['logical-pattern.ts'],options,host)); if(diagnostics.length)throw new Error(ts.formatDiagnostics(diagnostics,{getCurrentDirectory:()=>'',getCanonicalFileName:x=>x,getNewLine:()=>String.fromCharCode(10)})); const js=ts.transpileModule(source,{compilerOptions:options}).outputText; const run=require('node:vm').runInNewContext(js+';run'); const cases=require('node:vm').runInNewContext(process.argv[2]); for(const [value,expected] of cases){let reads=0;const actual=run(value,()=>{reads++;return value;});if(actual!==expected)throw new Error('Pattern result '+String(value)+': '+actual+' expected '+expected);if(reads!==Number(process.argv[3]))throw new Error('Pattern operand evaluated '+reads+' times');}");
            start.ArgumentList.Add(expression); start.ArgumentList.Add(cases); start.ArgumentList.Add(readsOperand ? "1" : "0");
            var started = Process.Start(start);
            if (started == null) throw new InvalidOperationException("Could not start logical pattern regression.");
            using Process process = started;
            string output = process.StandardOutput.ReadToEnd(), error = process.StandardError.ReadToEnd(); process.WaitForExit();
            Assert.True(process.ExitCode == 0, error + output);
        }
    }
}
