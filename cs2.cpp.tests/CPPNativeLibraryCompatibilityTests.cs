using System.Globalization;
using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Executes generated native library boundaries used by document parsing, preview text and library actions.</summary>
public sealed class CPPNativeLibraryCompatibilityTests {
    /// <summary>Checks explicit binary64 Float parsing against CLR bits, reset values and nonfinite results.</summary>
    [Fact]
    public void InvariantDoubleFloatStyle_MatchesClrBinary64() {
        string output = ConvertFixture("""
            using System.Globalization;
            public static class LibraryFixture {
                public static bool Parse(string text, out double value) {
                    return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
                }
            }
            """);
        string[] inputs = ["0.1", "1.0000000000000002", "-0", "  +3e-2 ", "1,000.25", "1,5", ".5", "5.", "1e", "", "NaN", "+NaN", "-NaN", "infinity", "-Infinity", "1e9999", "-1e-9999", "2.2250738585072014e-308", "4.9406564584124654e-324", "\u00a0NaN\u00a0", "\u00a01.5\u00a0", "1.5\0\0", "1.5\0 ", new string('1', 600)];
        List<string> statements = new();
        for (int index = 0; index < inputs.Length; index++) {
            bool parsed = double.TryParse(inputs[index], NumberStyles.Float, CultureInfo.InvariantCulture, out double value);
            string literal = string.Concat(inputs[index].Select(unit => "\\x" + ((int)unit).ToString("X4", CultureInfo.InvariantCulture)));
            statements.Add($"{{ double value = 73; bool parsed = LibraryFixture::Parse__out1(HeCppString(u\"{literal}\", {inputs[index].Length}), value); if (parsed != {(parsed ? "true" : "false")}) return {index + 1}; " +
                (double.IsNaN(value) ? $"if (value == value) return {index + 101};" : $"uint64_t bits = 0; std::memcpy(&bits, &value, 8); if (bits != {BitConverter.DoubleToUInt64Bits(value)}ULL) return {index + 101};") + " }");
        }
        VerifyProgram(output, string.Join("\n", statements));
    }

    /// <summary>Checks framework FormatException construction, pointer catches and message access in generated code.</summary>
    [Fact]
    public void FormatException_ThrowCatchRetainsMessage() {
        string output = ConvertFixture("""
            public static class LibraryFixture {
                public static string Fail() {
                    try { throw new System.FormatException("invalid document"); }
                    catch (System.FormatException error) { return error.Message; }
                }
            }
            """);
        VerifyProgram(output, "if (LibraryFixture::Fail() != HeCppString(\"invalid document\")) return 1;");
    }

    /// <summary>Ensures static helper calls bind an instance method group to its original receiver.</summary>
    [Fact]
    public void StaticHelperActionArgument_BindsInstanceMethod() {
        string output = ConvertFixture("""
            using System;
            public class LibraryFixture {
                public int Count;
                void OnClick() { Count++; }
                static void Button(string label, Action action, int width = 2) { action(); }
                public void Build() { Button("Back", OnClick, 3); }
            }
            """);
        VerifyProgram(output, "LibraryFixture first; LibraryFixture second; first.Build(); first.Build(); second.Build(); if (first.Count != 2 || second.Count != 1) return 1;");
    }

    /// <summary>Preserves getter/receiver/right/setter evaluation order for string property concatenation.</summary>
    [Fact]
    public void StringPropertyAppend_UsesAccessorsOnceInClrOrder() {
        string output = ConvertFixture("""
            public class LibraryFixture {
                string Value = "A";
                public int Trace;
                public string Text { get { Trace = Trace * 10 + 2; return Value; } set { Trace = Trace * 10 + 4; Value = value; } }
                LibraryFixture Receiver() { Trace = Trace * 10 + 1; return this; }
                string Right() { Trace = Trace * 10 + 3; return "B"; }
                public string Append() { return Receiver().Text += Right(); }
            }
            """);
        VerifyProgram(output, "LibraryFixture value; if (value.Append() != HeCppString(\"AB\") || value.Trace != 1234) return 1;");
    }

    /// <summary>Checks portable ordinal casing, supplementary letters, surrogate slices and ordering against CLR.</summary>
    [Fact]
    public void OrdinalIgnoreCaseSearchAndSort_MatchClrUnicode() {
        string output = ConvertFixture("""
            using System;
            public static class LibraryFixture {
                public static int Find(string text, string query) { return text.IndexOf(query, StringComparison.OrdinalIgnoreCase); }
                public static int Compare(string text, string query) { return string.Compare(text, query, StringComparison.OrdinalIgnoreCase); }
                public static bool Equal(string text, string query) { return string.Equals(text, query, StringComparison.OrdinalIgnoreCase); }
                public static bool Prefix(string text, string query) { return text.StartsWith(query, StringComparison.OrdinalIgnoreCase); }
                public static bool Suffix(string text, string query) { return text.EndsWith(query, StringComparison.OrdinalIgnoreCase); }
            }
            """);
        string[] texts = ["A\u00e7\u00e3o", "a\u00e7\u00e3o", "CAF\u00c9", "\u00c9cole", "\u00e9COLE", "\u03a3\u03c2\u03c3", "\u0416\u0443\u043a", "\u0436\u0423\u041a", "I", "i", "\u0131", "\u0130", "s", "\u017f", "K", "\u212a", "\u00df", "SS", "\U0001f600\U00010400z", "\U00010428", "\uD801", "\uDC28", "\0a", "", "\u6f22\u5b57"];
        List<string> statements = new();
        int id = 0;
        foreach (string text in texts) {
            foreach (string query in texts) {
                id++;
                string left = NativeLiteral(text), right = NativeLiteral(query);
                int expectedIndex = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                int expectedOrder = Math.Sign(string.Compare(text, query, StringComparison.OrdinalIgnoreCase));
                statements.Add($"{{ const auto left = {left}; const auto right = {right}; if (LibraryFixture::Find(left, right) != {expectedIndex}) return {id}; int order = LibraryFixture::Compare(left, right); if ((order > 0) - (order < 0) != {expectedOrder}) return {id + 1000}; if (LibraryFixture::Equal(left, right) != {(text.Equals(query, StringComparison.OrdinalIgnoreCase) ? "true" : "false")}) return {id + 2000}; if (LibraryFixture::Prefix(left, right) != {(text.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? "true" : "false")}) return {id + 3000}; if (LibraryFixture::Suffix(left, right) != {(text.EndsWith(query, StringComparison.OrdinalIgnoreCase) ? "true" : "false")}) return {id + 4000}; }}");
            }
        }
        ulong expectedHash = 14695981039346656037UL;
        for (uint point = 0; point <= 0x10ffff; point++) {
            uint folded = point;
            if (System.Text.Rune.IsValid(point)) {
                System.Text.Rune value = new(point), upper = System.Text.Rune.ToUpperInvariant(value);
                if (string.Equals(value.ToString(), upper.ToString(), StringComparison.OrdinalIgnoreCase)) { folded = (uint)upper.Value; }
            }
            expectedHash = unchecked((expectedHash ^ folded) * 1099511628211UL);
        }
        statements.Add($"{{ uint64_t hash = 14695981039346656037ULL; for (uint32_t point = 0; point <= 0x10ffff; ++point) hash = (hash ^ HeCppOrdinalCase::Upper(point)) * 1099511628211ULL; if (hash != {expectedHash}ULL) return 9000; }}");
        VerifyProgram(output, string.Join("\n", statements));
    }

    /// <summary>Emits exact UTF16 input units without source encoding or embedded-NUL ambiguity.</summary>
    /// <param name="value">CLR string to pass into the generated native method.</param>
    /// <returns>Native managed string constructor expression.</returns>
    static string NativeLiteral(string value) {
        string units = string.Concat(value.Select(unit => "\\x" + ((int)unit).ToString("X4", CultureInfo.InvariantCulture)));
        return $"HeCppString(u\"{units}\", {value.Length})";
    }

    /// <summary>Writes one fixed test fixture and uses the production converter without native metadata dependencies.</summary>
    /// <param name="source">Managed code whose observable native behavior is exercised.</param>
    /// <returns>Fixed output path overwritten by every test in this nonparallel test class.</returns>
    static string ConvertFixture(string source) {
        string root = Path.Combine(Environment.GetEnvironmentVariable("CSHARPCODEGEN_TEST_ARTIFACT_ROOT") ?? Path.GetTempPath(), "native-library-compatibility");
        Directory.CreateDirectory(root);
        string project = Path.Combine(root, "Fixture.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>disable</Nullable></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(root, "Fixture.cs"), source);
        CPPConversionOptions options = CPPConversionOptions.CreateDefault();
        options.LoadNativeRuntimeMetadata = false;
        options.PlatformOptionValues = new Dictionary<string, string> { [CPPCodegenOptionNames.UseExceptions] = "true" };
        CPPCodeConverter converter = new(new CPPConversionRules(), options);
        converter.AddCsproj(project);
        string output = Path.Combine(root, "generated");
        if (Directory.Exists(output)) { Directory.Delete(output, true); }
        converter.WriteOutput(output);
        Assert.False(converter.Report.HasErrors, string.Join("\n", converter.Report.Diagnostics.Select(diagnostic => diagnostic.Message)));
        return output;
    }

    /// <summary>Compiles emitted C++ and verifies the executed program succeeds, surfacing both compiler and runtime failures.</summary>
    /// <param name="output">Generated native output directory.</param>
    /// <param name="body">Independent native assertions run by the compiled executable.</param>
    static void VerifyProgram(string output, string body) {
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output).Run(body);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, $"Native exit {result.ProgramExitCode}: {result.ProgramOutput}");
    }
}
