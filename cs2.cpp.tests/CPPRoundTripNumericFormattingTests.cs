using System.Globalization;
using System.Text;
using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Verifies canonical managed round-trip formatting through actual generated primitive calls and native execution.</summary>
public sealed class CPPRoundTripNumericFormattingTests {
    /// <summary>Matches both text and finite IEEE bits, including subnormals, signed zero and notation boundaries.</summary>
    [Fact]
    public void GeneratedDoubleAndSingleRoundTripMatchesManagedCanonicalText() {
        using CPPOwnershipConversionOutput output = new CPPOwnershipConversionTestWorkspace().Convert(
            nameof(GeneratedDoubleAndSingleRoundTripMatchesManagedCanonicalText), """
            using System.Globalization;
            public sealed class RoundTripFixture {
                public string Double(double value, string format) { return value.ToString(format, CultureInfo.InvariantCulture); }
                public string Single(float value, string format) { return value.ToString(format, CultureInfo.InvariantCulture); }
            }
            """);
        StringBuilder body = new StringBuilder("""
            RoundTripFixture fixture;
            try {
            """);
        double[] doubles = [0d, -0d, 0.1, 0.15, 0.2, 0.3, 1d/3, Math.PI, double.Epsilon, double.MaxValue, double.MinValue,
            double.PositiveInfinity, double.NegativeInfinity, double.NaN, 1e-5, 1e-4, 1e15, 1e16, 1e17,
            BitConverter.Int64BitsToDouble(0x0010000000000000), BitConverter.Int64BitsToDouble(0x000fffffffffffff),
            Math.BitIncrement(1), Math.BitDecrement(1), Math.BitIncrement(1e16), Math.BitDecrement(1e16)];
        float[] singles = [0f, -0f, 0.1f, 0.15f, 1f/3, float.Epsilon, float.MaxValue, float.MinValue,
            float.PositiveInfinity, float.NegativeInfinity, float.NaN, 1e-5f, 1e-4f, 1e7f, 1e8f, 1e9f,
            BitConverter.Int32BitsToSingle(0x00800000), BitConverter.Int32BitsToSingle(0x007fffff), float.BitIncrement(1), float.BitDecrement(1)];
        foreach (double value in doubles) AppendDoubleCase(body, value);
        foreach (float value in singles) AppendSingleCase(body, value);
        Random random = new Random(7129);
        for (int index = 0; index < 200; ++index) {
            AppendDoubleCase(body, BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue)));
            AppendSingleCase(body, BitConverter.Int32BitsToSingle(unchecked((int)random.NextInt64())));
        }
        body.AppendLine("""
            } catch (const std::exception* error) { std::cerr << (error ? error->what() : "null exception") << '\n'; delete error; return 90; }
              catch (const std::exception& error) { std::cerr << error.what() << '\n'; return 91; }
            std::cout << "canonical round-trip formatting passed\n";
            """);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run(body.ToString(), "#include <cstring>\n#include <cstdlib>\n#include <cmath>");
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, $"Native exit={result.ProgramExitCode}: {result.ProgramOutput}");
    }

    /// <summary>Emits one binary64 vector with its canonical managed spelling and an independent native parse-bit check.</summary>
    static void AppendDoubleCase(StringBuilder body, double value) {
        string bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value)).ToString("X16", CultureInfo.InvariantCulture);
        body.AppendLine($$"""
            { uint64_t bits=0x{{bits}}ULL; double value; std::memcpy(&value,&bits,sizeof(value));
              auto text=fixture.Double(value,"R");
              if(text!="{{value.ToString("R", CultureInfo.InvariantCulture)}}") { std::cerr<<"double {{bits}} got="<<text.c_str()<<'\n'; return 10; }
              if(fixture.Double(value,"r")!="{{value.ToString("r", CultureInfo.InvariantCulture)}}" || fixture.Double(value,"R2")!=text) return 11;
              if(std::isfinite(value)) { double parsed=std::strtod(text.c_str(),nullptr); if(std::memcmp(&parsed,&value,sizeof(value))!=0) return 12; }
            }
            """);
    }

    /// <summary>Ensures binary32 is shortened in its own precision rather than widened to a binary64 decimal spelling.</summary>
    static void AppendSingleCase(StringBuilder body, float value) {
        string bits = unchecked((uint)BitConverter.SingleToInt32Bits(value)).ToString("X8", CultureInfo.InvariantCulture);
        body.AppendLine($$"""
            { uint32_t bits=0x{{bits}}u; float value; std::memcpy(&value,&bits,sizeof(value));
              auto text=fixture.Single(value,"R");
              if(text!="{{value.ToString("R", CultureInfo.InvariantCulture)}}") { std::cerr<<"single {{bits}} got="<<text.c_str()<<'\n'; return 20; }
              if(fixture.Single(value,"r")!="{{value.ToString("r", CultureInfo.InvariantCulture)}}" || fixture.Single(value,"R2")!=text) return 21;
              if(std::isfinite(value)) { float parsed=std::strtof(text.c_str(),nullptr); if(std::memcmp(&parsed,&value,sizeof(value))!=0) return 22; }
            }
            """);
    }
}
