using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Executes the canonical feature producer for static and scene-module compositions without changing native ABI configuration.</summary>
public sealed class CPPSharedFeatureCompositionTests {
    /// <summary>Both module modes expose one replaceable feature configuration and the runtime query agrees with the merged native compile-time decisions.</summary>
    /// <param name="sceneModules">Whether the existing dynamic scene-module option is enabled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WriteCombinedFeatures_ForStaticAndSceneModules_PreservesAbiAndMatchesNativeQueries(bool sceneModules) {
        string root = Path.Combine(Path.GetTempPath(), "cpp-shared-feature-composition", sceneModules ? "scene" : "static");
        if (Directory.Exists(root)) { Directory.Delete(root, true); }
        Directory.CreateDirectory(root);
        string catalogPath = Path.Combine(root, "catalog.json");
        File.WriteAllText(catalogPath, """
            { "features": [
                { "id": "shaders", "defaultMode": "auto", "conflictPolicy": "error" },
                { "id": "text2d", "defaultMode": "auto", "conflictPolicy": "error" }
            ] }
            """);
        CPPConversionOptions options = CPPConversionOptions.CreateDefault();
        options.PlatformOptionValues = new Dictionary<string, string> { ["scene-code-modules"] = sceneModules ? "true" : "false" };
        CPPRuntimeRequirementRegistrar registrar = new(new CPPRuntimeRequirementCatalog(), new CPPConversionReport());
        registrar.RegisterDefaults(options);
        CPPBuildUsageReport initial = new();
        initial.FeatureDecisions.Add(new CPPFeatureDecision { FeatureId = "shaders", Enabled = false, Origin = CPPFeatureDecisionOrigin.NotIncluded });
        initial.FeatureDecisions.Add(new CPPFeatureDecision { FeatureId = "text2d", Enabled = false, Origin = CPPFeatureDecisionOrigin.NotIncluded });
        string configPath = CPPGeneratedConfigWriter.Write(root, options, registrar, initial);
        string config = File.ReadAllText(configPath);
        Assert.Contains("#include \"runtime/feature_config.hpp\"", config);
        Assert.DoesNotContain("#define HE_CPP_FEATURE_", config);
        string reportPath = Path.Combine(root, "report.json");
        File.WriteAllText(reportPath, """
            { "buildFeatures": { "decisions": [
                { "feature": "shaders", "enabled": true, "origin": "AutoDetected" },
                { "feature": "text2d", "enabled": true, "origin": "AutoDetected" }
            ] } }
            """);
        CPPFeatureManifestWriter.WriteFromConversionReport(reportPath, root, catalogPath);
        Assert.Equal(config, File.ReadAllText(configPath));
        CPPCompileHarnessWriter.Write(root, options);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(root).Run("""
            static_assert(HE_CPP_FEATURE_SHADERS == 1);
            static_assert(HE_CPP_FEATURE_TEXT2D == 1);
            if (!he_feature_enabled(HEFeature::Shaders) || !he_feature_enabled(HEFeature::Text2d)) return 1;
            return 0;
            """, "#include \"helcpp_config.hpp\"");
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput);
    }
}
