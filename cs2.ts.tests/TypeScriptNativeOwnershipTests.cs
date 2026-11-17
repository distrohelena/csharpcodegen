using System;
using System.Collections.Generic;
using System.Linq;
using cs2.core;
using cs2.ts.tests.TestHelpers;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Checks native-ownership lowering preserves observable managed disposal and ref storage updates.</summary>
    public sealed class TypeScriptNativeOwnershipTests {
        /// <summary>Minimal contract independent of the engine checkout, resolved by its exact semantic type name.</summary>
        const string Contract = "namespace helengine { static class NativeOwnership { public static void Release<T>(ref T value) where T:class {} public static void Delete<T>(T value) where T:class {} public static void DetachOwned<T>(T value) where T:class {} public static void DisposeAndRelease<T>(ref T value) where T:class,System.IDisposable {} public static void DisposeAndDelete<T>(T value) where T:class,System.IDisposable {} public static void DeleteItemsAndRelease<T>(ref T[] value) where T:class {} public static void DisposeItemsAndRelease<T>(ref T[] value) where T:class,System.IDisposable {} } }";

        /// <summary>Scalar and array release must clear caller storage, not an ordinary copied parameter.</summary>
        [Theory]
        [InlineData("Release")]
        [InlineData("DeleteItemsAndRelease")]
        public void ReleaseClearsCallerStorage(string operation) {
            string output = ConvertInvocation("class C { void M(object[] value) { helengine.NativeOwnership." + operation + "(ref value); } }");
            Assert.Equal("(value = null!)", output);
        }

        /// <summary>Disposal evaluates its value once, disposes first, and then clears the referenced owner.</summary>
        [Fact]
        public void DisposeAndReleaseClearsOwnerAfterDisposal() {
            string output = ConvertInvocation("class C { System.IDisposable value; void M() { helengine.NativeOwnership.DisposeAndRelease(ref this.value); } }");
            Assert.Contains(" = this.value;", output);
            Assert.Contains(".dispose();", output);
            Assert.Contains("this.value = null!;", output);
            Assert.True(output.IndexOf(".dispose();", StringComparison.Ordinal) < output.IndexOf("this.value = null!", StringComparison.Ordinal));
        }

        /// <summary>Partially populated reference arrays must skip null elements and release the caller's array.</summary>
        [Fact]
        public void DisposeItemsHandlesNullSlotsAndClearsArray() {
            string output = ConvertInvocation("class C { void M(System.IDisposable[] values) { helengine.NativeOwnership.DisposeItemsAndRelease(ref values); } }");
            Assert.Contains("for (let __ownedIndex", output);
            Assert.Contains(" < values.length;", output);
            Assert.Contains(" = values[__ownedIndex", output);
            Assert.Contains(" != null)", output);
            Assert.Contains("values = null!;", output);
        }

        /// <summary>Managed delete-only intrinsics retain argument side effects without attempting manual JS reclamation.</summary>
        [Theory]
        [InlineData("Delete")]
        [InlineData("DetachOwned")]
        public void DeleteOnlyEvaluatesItsArgument(string operation) {
            string output = ConvertInvocation("class C { object Get() => new object(); void M() { helengine.NativeOwnership." + operation + "(Get()); } }");
            Assert.Contains("void (", output);
            Assert.Contains("Get()", output);
            Assert.DoesNotContain("dispose", output);
        }

        /// <summary>Value disposal retains its caller's reference while disposing the evaluated object.</summary>
        [Fact]
        public void DisposeAndDeleteDoesNotClearStorage() {
            string output = ConvertInvocation("class C { void M(System.IDisposable value) { helengine.NativeOwnership.DisposeAndDelete(value); } }");
            Assert.Contains(".dispose();", output);
            Assert.DoesNotContain("value = null", output);
        }

        /// <summary>Rejects ref expressions whose receiver/index would otherwise be evaluated more than once.</summary>
        [Fact]
        public void RefArrayElementRequiresExplicitSupport() {
            Assert.Throws<NotSupportedException>(() => ConvertInvocation("class C { void M(object[] values) { helengine.NativeOwnership.Release(ref values[0]); } }"));
        }

        /// <summary>Ref parameters, ref locals and ref-return properties cannot masquerade as direct storage.</summary>
        [Theory]
        [InlineData("class C { void M(ref object value) { helengine.NativeOwnership.Release(ref value); } }")]
        [InlineData("class C { void M(object[] values) { ref object value = ref values[0]; helengine.NativeOwnership.Release(ref value); } }")]
        [InlineData("class C { object field; ref object Value => ref field; void M() { helengine.NativeOwnership.Release(ref this.Value); } }")]
        public void RefAliasesAreRejected(string source) {
            Assert.Throws<NotSupportedException>(() => ConvertInvocation(source));
        }

        /// <summary>Converts the ownership invocation with the real Roslyn symbol and processor harness.</summary>
        static string ConvertInvocation(string body) {
            var compilation = RoslynTestHelper.CreateCompilation(Contract + body);
            var invocation = compilation.Root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .First(node => node.Expression.ToString().StartsWith("helengine.NativeOwnership.", StringComparison.Ordinal));
            var harness = TsProcessorTestHarness.Create();
            TsProcessorTestHarness.PushClassAndFunction(harness.Context);
            var lines = new List<string>();
            harness.Processor.ProcessExpression(compilation.Model, harness.Context, invocation, lines);
            return TsProcessorTestHarness.JoinLines(lines);
        }
    }
}
