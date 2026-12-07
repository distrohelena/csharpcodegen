using System.Globalization;
using cs2.cpp;
using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>
/// Compiles and executes generated C++ for the primitive Parse and TryParse methods, comparing exact bit patterns and
/// failure kinds against the real .NET invariant-culture behavior of the same calls.
/// </summary>
public sealed class CPPPrimitiveParseExecutionTests {
    /// <summary>
    /// Inputs exercised by every parse method: plain, signed, exponent, grouped, padded and symbolic numbers plus
    /// malformed text that must fail.
    /// </summary>
    static readonly string[] Inputs = {
        "0.8", "-12.5", "  3e-2 ", "1,000.25", "1.5E3", ".5", "5.", "+7", "Infinity", "-infinity", "NaN",
        "0.1", "123456789012345678901234567890", "2.2250738585072014E-308",
        "", " ", "abc", "1.2.3", "1e", "-", ".", "1,5", "12a"
    };

    /// <summary>
    /// Ensures double, float and int Parse/TryParse (with and without an invariant provider) match .NET exactly.
    /// </summary>
    [Fact]
    public void GeneratedProgram_WithPrimitiveParseCalls_MatchesDotNetBehavior() {
        using CPPOwnershipConversionOutput output = new CPPOwnershipConversionTestWorkspace().Convert(
            nameof(GeneratedProgram_WithPrimitiveParseCalls_MatchesDotNetBehavior),
            """
            using System;
            using System.Globalization;

            public static class ParseFixture {
                public static double ParseDouble(string text) {
                    return double.Parse(text, CultureInfo.InvariantCulture);
                }

                public static double ParseDoubleWithoutProvider(string text) {
                    return double.Parse(text);
                }

                public static float ParseFloat(string text) {
                    return float.Parse(text, CultureInfo.InvariantCulture);
                }

                public static int ParseInt(string text) {
                    return int.Parse(text, CultureInfo.InvariantCulture);
                }

                public static double TryParseDouble(string text) {
                    if (double.TryParse(text, out double value)) {
                        return value;
                    }

                    return -1;
                }

                public static double TryParseDoubleWithProvider(string text) {
                    double value;
                    bool parsed = double.TryParse(text, CultureInfo.InvariantCulture, out value);
                    return parsed ? value : -1;
                }

                public static float TryParseFloat(string text) {
                    return float.TryParse(text, out float value) ? value : -1f;
                }
            }
            """,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                [CPPCodegenOptionNames.UseExceptions] = "true"
            });

        string inputArray = string.Join(", ", Inputs.Select(input => "\"" + input + "\""));
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run(
            $$"""
            const char* inputs[] = { {{inputArray}} };
            auto emitDouble = [](double value) {
                if (value != value) {
                    std::cout << "NaN";
                } else {
                    uint64_t bits = 0;
                    std::memcpy(&bits, &value, sizeof(bits));
                    std::cout << bits;
                }
            };
            auto emitFloat = [](float value) {
                if (value != value) {
                    std::cout << "NaN";
                } else {
                    uint32_t bits = 0;
                    std::memcpy(&bits, &value, sizeof(bits));
                    std::cout << bits;
                }
            };
            for (const char* input : inputs) {
                std::cout << "[" << input << "]";
                try { std::cout << " pd="; emitDouble(ParseFixture::ParseDouble(input)); } catch (const FormatException* exception) { std::cout << "FormatException"; delete exception; }
                try { std::cout << " pn="; emitDouble(ParseFixture::ParseDoubleWithoutProvider(input)); } catch (const FormatException* exception) { std::cout << "FormatException"; delete exception; }
                try { std::cout << " pf="; emitFloat(ParseFixture::ParseFloat(input)); } catch (const FormatException* exception) { std::cout << "FormatException"; delete exception; }
                try { std::cout << " pi=" << ParseFixture::ParseInt(input); } catch (const FormatException* exception) { std::cout << "FormatException"; delete exception; } catch (const OverflowException* exception) { std::cout << "OverflowException"; delete exception; }
                std::cout << " td="; emitDouble(ParseFixture::TryParseDouble(input));
                std::cout << " tp="; emitDouble(ParseFixture::TryParseDoubleWithProvider(input));
                std::cout << " tf="; emitFloat(ParseFixture::TryParseFloat(input));
                std::cout << "\n";
            }
            """);

        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput + Environment.NewLine + File.ReadAllText(Path.Combine(output.OutputPath, "ParseFixture.cpp")));
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput);

        string[] expectedLines = Inputs.Select(ExpectedLine).ToArray();
        string[] actualLines = result.ProgramOutput.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(expectedLines, actualLines);
    }

    /// <summary>
    /// Builds the line the generated program must print for one input, using the real .NET methods.
    /// </summary>
    /// <param name="input">Input text.</param>
    /// <returns>Expected output line.</returns>
    static string ExpectedLine(string input) {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        string parseDouble = Capture(() => FormatDouble(double.Parse(input, invariant)));
        string parseDoubleWithoutProvider = parseDouble;
        string parseFloat = Capture(() => FormatFloat(float.Parse(input, invariant)));
        string parseInt = Capture(() => int.Parse(input, invariant).ToString(invariant));
        string tryDouble = FormatDouble(double.TryParse(input, NumberStyles.Float | NumberStyles.AllowThousands, invariant, out double doubleValue) ? doubleValue : -1);
        string tryFloat = FormatFloat(float.TryParse(input, NumberStyles.Float | NumberStyles.AllowThousands, invariant, out float floatValue) ? floatValue : -1f);
        return $"[{input}] pd={parseDouble} pn={parseDoubleWithoutProvider} pf={parseFloat} pi={parseInt} td={tryDouble} tp={tryDouble} tf={tryFloat}";
    }

    /// <summary>
    /// Runs one parse and reports either its formatted value or the exception type name.
    /// </summary>
    /// <param name="parse">Parse operation to run.</param>
    /// <returns>Formatted value or exception name.</returns>
    static string Capture(Func<string> parse) {
        try {
            return parse();
        } catch (FormatException) {
            return "FormatException";
        } catch (OverflowException) {
            return "OverflowException";
        }
    }

    /// <summary>
    /// Formats a double as its raw bit pattern, or NaN, matching the generated program.
    /// </summary>
    /// <param name="value">Value to format.</param>
    /// <returns>Bit pattern text.</returns>
    static string FormatDouble(double value) {
        return double.IsNaN(value) ? "NaN" : ((ulong)BitConverter.DoubleToInt64Bits(value)).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Formats a float as its raw bit pattern, or NaN, matching the generated program.
    /// </summary>
    /// <param name="value">Value to format.</param>
    /// <returns>Bit pattern text.</returns>
    static string FormatFloat(float value) {
        return float.IsNaN(value) ? "NaN" : ((uint)BitConverter.SingleToInt32Bits(value)).ToString(CultureInfo.InvariantCulture);
    }
}
