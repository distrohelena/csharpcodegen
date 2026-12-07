using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Compiles generic interface calls across a reference-assembly boundary.</summary>
public sealed class CPPExternalGenericReferenceTests {
    /// <summary>Imported generic arguments preserve asset pointers, integer values and native strings under both runtime metadata modes.</summary>
    /// <param name="metadata">Loads native runtime mappings used by official conversion.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExternalGenericInterface_PreservesArgumentRepresentations(bool metadata) {
        string root = OperatingSystem.IsMacOS() ? "/tmp/helengine/gevo/macos/tests/external-generic-reference"
            : Path.Combine(AppContext.BaseDirectory, "tests", "external-generic-reference");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        try {
            string producer = Path.Combine(root, "Producer");
            string consumer = Path.Combine(root, "Consumer");
            string output = Path.Combine(root, "generated");
            Directory.CreateDirectory(producer);
            Directory.CreateDirectory(consumer);
            string source = """
                using cs2.attributes;
                namespace EngineGeneric {
                    public interface IContentProcessor<T> { [NativeOwnedReturn] T Read(); }
                    public sealed class Asset { public int Value = 41; }
                    public sealed class AssetProcessor : IContentProcessor<Asset> {
                        public Asset Read() { return new Asset(); }
                    }
                    public sealed class IntegerProcessor : IContentProcessor<int> {
                        public int Read() { return 7; }
                    }
                    public sealed class StringProcessor : IContentProcessor<string> {
                        public string Read() { return "asset"; }
                    }
                }
                """;
            File.WriteAllText(Path.Combine(producer, "Producer.cs"), source);
            string producerProject = Path.Combine(producer, "Producer.csproj");
            File.WriteAllText(producerProject, CreateProject(""));
            string producerOutput = Path.Combine(root, "producer-native");
            Convert(producerProject, producerOutput, metadata);
            BuildReferenceAssembly(producerProject, Path.Combine(producer, "assembly"));
            string consumerProject = Path.Combine(consumer, "Consumer.csproj");
            File.WriteAllText(consumerProject, CreateProject("<Reference Include=\"Producer\"><HintPath>../Producer/assembly/Producer.dll</HintPath></Reference>"));
            File.WriteAllText(Path.Combine(consumer, "ContentReader.cs"), """
                using EngineGeneric;
                public static class ContentReader {
                    public static Asset ReadAsset() {
                        IContentProcessor<Asset> processor = new AssetProcessor();
                        return processor.Read();
                    }
                    public static int ReadInteger() {
                        IContentProcessor<int> processor = new IntegerProcessor();
                        return processor.Read();
                    }
                    public static string ReadString() {
                        IContentProcessor<string> processor = new StringProcessor();
                        return processor.Read();
                    }
                }
                """);
            Convert(consumerProject, output, metadata);
            foreach (string type in new[] { "Asset", "AssetProcessor", "IntegerProcessor", "StringProcessor", "IContentProcessor_1" }) {
                foreach (string extension in new[] { ".hpp", ".cpp" }) {
                    File.Copy(Path.Combine(producerOutput, type + extension), Path.Combine(output, type + extension));
                }
            }
            CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output).Run("""
                auto* asset = ContentReader::ReadAsset();
                if (asset == nullptr || asset->Value != 41) return 1;
                delete asset;
                if (ContentReader::ReadInteger() != 7) return 2;
                if (ContentReader::ReadString() != HeCppString("asset")) return 3;
                return 0;
                """, """
                #include "Asset.cpp"
                #include "AssetProcessor.cpp"
                #include "IntegerProcessor.cpp"
                #include "StringProcessor.cpp"
                """);
            Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
            Assert.True(result.ProgramExitCode == 0, result.ProgramOutput);
        } finally {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Creates a minimal project whose assembly references remain external to conversion.</summary>
    /// <param name="reference">Optional reference assembly XML.</param>
    /// <returns>An SDK project targeting the installed framework.</returns>
    static string CreateProject(string reference) {
        return "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net9.0</TargetFramework><Nullable>disable</Nullable></PropertyGroup><ItemGroup>"
            + reference + "<Reference Include=\"cs2.attributes\"><HintPath>" + typeof(cs2.attributes.NativeOwnedReturnAttribute).Assembly.Location
            + "</HintPath></Reference></ItemGroup></Project>";
    }

    /// <summary>Builds the producer with SDK reference assemblies so imported symbols match the consumer framework.</summary>
    /// <param name="project">Producer project whose declared contract becomes assembly metadata.</param>
    /// <param name="output">Reused assembly output directory.</param>
    static void BuildReferenceAssembly(string project, string output) {
        System.Diagnostics.ProcessStartInfo start = new("dotnet") {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add("build");
        start.ArgumentList.Add(project);
        start.ArgumentList.Add("--output");
        start.ArgumentList.Add(output);
        start.ArgumentList.Add("--verbosity");
        start.ArgumentList.Add("quiet");
        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("The SDK producer build did not start.");
        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
        Task<string> standardError = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, standardOutput.GetAwaiter().GetResult() + standardError.GetAwaiter().GetResult());
    }

    /// <summary>Runs the actual converter into a reused producer and consumer native fixture.</summary>
    /// <param name="project">SDK project loaded by Roslyn.</param>
    /// <param name="output">Native output containing both assemblies' headers.</param>
    /// <param name="metadata">Whether native runtime mappings participate.</param>
    static void Convert(string project, string output, bool metadata) {
        CPPConversionOptions options = CPPConversionOptions.CreateDefault();
        options.LoadNativeRuntimeMetadata = metadata;
        CPPCodeConverter converter = new CPPCodeConverter(new CPPConversionRules(), options);
        converter.AddCsproj(project);
        converter.WriteOutput(output);
    }
}
