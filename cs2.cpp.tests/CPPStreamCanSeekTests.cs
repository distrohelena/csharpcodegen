using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Executes the generated Stream.CanSeek getter through both existing virtual capability outcomes.</summary>
public sealed class CPPStreamCanSeekTests {
    /// <summary>Preserves managed true/false behavior and const base access without adding a virtual getter slot.</summary>
    [Fact]
    public void ManagedCanSeekGetterDelegatesToExistingVirtualCapability() {
        const string source="""
            using System.IO;
            public static class StreamCapabilityFixture {
                public static int Read(Stream stream)=>stream.CanSeek?1:0;
            }
            """;
        long expected=CPPManagedSnippetRunner.Run(source+"""
            public sealed class NonSeekableMemoryStream:System.IO.MemoryStream {
                public override bool CanSeek=>false;
            }
            public static class ManagedReference {
                public static long Run() {
                    using var yes=new System.IO.MemoryStream();
                    using var no=new NonSeekableMemoryStream();
                    return StreamCapabilityFixture.Read(yes)*10+StreamCapabilityFixture.Read(no);
                }
            }
            ""","ManagedReference","Run");
        string root=Path.Combine(Environment.GetEnvironmentVariable("CSHARPCODEGEN_TEST_TEMP_ROOT")??Path.GetTempPath(),"canseek-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string project=Path.Combine(root,"Fixture.csproj");
        File.WriteAllText(project,"""
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup></Project>
            """);
        File.WriteAllText(Path.Combine(root,"Fixture.cs"),source);
        CPPConversionOptions options=CPPConversionOptions.CreateDefault();options.LoadNativeRuntimeMetadata=false;options.WriteConversionReport=true;
        CPPCodeConverter converter=new CPPCodeConverter(new CPPConversionRules(),options);
        converter.AddCsproj(project);
        string output=Path.Combine(root,"generated");converter.WriteOutput(output);
        Assert.False(converter.Report.HasErrors,string.Join("\n",converter.Report.Diagnostics));
        Assert.Contains("stream->get_CanSeek()",File.ReadAllText(Path.Combine(output,"StreamCapabilityFixture.cpp")));
        CPPGeneratedProgramResult result=new CPPGeneratedProgramRunner(output).Run("""
            ProbeStream yes(true),no(false);
            Stream* first=&yes;Stream* second=&no;
            const Stream* constFirst=&yes;const Stream* constSecond=&no;
            const int actual=StreamCapabilityFixture::Read(first)*10+StreamCapabilityFixture::Read(second);
            if(!constFirst->get_CanSeek()||constSecond->get_CanSeek())return 1;
            if(yes.Calls!=2||no.Calls!=2)return 2;
            std::cout<<actual;return 0;
            ""","""
            #include <type_traits>
            #include "system/io/stream.hpp"
            static_assert(std::is_same_v<decltype(&Stream::get_CanSeek),bool(Stream::*)() const>);
            class ProbeStream final:public Stream {
                bool Seekable;
            public:
                mutable int Calls=0;
                explicit ProbeStream(bool value):Seekable(value){}
                bool CanSeek()const override{++Calls;return Seekable;}
                bool CanRead()const override{return false;}
                bool CanWrite()const override{return false;}
                size_t Read(uint8_t*,size_t,size_t)override{return 0;}
                void Write(const uint8_t*,size_t,size_t)override{}
                size_t Seek(int64_t,SeekOrigin)override{return 0;}
                void SetLength(size_t)override{}
                size_t Length()const override{return 0;}
                size_t Position()const override{return 0;}
                void SetPosition(size_t)override{}
                void InternalReserve(size_t)override{}
                void InternalWriteByte(uint8_t)override{}
                int InternalReadByte()override{return -1;}
            };
            """);
        Assert.True(result.CompilerExitCode==0,result.CompilerOutput);
        Assert.True(result.ProgramExitCode==0,result.ProgramOutput+result.ProgramExitCode);
        Assert.Equal(expected.ToString(System.Globalization.CultureInfo.InvariantCulture),result.ProgramOutput.Trim());
    }
}
