using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Executes generated buffer swaps with early returns and explicit final cleanup.</summary>
public sealed class CPPOwnedLocalSwapCompilationTests {
    /// <summary>Verifies both allocations survive pointer permutation and their guards remain valid through finally.</summary>
    [Fact]
    public void OwnedArraySwapExecutesWithoutReplacementDeletion() {
        var output = CPPCompileValidationRegressionTests.RunConversion("""
            public static class NativeOwnership {
                public static void Release<T>(ref T value) where T : class { value = null; }
            }
            public class Fixture {
                public static int Run(int count) {
                    int[] first = new int[2]; int[] second = new int[2];
                    try {
                        first[0] = 1; second[0] = 2;
                        for (int i = 0; i < count; i++) {
                            int[] temporary = first; first = second; second = temporary;
                        }
                        return first[0] * 10 + second[0];
                    } finally {
                        NativeOwnership.Release(ref first); NativeOwnership.Release(ref second);
                    }
                }
            }
            """, useExceptions: true);
        Assert.DoesNotContain("__reassignValue", File.ReadAllText(Path.Combine(output.OutputPath, "Fixture.cpp")));
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run("""
            if (Fixture::Run(0) != 12) return 1;
            if (Fixture::Run(1) != 21) return 2;
            if (Fixture::Run(2) != 12) return 3;
            if (Fixture::Run(999) != 21) return 4;
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput + " exit=" + result.ProgramExitCode);
    }
}
