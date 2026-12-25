using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.SharedClient
{
    /// <summary>
    /// The shared client package's form (Q55, P11): the files Unity compiles are the files the engine builds and tests,
    /// each one carries the settings Unity does not give it, and its asmdefs keep the package free of UnityEngine and of
    /// every engine DLL but PuzzleCore, PuzzleMeta (the gold and money its analytics events carry, P12 item 8) and
    /// PuzzleClient (the interstitials' cap state, P15 item 7).
    /// </summary>
    public sealed class SharedClientPackageTests
    {
        private const string Package = "unity/shared-client";
        private const string Runtime = Package + "/Runtime/";
        private const string EditorTests = Package + "/Tests/Editor/";

        [Fact]
        public void The_package_holds_its_manifest_readme_asmdefs_and_sources_alone()
        {
            IEnumerable<string> unexpected = RepositoryLayout.Files(Package).Where(path => !IsPackageFile(path));

            Assert.Empty(unexpected);
        }

        [Fact]
        public void The_net_build_compiles_exactly_the_runtime_sources()
        {
            XDocument project = XDocument.Load(RepositoryLayout.FullPath("src/Shared.Client/Shared.Client.csproj"));
            IReadOnlyList<string> includes = project.Descendants("Compile").Select(element => (string?)element.Attribute("Include") ?? string.Empty).ToList();

            Assert.Equal(new[] { @"..\..\unity\shared-client\Runtime\**\*.cs" }, includes);
            Assert.Equal("false", (string?)project.Descendants("EnableDefaultCompileItems").Single());
            Assert.NotEmpty(Sources(Runtime));
        }

        [Fact]
        public void Every_source_opts_into_nullable_itself()
        {
            IEnumerable<string> withoutNullable = Sources(Runtime).Concat(Sources(EditorTests))
                .Where(path => !File.ReadAllText(RepositoryLayout.FullPath(path)).StartsWith("#nullable enable\n", StringComparison.Ordinal));

            Assert.Empty(withoutNullable);
        }

        [Fact]
        public void The_runtime_asmdef_keeps_the_package_free_of_unity_engine_and_other_engine_dlls()
        {
            using JsonDocument asmdef = Json(Runtime + "Shared.Client.asmdef");
            JsonElement root = asmdef.RootElement;

            Assert.Equal("Shared.Client", root.GetProperty("name").GetString());
            Assert.Equal("SharedClient", root.GetProperty("rootNamespace").GetString());
            Assert.True(root.GetProperty("noEngineReferences").GetBoolean());
            Assert.True(root.GetProperty("overrideReferences").GetBoolean());
            Assert.False(root.GetProperty("autoReferenced").GetBoolean());
            Assert.False(root.GetProperty("allowUnsafeCode").GetBoolean());
            Assert.Empty(Strings(root, "references"));
            Assert.Empty(Strings(root, "includePlatforms"));
            Assert.Empty(Strings(root, "defineConstraints"));
            Assert.Equal(new[] { "PuzzleClient.dll", "PuzzleCore.dll", "PuzzleMeta.dll" }, Strings(root, "precompiledReferences"));
        }

        [Fact]
        public void The_runtime_asmdef_names_the_dlls_of_the_projects_the_net_build_references()
        {
            XDocument project = XDocument.Load(RepositoryLayout.FullPath("src/Shared.Client/Shared.Client.csproj"));
            IEnumerable<string> referenced = project.Descendants("ProjectReference")
                .Select(element => Path.GetFileNameWithoutExtension(((string?)element.Attribute("Include") ?? string.Empty).Replace('\\', '/')) + ".dll");
            using JsonDocument asmdef = Json(Runtime + "Shared.Client.asmdef");

            Assert.Equal(referenced.OrderBy(name => name, StringComparer.Ordinal), Strings(asmdef.RootElement, "precompiledReferences").OrderBy(name => name, StringComparer.Ordinal));
        }

        [Fact]
        public void The_tests_asmdef_builds_only_with_the_tests_in_the_editor()
        {
            using JsonDocument asmdef = Json(EditorTests + "Shared.Client.Tests.asmdef");
            JsonElement root = asmdef.RootElement;

            Assert.Equal("Shared.Client.Tests", root.GetProperty("name").GetString());
            Assert.Equal(new[] { "Editor" }, Strings(root, "includePlatforms"));
            Assert.Equal(new[] { "UNITY_INCLUDE_TESTS" }, Strings(root, "defineConstraints"));
            Assert.False(root.GetProperty("autoReferenced").GetBoolean());
            Assert.Equal(new[] { "Shared.Client", "UnityEngine.TestRunner", "UnityEditor.TestRunner" }, Strings(root, "references"));
            Assert.Equal(new[] { "nunit.framework.dll", "PuzzleCore.dll", "PuzzleMeta.dll" }, Strings(root, "precompiledReferences"));
        }

        [Fact]
        public void The_manifest_names_the_package_and_the_editor_both_games_use()
        {
            using JsonDocument manifest = Json(Package + "/package.json");
            JsonElement root = manifest.RootElement;

            Assert.Equal("com.saturnwave.shared-client", root.GetProperty("name").GetString());
            Assert.Equal("6000.3", root.GetProperty("unity").GetString());
            Assert.Equal("29f1", root.GetProperty("unityRelease").GetString());
            Assert.False(root.TryGetProperty("dependencies", out _));
        }

        private static bool IsPackageFile(string path) =>
            path == Package + "/package.json"
            || path == Package + "/README.md"
            || path == Runtime + "Shared.Client.asmdef"
            || path == EditorTests + "Shared.Client.Tests.asmdef"
            || (path.EndsWith(".cs", StringComparison.Ordinal) && (path.StartsWith(Runtime, StringComparison.Ordinal) || path.StartsWith(EditorTests, StringComparison.Ordinal)));

        private static IReadOnlyList<string> Sources(string folder) =>
            RepositoryLayout.Files(folder).Where(path => path.EndsWith(".cs", StringComparison.Ordinal)).ToList();

        private static JsonDocument Json(string path) => JsonDocument.Parse(File.ReadAllText(RepositoryLayout.FullPath(path)));

        private static IReadOnlyList<string> Strings(JsonElement root, string property) =>
            root.GetProperty(property).EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToList();
    }
}
