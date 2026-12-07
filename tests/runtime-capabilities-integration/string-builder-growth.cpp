#include "runtime/native_string.hpp"
#include <cstdio>
#include <cstdlib>
#include <chrono>

class StringBuilder;
/// <summary>Verifies linear append work and exact cached Unicode lengths in the native runtime.</summary>
class StringBuilderGrowthTests {
    /// <summary>Compares the cached UTF16 count against an independent full scan.</summary>
    static void Check(const StringBuilder& builder);
public:
    /// <summary>Total scan work requested through whole-string length queries.</summary>
    static inline size_t Bytes = 0;
    /// <summary>Preserves the real length result while measuring full-prefix scan work.</summary>
    static int32_t Length(const HeCppString& value) { Bytes += value.size(); return he_cpp_string_length(value); }
    /// <summary>Runs growth, append-boundary and mutation regressions without initializing a UI.</summary>
    static int Run();
};
#define he_cpp_string_length(value) StringBuilderGrowthTests::Length(value)
#include "system/text/string-builder.hpp"
#undef he_cpp_string_length

#if defined(HE_CPP_TEST_HOST)
namespace he_cpp_custom {
/// <summary>Reports exception-free runtime failures to the standalone test runner.</summary>
[[noreturn]] void Fail(const char* message) { std::fprintf(stderr, "%s\n", message); std::abort(); }
}
#endif

void StringBuilderGrowthTests::Check(const StringBuilder& builder) {
    if (builder.get_Length() != he_cpp_string_length(builder.ToString())) { std::fprintf(stderr,"Incorrect cached UTF16 length\n"); std::exit(1); }
}

int StringBuilderGrowthTests::Run() {
        StringBuilder builder;
        const HeCppString fragment("{\"x\":12.5,\"y\":23.5,\"pressure\":1},");
        const auto start = std::chrono::steady_clock::now();
        for (int i=0;i<4096;++i) { builder.Append(fragment); }
        const auto micros = std::chrono::duration_cast<std::chrono::microseconds>(std::chrono::steady_clock::now()-start).count();
        Check(builder);
        std::printf("4096 appends: %lld us, full-length scan bytes=%llu, output=%d\n",static_cast<long long>(micros),static_cast<unsigned long long>(StringBuilderGrowthTests::Bytes),builder.get_Length());
        if (StringBuilderGrowthTests::Bytes > 4096 * (fragment.size()+16)) { std::fprintf(stderr,"FAIL: append rescans the growing prefix\n"); return 1; }
        builder.Append(static_cast<char16_t>(0xd83d)); Check(builder);
        builder.Append(static_cast<char16_t>(0xde00)); Check(builder);
        builder.Append(HeCppString(static_cast<char16_t>(0xd83d))); Check(builder);
        builder.Append(HeCppString(static_cast<char16_t>(0xde00))); Check(builder);
        builder.Append(static_cast<char16_t>(0)); Check(builder);
        builder.Append(HeCppString(nullptr)); Check(builder);
        builder.Append(static_cast<const char*>(nullptr)); Check(builder);
        builder.AppendLine(); Check(builder);
        builder.AppendLine("name"); Check(builder);
        builder.AppendLine(HeCppString("unicode\xc3\xa3")); Check(builder);
        builder.Append(-123); builder.Append(4294967295u); builder.Append(1234567890123LL); Check(builder);
        for (unsigned int byte : {0xf0u,0x9fu,0x98u,0x80u,0xc3u,0xa3u,0xffu}) { builder.Append(static_cast<char>(byte)); Check(builder); }
        for (int i=0;i<30;++i) { builder.Append(static_cast<char>(0x80)); Check(builder); }
#if HE_CPP_USE_STD_STRING
        builder.Append(std::string_view("\xf0\x9f",2)); Check(builder);
        builder.Append(std::string_view("\x98\x80",2)); Check(builder);
        builder.AppendLine(std::string_view("a\0b",3)); Check(builder);
#endif
        builder.set_Length(3); Check(builder); builder.set_Length(10); Check(builder);
        builder.set_Chars(1,static_cast<char16_t>(0x0100)); Check(builder);
        unsigned int seed=17;
        for(int trial=0;trial<200;++trial) {
            StringBuilder bytes;
            for(int part=0;part<100;++part) { seed=seed*1664525u+1013904223u; bytes.Append(static_cast<char>(seed>>24)); Check(bytes); }
        }
        std::puts("PASS: linear builder growth and Unicode/byte boundary lengths"); return 0;
}
/// <summary>Runs builder regressions without an engine or a graphical window.</summary>
int main() { return StringBuilderGrowthTests::Run(); }
