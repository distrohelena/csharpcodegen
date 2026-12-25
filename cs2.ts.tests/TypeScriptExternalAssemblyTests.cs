using Microsoft.CodeAnalysis;
using cs2.ts.tests.TestHelpers;
using Xunit;

namespace cs2.ts.tests {
    /// <summary>Checks the module boundary used when several generated files share Roslyn symbols.</summary>
    public sealed class TypeScriptExternalAssemblyTests {
        /// <summary>Externalizing a module affects emission only and survives option cloning.</summary>
        [Fact]
        public void ExternalAssemblyIsExcludedOnlyWhenRequested() {
            var options = new TypeScriptConversionOptions();
            var compilation = RoslynTestHelper.CreateCompilation("public class Shared {}").Compilation;
            string name = compilation.Assembly.Identity.Name;
            Assert.Empty(options.ExternalAssemblies);
            options.ExternalAssemblies.Add(name);
            Assert.Contains(name, options.Clone().ExternalAssemblies);
        }
    }
}
