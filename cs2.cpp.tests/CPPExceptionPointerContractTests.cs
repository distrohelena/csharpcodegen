using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Exercises the owned-pointer exception ABI across generated catches and native runtime failures.</summary>
public sealed class CPPExceptionPointerContractTests {
    /// <summary>Requires filesystem and generated failures to share typed catches, preserve pointers and release every owned exception.</summary>
    [Fact]
    public void RuntimeFailuresAndGeneratedThrowsShareOwnedPointerCatches() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("CSHARPCODEGEN_TEST_ARTIFACT_ROOT") ?? Path.GetTempPath(), "exception-contract");
        Directory.CreateDirectory(root);
        string project = Path.Combine(root, "Fixture.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>disable</Nullable></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(root, "Fixture.cs"), """
            using System;
            using System.IO;
            namespace helengine {
                public static class NativeOwnership { public static void Delete<T>(T value) where T : class {} }
            }
            public static class ExceptionFixture {
                public static string Missing(string path) {
                    try { using FileStream input = File.OpenRead(path); return "unexpected success"; }
                    catch (FileNotFoundException error) { try { return error.Message; } finally { helengine.NativeOwnership.Delete(error); } }
                }
                public static string Malformed() {
                    try { throw new FormatException("invalid UI document"); }
                    catch (Exception error) { try { return error.Message; } finally { helengine.NativeOwnership.Delete(error); } }
                }
            }
            """);
        CPPConversionOptions options = CPPConversionOptions.CreateDefault();
        options.LoadNativeRuntimeMetadata = false;
        options.PlatformOptionValues = new Dictionary<string, string> { [CPPCodegenOptionNames.UseExceptions] = "true" };
        CPPCodeConverter converter = new(new CPPConversionRules(), options);
        converter.AddCsproj(project);
        string output = Path.Combine(root, "generated");
        converter.WriteOutput(output);
        Assert.False(converter.Report.HasErrors, string.Join("\n", converter.Report.Diagnostics.Select(d => d.Message)));
        string missing = Path.Combine(root, "missing.heui");
        Assert.False(File.Exists(missing));
        string literal = missing.Replace("\\", "\\\\").Replace("\"", "\\\"");
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output).Run($$"""
            const auto checkGenerated = [&]() {
                if (ExceptionFixture::Missing(HeCppString("{{literal}}")) == HeCppString("unexpected success")) return 1;
                if (ExceptionFixture::Malformed() != HeCppString("invalid UI document")) return 2;
                return 0;
            };
            try { if (checkGenerated() != 0) return 3; }
            catch (Exception* error) { delete error; return 4; }
            catch (const Exception&) { return 5; }
            const auto baseline = ProbeAllocations;
            for (int iteration = 0; iteration < 20; ++iteration) {
                if (checkGenerated() != 0) return 6;
                bool caught = false;
                try { he_cpp_raise(TrackedException()); }
                catch (Exception* error) { caught = dynamic_cast<TrackedException*>(error) != nullptr; delete error; }
                if (!caught || TrackedException::Live != 0) return 7;
                auto* original = new TrackedException();
                try { he_cpp_raise(original); }
                catch (Exception* error) { if (error != original) { delete error; delete original; return 8; } delete error; }
                if (TrackedException::Live != 0) return 9;
                original = new TrackedException();
                try {
                    try { he_cpp_raise_value<int>(original); }
                    catch (Exception* error) { if (error != original) return 10; throw; }
                } catch (Exception* error) { if (error != original) return 11; delete error; }
                if (TrackedException::Live != 0) return 12;
                try { he_cpp_raise_value<int>(TrackedException()); }
                catch (TrackedException* error) { delete error; }
                if (TrackedException::Live != 0) return 13;
            }
            if (ProbeAllocations != baseline) return 14;
            std::cout << "PASS: runtime and generated pointer catches, subtype, identity, rethrow and zero live-allocation delta.\n";
            """, """
            #include <cstdlib>
            #include <new>
            #include <cstddef>
            static std::size_t ProbeAllocations = 0;
            void* operator new(std::size_t size) { void* value = std::malloc(size ? size : 1); if (!value) throw std::bad_alloc(); ++ProbeAllocations; return value; }
            void operator delete(void* value) noexcept { if (value) { --ProbeAllocations; std::free(value); } }
            void* operator new[](std::size_t size) { return ::operator new(size); }
            void operator delete[](void* value) noexcept { ::operator delete(value); }
            void operator delete(void* value, std::size_t) noexcept { ::operator delete(value); }
            void operator delete[](void* value, std::size_t) noexcept { ::operator delete(value); }
            #include "runtime/native_exceptions.hpp"
            struct TrackedException : FormatException {
                static inline int Live = 0;
                TrackedException() { ++Live; }
                TrackedException(const TrackedException& other) : FormatException(other) { ++Live; }
                ~TrackedException() override { --Live; }
            };
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, $"Native exit {result.ProgramExitCode}: {result.ProgramOutput}");
    }

    /// <summary>Ensures fatal-only profiles still invoke the non-returning failure hook instead of throwing a catchable pointer.</summary>
    [Fact]
    public void FatalProfileKeepsNonReturningFailurePolicy() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("CSHARPCODEGEN_TEST_ARTIFACT_ROOT") ?? Path.GetTempPath(), "exception-contract");
        Directory.CreateDirectory(root);
        string project = Path.Combine(root, "Fixture.csproj");
        File.WriteAllText(project, """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        File.WriteAllText(Path.Combine(root, "Fixture.cs"), """public static class ExceptionFixture { public static void Fail() { throw new System.FormatException("fatal"); } }""");
        CPPConversionOptions options = CPPConversionOptions.CreateDefault();
        options.LoadNativeRuntimeMetadata = false;
        options.PlatformOptionValues = new Dictionary<string, string> { [CPPCodegenOptionNames.UseExceptions] = "false" };
        CPPCodeConverter converter = new(new CPPConversionRules(), options);
        converter.AddCsproj(project);
        string output = Path.Combine(root, "generated"); converter.WriteOutput(output);
        Assert.False(converter.Report.HasErrors, string.Join(Environment.NewLine, converter.Report.Diagnostics.Select(d => d.Message)));
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output).Run("""
            std::signal(SIGABRT, [](int) { std::_Exit(37); });
            try { he_cpp_raise(FormatException("fatal")); }
            catch (Exception* error) { delete error; return 39; }
            return 40;
            """, """
            #include <csignal>
            #include <cstdlib>
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 37, $"Fatal native exit {result.ProgramExitCode}: {result.ProgramOutput}");
    }
}