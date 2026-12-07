using cs2.cpp.tests.TestHelpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace cs2.cpp.tests;

/// <summary>Checks that closed same-instance cleanup helpers prove owned-member release on every normal exit.</summary>
public sealed class CPPOwnedMemberPrivateCleanupTests {
    /// <summary>The actual Dispose-to-Stop lifecycle shape releases after conditional native calls, including calls that may throw.</summary>
    /// <param name="disposeBody">Same-instance cleanup call used by the public disposal boundary.</param>
    [Theory]
    [InlineData("Stop();")]
    [InlineData("this.Stop();")]
    [InlineData("StopThroughSecond();")]
    [InlineData("NoOp(); Stop(); NoOp();")]
    public void Validate_PrivateStopReleasesOnEveryNormalExit_Succeeds(string disposeBody) {
        CPPOwnershipAnalysisResult result = Analyze(disposeBody, """
            if (Environment != 0) { NativeApi.Destroy(Environment); Environment = 0; }
            if (Bound) { NativeApi.Clear(); Bound = false; }
            NativeOwnership.DisposeAndRelease(ref Stored);
            """, "");
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Code == "CPPOWN007");
    }

    /// <summary>Conditional release, replacement, recursion, another receiver and open dispatch cannot prove this member was released by Dispose.</summary>
    /// <param name="disposeBody">Disposal call whose receiver and control flow are validated.</param>
    /// <param name="stopBody">Candidate helper body analyzed with an initially live owner.</param>
    /// <param name="visibility">Helper accessibility determining whether its target is closed.</param>
    [Theory]
    [InlineData("Stop();", "if (Enabled) NativeOwnership.DisposeAndRelease(ref Stored);", "")]
    [InlineData("Stop();", "if (Enabled) return; NativeOwnership.DisposeAndRelease(ref Stored);", "")]
    [InlineData("Stop();", "NativeOwnership.DisposeAndRelease(ref Stored); Stored = new object();", "")]
    [InlineData("Stop();", "NativeOwnership.DisposeAndRelease(ref Stored); Reset();", "")]
    [InlineData("Other.Stop();", "NativeOwnership.DisposeAndRelease(ref Stored);", "")]
    [InlineData("Stop();", "NativeOwnership.DisposeAndRelease(ref Other.Stored);", "")]
    [InlineData("Stop();", "Stop();", "")]
    [InlineData("Stop();", "Stop(); NativeOwnership.DisposeAndRelease(ref Stored);", "")]
    [InlineData("Stop();", "Again();", "")]
    [InlineData("if (Enabled) Stop();", "NativeOwnership.DisposeAndRelease(ref Stored);", "")]
    [InlineData("Stop();", "NativeOwnership.DisposeAndRelease(ref Stored);", "public")]
    [InlineData("Stop();", "NativeOwnership.DisposeAndRelease(ref Stored);", "protected virtual")]
    public void Validate_IncompleteOrUnclosedHelper_ReportsDisposeCPPOWN007(string disposeBody, string stopBody, string visibility) {
        CPPOwnershipAnalysisResult result = Analyze(disposeBody, stopBody, visibility);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "CPPOWN007" && diagnostic.SourceMemberName == "Dispose");
    }

    /// <summary>Runs the real ownership passes on an actual-shaped private cleanup lifecycle with no annotated escape or release suppression.</summary>
    /// <param name="disposeBody">Body of the public Dispose method.</param>
    /// <param name="stopBody">Body of the private or deliberately unclosed cleanup helper.</param>
    /// <param name="visibility">Explicit accessibility used by negative dispatch cases.</param>
    /// <returns>Normal local and member ownership diagnostics.</returns>
    static CPPOwnershipAnalysisResult Analyze(string disposeBody, string stopBody, string visibility) {
        CSharpCompilation compilation = OwnershipRoslynTestHelper.CreateCompilation($$"""
            using System;
            [AttributeUsage(AttributeTargets.Field)]
            public sealed class NativeOwnedMemberAttribute : Attribute { }
            public static class NativeOwnership {
                public static void DisposeAndRelease<T>(ref T value) where T : class { }
            }
            public static class NativeApi {
                public static void Destroy(int value) { throw new NotSupportedException(); }
                public static void Clear() { throw new NotSupportedException(); }
            }
            public class Consumer : IDisposable {
                [NativeOwnedMember] object Stored;
                Consumer Other;
                bool Enabled;
                bool Bound;
                int Environment;
                public Consumer() { Stored = new object(); }
                public void Dispose() { {{disposeBody}} }
                {{visibility}} void Stop() { {{stopBody}} }
                void StopThroughSecond() { Stop(); }
                void NoOp() { Bound = false; }
                void Reset() { if (Stored != null) throw new InvalidOperationException(); Stored = new object(); }
                void Again() { Stop(); NativeOwnership.DisposeAndRelease(ref Stored); }
            }
            """);
        Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        CPPMethodOwnershipSummaryResolution summaries = new CPPMethodOwnershipSummaryResolver().Resolve([compilation]);
        return new CPPLocalOwnershipAnalyzer().Analyze([compilation], summaries);
    }
}
