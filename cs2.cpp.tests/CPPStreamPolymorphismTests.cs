using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Compiles and executes target-typed stream branches against their native runtime contracts.</summary>
public sealed class CPPStreamPolymorphismTests {
    /// <summary>Checks lazy sibling construction, byte-array initialization and virtual managed stream properties.</summary>
    [Fact]
    public void TargetTypedStreamBranchesExecuteThroughBaseProperties() {
        string root = Environment.GetEnvironmentVariable("CSHARPCODEGEN_TEST_ARTIFACT_ROOT")
            ?? Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "builds", "csharpcodegen", "streams"));
        string output = Path.Combine(root, "generated"); Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "Fixture.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup></Project>
            """);
        File.WriteAllText(Path.Combine(root, "Fixture.cs"), """
            using System.IO;
            public class Fixture {
                public static int Check(bool memory, string path) {
                    using Stream stream = memory ? new MemoryStream(new byte[] { 7, 8, 9 }) : new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                    long length = stream.Length; long position = stream.Position;
                    stream.Position = 1;
                    return (int)(length * 100 + position * 10 + stream.ReadByte());
                }
                public static Stream Select(bool memory, string path) {
                    return memory ? new MemoryStream(new byte[] { 1, 2 }) : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                }
            }
            """);
        CPPConversionOptions options = CPPConversionOptions.CreateDefault();
        options.LoadNativeRuntimeMetadata = false; options.RuntimeProfile.UseExceptions = true;
        CPPCodeConverter converter = new(new CPPConversionRules(), options);
        converter.AddCsproj(Path.Combine(root, "Fixture.csproj")); converter.WriteOutput(output);
        string generated = File.ReadAllText(Path.Combine(output, "Fixture.cpp"));
        Assert.Contains("static_cast<Stream*>(", generated);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output).Run("""
            if (Fixture::Check(true, "missing-file.bin") != 308) return 1;
            {
                FileStream file("stream-fixture.bin", FileMode::Create, FileAccess::Write, FileShare::ReadWrite);
                file.WriteByte(3); file.WriteByte(4); file.WriteByte(5); file.WriteByte(6); file.Close();
            }
            if (Fixture::Check(false, "stream-fixture.bin") != 404) return 2;
            Stream* memory = Fixture::Select(true, "missing-file.bin");
            if (memory->get_Length() != 2 || memory->get_Position() != 0) return 3;
            memory->set_Position(1); memory->WriteByte(42);
            if (memory->get_Position() != 2 || memory->get_Length() != 2) return 4;
            delete memory;
            Stream* file = Fixture::Select(false, "stream-fixture.bin");
            if (file->get_Length() != 4 || file->get_Position() != 0) return 5;
            delete file;
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput + " exit=" + result.ProgramExitCode);
    }
}
