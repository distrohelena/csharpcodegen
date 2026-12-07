#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Compares the maintained browser URI decoder with the CLR oracle, including malformed escapes and exact UTF-16 preservation.</summary>
    public sealed class TypeScriptUriRuntimeTests {
        /// <summary>Ensures emitted System.Uri references resolve to the canonical runtime module rather than an undefined global.</summary>
        [Fact]
        public void RuntimeCatalogRegistersUri() {
            Assert.Contains(TypeScriptRuntimeRequirementCatalog.BaseRequirements, row => row.Name == "Uri" && row.Path == "./system/uri");
        }

        /// <summary>Exercises every one- and two-byte escape, UTF-8 boundaries, malformed sequences and raw surrogate units against System.Uri.</summary>
        [Fact]
        public void UnescapeDataStringMatchesClrOracle() => VerifyRuntime(Path.Combine(RepositoryRoot(), "cs2.ts", ".net.ts"));

        /// <summary>Verifies the real build distributes URI source, the packaged extractor emits its metadata, and the copied module executes the CLR contract.</summary>
        [Fact]
        public void PackagedRuntimeExtractsAndExecutesUri() {
            string runtime = Path.Combine(AppContext.BaseDirectory, ".net.ts");
            Assert.True(File.Exists(Path.Combine(runtime, "system", "uri.ts")), "The build output must contain the URI module through its project manifest.");
            ProcessStartInfo start = new ProcessStartInfo("node") {
                WorkingDirectory = runtime, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.Environment["NODE_PATH"] = Path.Combine(RepositoryRoot(), "cs2.ts", ".net.ts", "node_modules");
            start.ArgumentList.Add(Path.Combine(runtime, "extractor.js"));
            start.ArgumentList.Add(runtime);
            using Process extractor = Process.Start(start);
            if (extractor == null) throw new InvalidOperationException("Could not start the packaged metadata extractor.");
            string output = extractor.StandardOutput.ReadToEnd();
            string error = extractor.StandardError.ReadToEnd();
            extractor.WaitForExit();
            Assert.True(extractor.ExitCode == 0, error + output);
            string metadata = Path.Combine(runtime, "system", "uri.json");
            Assert.True(File.Exists(metadata), "The packaged extractor must emit URI metadata from the distributed source.");
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(metadata));
            JsonElement uri = document.RootElement.EnumerateArray().Single(symbol => symbol.GetProperty("name").GetString() == "Uri");
            Assert.Contains(uri.GetProperty("members").EnumerateArray(), member => member.GetProperty("name").GetString() == "UnescapeDataString"
                && member.GetProperty("returnType").GetString() == "string" && member.GetProperty("parameters").GetArrayLength() == 1);
            VerifyRuntime(runtime);
        }

        /// <summary>Resolves the real checkout containing maintained Node test tools and the canonical compiler dependency.</summary>
        static string RepositoryRoot() => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

        /// <summary>Runs the same independent CLR vectors against either the maintained source module or the actual distributed build output.</summary>
        static void VerifyRuntime(string runtime) {
            string root = RepositoryRoot();
            string fixture = Path.Combine(Path.GetTempPath(), "uri-runtime-parity.json");
            try {
                object[] rows = Inputs().Select((input, index) => OracleRow(input, index)).ToArray();
                File.WriteAllText(fixture, JsonSerializer.Serialize(rows));
                ProcessStartInfo start = new ProcessStartInfo("node") {
                    WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                start.Environment["CS2_URI_PARITY_FIXTURE"] = fixture;
                start.Environment["CS2_URI_RUNTIME_ROOT"] = runtime;
                start.ArgumentList.Add("--test");
                start.ArgumentList.Add("cs2.ts.tests/tools/uri-runtime-parity.test.cjs");
                using Process process = Process.Start(start);
                if (process == null) throw new InvalidOperationException("Could not start URI runtime parity verification.");
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.True(process.ExitCode == 0, error + output);
            } finally { File.Delete(fixture); }
        }

        /// <summary>Builds deterministic exhaustive short-byte and adversarial Unicode inputs without assuming any decoder implementation.</summary>
        static IEnumerable<string> Inputs() {
            yield return null;
            foreach (string value in new[] {
                "", "plain+plus", "a+b%20c", "%", "%2", "%zz", "%G0", "%0G", "%u0041", "%%41", "%1%41", "%41%42",
                "%25", "%252F", "%252525", "%2f%3F%23%5B%5D%40%3A", "%00", "%7F", "%80", "%FF", "%C0%AF", "%C1%BF",
                "%C2%A3", "%c2%a3", "%C2%41", "%E2%82%AC", "%E2%82", "%E2%82%41", "%E2%82%C2%A3", "%ED%A0%80", "%ed%bf%bf",
                "%EF%BF%BD", "%EF%BB%BF", "%F0%9F%92%A9", "%F4%8F%BF%BF", "%F4%90%80%80", "%F5%80%80%80", "%FE%FF",
                "a%E2x%82%ACz", "%C2%A3%C2", "%E2%25%AC", "%E2%82%AC%ff%41", "%E2%82x%AC", "%C2%G0%A3", "%2B+%2525"
            }) yield return value;
            yield return new string(new[] { (char)0xe9, (char)0x4e2d, (char)0xd83d, (char)0xde00 });
            yield return new string((char)0xd800, 1);
            yield return new string((char)0xdfff, 1);
            yield return ((char)0xd800) + "%C2%A3" + ((char)0xdc00);
            yield return "%E2%82%AC" + (char)0xe9;
            yield return new string(Enumerable.Range(0, 65536).Select(value => (char)value).ToArray());
            for (int first = 0; first < 256; first++) {
                yield return "%" + first.ToString("x2", CultureInfo.InvariantCulture);
                for (int second = 0; second < 256; second++)
                    yield return "%" + first.ToString("X2", CultureInfo.InvariantCulture) + "%" + second.ToString("x2", CultureInfo.InvariantCulture);
            }
            foreach (int point in new[] { 0x7f, 0x80, 0x7ff, 0x800, 0xd7ff, 0xe000, 0xfffe, 0xffff, 0x10000, 0x10ffff })
                yield return Escape(Encoding.UTF8.GetBytes(char.ConvertFromUtf32(point)));
            Random random = new Random(24731);
            for (int index = 0; index < 1024; index++) {
                byte[] bytes = new byte[1 + index % 12]; random.NextBytes(bytes); yield return Escape(bytes);
            }
            yield return string.Concat(Enumerable.Repeat("%E2%82%AC", 5000));
            yield return string.Concat(Enumerable.Repeat("%F0%80%80%80", 5000));
        }

        /// <summary>Encodes arbitrary bytes as escapes so the CLR chooses which sequences can decode safely.</summary>
        static string Escape(byte[] bytes) => string.Concat(bytes.Select(value => "%" + value.ToString("X2", CultureInfo.InvariantCulture)));

        /// <summary>Preserves input and output as UTF-16 units because JSON string encoding would replace lone surrogate units.</summary>
        static object OracleRow(string input, int index) {
            string output = null; string exception = null; string parameter = null;
            try { output = Uri.UnescapeDataString(input); }
            catch (ArgumentNullException error) { exception = error.GetType().Name; parameter = error.ParamName; }
            return new {
                Name = "case-" + index.ToString(CultureInfo.InvariantCulture),
                Units = input == null ? null : input.Select(unit => (int)unit).ToArray(),
                ExpectedUnits = output == null ? null : output.Select(unit => (int)unit).ToArray(),
                Exception = exception, Parameter = parameter
            };
        }
    }
}
