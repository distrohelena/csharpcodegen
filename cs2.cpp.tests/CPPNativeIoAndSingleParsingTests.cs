using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Executes generated framework I/O and invariant fixed-float contracts against native runtime templates.</summary>
public sealed class CPPNativeIoAndSingleParsingTests {
    /// <summary>Managed Stream property accessors delegate to the native virtual stream implementations.</summary>
    [Fact]
    public void GeneratedStreamProperties_PreserveVirtualReadAndSeekBehavior() {
        CPPCompileValidationRegressionTests.ConversionOutput output = CPPCompileValidationRegressionTests.RunConversion("""
            public static class StreamPropertyFixture {
                public static long Inspect(System.IO.Stream stream) {
                    if (!stream.CanRead || !stream.CanWrite || !stream.CanSeek) return -1;
                    long position = stream.Position;
                    stream.Position = position + 2;
                    return stream.Length - stream.Position;
                }
            }
            """);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run("""
            MemoryStream stream;
            stream.SetLength(8);
            stream.SetPosition(1);
            if (StreamPropertyFixture::Inspect(&stream) != 5 || stream.Position() != 3) return 1;
            return 0;
            """, "#include \"system/io/memory-stream.hpp\"");
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput);
    }

    /// <summary>Framework malformed-data exceptions preserve the native catch type and managed diagnostic.</summary>
    [Fact]
    public void GeneratedInvalidDataException_UsesTheTypedNativeContract() {
        CPPCompileValidationRegressionTests.ConversionOutput output = CPPCompileValidationRegressionTests.RunConversion("""
            public static class InvalidDataFixture {
                public static void Fail() { throw new System.IO.InvalidDataException("Invalid native data."); }
            }
            """, useExceptions: true);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run("""
            bool caught = false;
            try { InvalidDataFixture::Fail(); }
            catch (InvalidDataException* error) { delete error; caught = true; }
            return caught ? 0 : 1;
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput);
    }

    /// <summary>Invariant parsing preserves inline out declarations and named overload arguments through native emission.</summary>
    [Fact]
    public void GeneratedInvariantSingleTryParse_PreservesOutDeclarationsAndNamedArguments() {
        CPPCompileValidationRegressionTests.ConversionOutput output = CPPCompileValidationRegressionTests.RunConversion("""
            public static class SingleOutFixture {
                public static float Inline(string text) {
                    if (!float.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float value)) return -1f;
                    return value;
                }
                public static float Named(string text) {
                    float value;
                    return float.TryParse(result: out value, provider: System.Globalization.CultureInfo.InvariantCulture,
                        style: System.Globalization.NumberStyles.Float, s: text) ? value : -1f;
                }
            }
            """);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run("""
            if (SingleOutFixture::Inline(HeCppString("1.25")) != 1.25f) return 1;
            if (SingleOutFixture::Inline(HeCppString("invalid")) != -1.0f) return 2;
            if (SingleOutFixture::Named(HeCppString("+2.5")) != 2.5f) return 3;
            if (SingleOutFixture::Named(HeCppString("invalid")) != -1.0f) return 4;
            return 0;
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput);
    }

    /// <summary>Generated invariant Single parsing matches the running .NET oracle, including signed zero, ranges, whitespace and nonfinite tokens.</summary>
    [Fact]
    public void GeneratedInvariantSingleTryParse_MatchesManagedOracle() {
        CPPCompileValidationRegressionTests.ConversionOutput output = CPPCompileValidationRegressionTests.RunConversion("""
            public static class SingleParsingFixture {
                public static bool Parse(string text, out float value) {
                    return float.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out value);
                }
            }
            """);
        string[] inputs = {
            "", "0", "-0", "+0", " \t+1.25e2\r\n", ".5", "1.", "1e-3", "3.4028235e38",
            "3.5e38", "-3.5e38", "1e5000", "-1e5000", "1e-5000", "-1e-5000",
            "1.401298464324817e-45", "7.006492321624085e-46", "1.1754943508222875e-38",
            "NaN", "nan", "NAN", "+NaN", "-NaN", "Infinity", "infinity", "+Infinity", "-Infinity",
            "INF", "-inf", "nan(payload)", "1,25", "1,000", "1.0junk", "1e", "  ", "0x1p2",
            "\u00a01.5\u00a0", "\u00a0NaN\u00a0", "1\0", "1\0junk"
        };
        List<string> statements = new() { "float parsed = 123.0f;" };
        List<string> oracle = new();
        for (int index = 0; index < inputs.Length; index++) {
            string input = inputs[index];
            bool expected = float.TryParse(input, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value);
            oracle.Add(System.Text.Json.JsonSerializer.Serialize(input) + "\t" + expected + "\t0x"
                + BitConverter.SingleToUInt32Bits(value).ToString("x8", System.Globalization.CultureInfo.InvariantCulture));
            string bytes = string.Join(", ", System.Text.Encoding.UTF8.GetBytes(input)
                .Select(character => "static_cast<char>(" + character.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"));
            string text = "HeCppString(std::initializer_list<char>{" + bytes + "})";
            statements.Add("if (SingleParsingFixture::Parse__out1(" + text + ", parsed) != "
                + (expected ? "true" : "false") + ") return " + (index * 2 + 1) + ";");
            statements.Add(float.IsNaN(value)
                ? "if (!Number::IsNaN(parsed)) return " + (index * 2 + 2) + ";"
                : "if (std::bit_cast<uint32_t>(parsed) != " + BitConverter.SingleToUInt32Bits(value)
                    .ToString(System.Globalization.CultureInfo.InvariantCulture) + "u) return " + (index * 2 + 2) + ";");
        }
        File.WriteAllLines(Path.Combine(output.OutputPath, "single-parse-oracle.txt"), oracle);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run(
            string.Join(Environment.NewLine, statements), "#include <bit>\n#include <initializer_list>");
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, "Native oracle case exit " + result.ProgramExitCode + ": " + result.ProgramOutput);
    }
}
