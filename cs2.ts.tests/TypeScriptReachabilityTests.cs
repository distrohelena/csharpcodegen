using System.Collections.Generic;
using System.Linq;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Exercises the symbol closure that controls the final TypeScript emission.</summary>
    public sealed class TypeScriptReachabilityTests {
        /// <summary>Runs a registered generated handler from JavaScript and checks both option states.</summary>
        [Fact]
        public void EmitAndExecuteRegisteredHandler() {
            var sample = RoslynTestHelper.CreateCompilation("class Handler { int live = 7; int dead; public int Execute() => live; public int Unused() => dead; }", "Handler.cs");
            var program = new TypeScriptProgram(new cs2.core.ConversionRules());
            var context = new cs2.core.ConversionContext(program);
            foreach (var member in sample.Root.Members) cs2.core.ConversionPreProcessor.PreProcessExpression(sample.Model, context, member);
            var plan = TypeScriptReachability.Analyze(new[] { sample.Model }, new Dictionary<string,string> {
                ["M:Handler.Execute"] = "registered engine message"
            });
            var options = new TypeScriptConversionOptions();
            options.Reflection.EnableReflection = true;
            var emitter = new TypeScriptClassEmitter(new TypeScriptConversiorProcessor(), program, program, options, new cs2.ts.util.TypeScriptReflectionImportTracker(), null);
            using var full = new System.IO.StringWriter();
            emitter.EmitClass(program.Classes.Single(), new cs2.ts.util.TypeScriptOutputWriter(full));
            Assert.Contains("Unused", full.ToString());
            options.Reachability = plan;
            using var lean = new System.IO.StringWriter();
            emitter.EmitClass(program.Classes.Single(), new cs2.ts.util.TypeScriptOutputWriter(lean));
            Assert.DoesNotContain("Unused", lean.ToString());
            Assert.DoesNotContain("dead", lean.ToString());
            Assert.Equal(new[] {"F:Handler.dead", "M:Handler.Unused"}, plan.OmittedDeclarations);
            var compiler = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "../../../../cs2.ts/.net.ts/node_modules/typescript"));
            var start = new System.Diagnostics.ProcessStartInfo("node") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add("const ts=require(process.argv[1]); const js=ts.transpileModule(process.argv[2],{compilerOptions:{module:ts.ModuleKind.CommonJS,target:ts.ScriptTarget.ES2022}}).outputText;const exports={};new Function('exports','registerType',js)(exports,()=>({}));const handlers=new Map([['message',new exports.Handler()]]);if(handlers.get('message')['Execute']()!==7)throw Error('dispatch failed');");
            start.ArgumentList.Add(compiler);
            start.ArgumentList.Add(lean.ToString());
            using var process = System.Diagnostics.Process.Start(start)!;
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, error);
        }

        /// <summary>An unbound host property has a fixed key and cannot read an unrelated member.</summary>
        [Fact]
        public void UnboundNamedPropertyKeepsMatchingMembersOnly() {
            var sample = RoslynTestHelper.CreateCompilation("""
                class Receiver {
                    public int Value => 1;
                    public int Unused => 2;
                    public int Read() => missingHost.Value;
                }
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model}, new Dictionary<string,string> { ["M:Receiver.Read"] = "host" });
            Assert.Contains("P:Receiver.Value", plan.Kept.Keys);
            Assert.Contains("P:Receiver.Unused", plan.Removed);
        }

        /// <summary>A host-supplied animation frame calls only its callback and the callback can reach private members.</summary>
        [Fact]
        public void AnimationFrameCallbackDoesNotExposeTheRestOfTheType() {
            var sample = RoslynTestHelper.CreateCompilation("""
                class Clock {
                    static void Tick() {}
                    static void Unused() {}
                    public static void Run() { requestAnimationFrame(() => Tick()); }
                }
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model}, new Dictionary<string,string> { ["M:Clock.Run"] = "animation" });
            Assert.Contains("M:Clock.Tick", plan.Kept.Keys);
            Assert.Contains("M:Clock.Unused", plan.Removed);
        }

        /// <summary>Serialization traverses nested values and inherited properties on a sealed record.</summary>
        [Fact]
        public void NestedAndInheritedSerializedPropertiesRemainObservable() {
            var sample = RoslynTestHelper.CreateCompilation("""
                namespace System.Text.Json { static class JsonSerializer { public static T Deserialize<T>(string json) => default; } }
                class Parent { public int Version { get; set; } }
                sealed class Payload : Parent { public Details Child { get; set; } }
                sealed class Details { public int Value { get; set; } public static int ProcessCounter; public void Unused() {} }
                class Entry { public static Payload Read() => System.Text.Json.JsonSerializer.Deserialize<Payload>("{}"); }
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model}, new Dictionary<string,string> { ["M:Entry.Read"] = "bootstrap" });
            Assert.Contains("P:Parent.Version", plan.Dynamic.Keys);
            Assert.Contains("P:Details.Value", plan.Dynamic.Keys);
            Assert.DoesNotContain("M:Details.Unused", plan.Kept.Keys);
            Assert.Contains("F:Details.ProcessCounter", plan.Removed);
        }

        /// <summary>Late delegate binding can call an instance method using a name supplied at runtime.</summary>
        [Fact]
        public void DelegateCreatedByRuntimeNameRetainsMethodsOnPossibleReceivers() {
            var sample = RoslynTestHelper.CreateCompilation("""
                using System;
                sealed class Handler { public void Receive() {} }
                class Entry { public static Delegate Bind(string name) => Delegate.CreateDelegate(typeof(Action), new Handler(), name); }
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model}, new Dictionary<string,string> { ["M:Entry.Bind(System.String)"] = "registration" });
            Assert.Contains("M:Handler.Receive", plan.Dynamic.Keys);
            Assert.Contains("registration", plan.PathTo("M:Handler.Receive"));
        }

        /// <summary>Property enumeration observes getters but cannot invoke an unrelated method or instantiate an unrelated class.</summary>
        [Fact]
        public void ReflectionOverPropertiesPreservesOnlyObservableCandidates() {
            var sample = RoslynTestHelper.CreateCompilation("""
                using System;
                class Record { public int Value => 7; public void Unrelated() {} }
                class UnknownRecord { public int Noise => 4; }
                class Entry { public static object Read() {
                    var value = new Record();
                    return value.GetType().GetProperties()[0].GetValue(value);
                }}
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model}, new Dictionary<string,string> { ["M:Entry.Read"] = "bootstrap" });
            Assert.Contains("P:Record.Value", plan.Kept.Keys);
            Assert.Contains("M:Record.Unrelated", plan.Removed);
            Assert.Contains("T:UnknownRecord", plan.Removed);
            Assert.Contains("P:Record.Value", plan.Dynamic.Keys);
        }

        /// <summary>Collection initializers invoke Add implicitly, and a delegate passed as its argument escapes.</summary>
        [Fact]
        public void FollowsImplicitCollectionRegistrationAndCallback() {
            var sample = RoslynTestHelper.CreateCompilation("""
                using System;
                using System.Collections;
                class Handlers : IEnumerable {
                    public void Add(Action handler) { Store(handler); }
                    static void Store(Action handler) { handler(); }
                    public IEnumerator GetEnumerator() => null;
                }
                class Entry {
                    static void Receive() {}
                    public static void Run() { var handlers = new Handlers { Receive }; }
                }
                """);
            var plan = TypeScriptReachability.Analyze(new[] { sample.Model }, new Dictionary<string,string> { ["M:Entry.Run"] = "main" });
            Assert.Contains("M:Handlers.Add(System.Action)", plan.Kept.Keys);
            Assert.Contains("M:Handlers.Store(System.Action)", plan.Kept.Keys);
            Assert.Contains("M:Entry.Receive", plan.Kept.Keys);
        }

        /// <summary>Assembly activation can instantiate a type named only in external input.</summary>
        [Fact]
        public void AssemblyActivationByRuntimeNameRetainsConstructors() {
            var sample = RoslynTestHelper.CreateCompilation("""
                using System.Reflection;
                class Loaded { public Loaded() {} }
                class Entry { public static object Start(string name) => typeof(Entry).Assembly.CreateInstance(name); }
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model},
                new Dictionary<string,string> { ["M:Entry.Start(System.String)"] = "activation" });
            Assert.Contains("T:Loaded", plan.Dynamic.Keys);
            Assert.Contains("M:Loaded.#ctor", plan.Kept.Keys);
        }

        /// <summary>Static initializers are eager module effects, and constructors and instance initializers run on activation.</summary>
        [Fact]
        public void NamedActivationAndInitializationRetainSideEffects() {
            var sample = RoslynTestHelper.CreateCompilation("""
                using System;
                class Boot { public static object Run() => Activator.CreateInstance(Type.GetType("Hidden")); }
                class Hidden {
                    static int instances;
                    int stamp = Record();
                    public Hidden() { instances++; }
                    static int Record() => ++instances;
                }
                class Module {
                    static int registered = Register();
                    static int Register() => 1;
                }
                """);
            var plan = TypeScriptReachability.Analyze(new[] {sample.Model}, new Dictionary<string,string> { ["M:Boot.Run"] = "main" });
            Assert.Contains("M:Hidden.#ctor", plan.Kept.Keys);
            Assert.Contains("M:Hidden.Record", plan.Kept.Keys);
            Assert.Contains("M:Module.Register", plan.Kept.Keys);
            Assert.Contains("T:Hidden", plan.Dynamic.Keys);
        }

        /// <summary>Dictionary dispatch keeps the registered override and its field while unrelated members disappear.</summary>
        [Fact]
        public void RegisteredHandlerSurvivesWithoutRetainingDeadSiblings() {
            var sample = RoslynTestHelper.CreateCompilation("""
                using System.Collections.Generic;
                interface IHandler { int Handle(); }
                class Registered : IHandler {
                    int value = 7;
                    int unused;
                    public int Handle() => value;
                    public int NeverCalled() => unused;
                }
                class Entry {
                    public static int Run(string key) {
                        var handlers = new Dictionary<string,IHandler> { ["message"] = new Registered() };
                        return handlers[key].Handle();
                    }
                }
                """);
            Assert.DoesNotContain(sample.Compilation.GetDiagnostics(), error => error.Severity == DiagnosticSeverity.Error);
            var plan = TypeScriptReachability.Analyze(new[] { sample.Model }, new Dictionary<string,string> {
                ["M:Entry.Run(System.String)"] = "shell initialization"
            });
            Assert.Contains("M:Registered.Handle", plan.Kept.Keys);
            Assert.Contains("F:Registered.value", plan.Kept.Keys);
            Assert.Contains("M:Registered.NeverCalled", plan.Removed);
            Assert.Contains("F:Registered.unused", plan.Removed);
            Assert.Contains("M:IHandler.Handle", plan.PathTo("M:Registered.Handle"));
        }
    }
}
