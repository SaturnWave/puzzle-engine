using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PuzzleCore.Tests.Support;
using Xunit;

namespace PuzzleCore.Tests.Guards
{
    /// <summary>
    /// The PuzzleCore-family consumer compile test (P9), in place of the brief's Block.Core one. A game client sees the
    /// Unity-bound assemblies as Unity does: precompiled DLLs, referenced together from a netstandard2.1 project in C# 9.
    /// The consumer imports every namespace they export, with System's most common ones, and names every exported type
    /// without its namespace, so any two types that share a name across them fail the build as an ambiguous reference.
    /// </summary>
    public sealed class ConsumerCompileTests : IDisposable
    {
        private static readonly string[] CommonNamespaces = { "System", "System.Collections.Generic", "System.Linq" };

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "puzzle-consumer-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, recursive: true);
            }
        }

        [Fact]
        public void The_unity_bound_assemblies_compile_together_in_a_consumer_that_names_every_type_they_export()
        {
            List<Type> types = ProjectRules.UnityBoundProjects
                .SelectMany(project => Assembly.Load(new AssemblyName(project)).GetExportedTypes())
                .Where(type => !type.IsNested)
                .ToList();
            Directory.CreateDirectory(_folder);
            File.Copy(RepositoryLayout.FullPath("global.json"), Path.Combine(_folder, "global.json"));
            File.Copy(RepositoryLayout.FullPath("nuget.config"), Path.Combine(_folder, "nuget.config"));
            File.WriteAllText(Path.Combine(_folder, "Consumer.csproj"), ProjectFile());
            File.WriteAllText(Path.Combine(_folder, "Consumer.cs"), SourceNaming(types));

            (int exitCode, string output) = BuildConsumer();

            Assert.True(types.Count > 100, "Only " + types.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " exported types were found.");
            Assert.True(exitCode == 0, "The consumer did not build, or warned:\n" + output);
        }

        private static string ProjectFile()
        {
            var references = new StringBuilder();
            foreach (string project in ProjectRules.UnityBoundProjects)
            {
                string path = Path.Combine(AppContext.BaseDirectory, ProjectRules.AssemblyFileName(project));
                references.Append("    <Reference Include=\"").Append(project).Append("\"><HintPath>").Append(path).Append("</HintPath></Reference>\n");
            }

            return string.Concat(
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n",
                "  <PropertyGroup>\n",
                "    <TargetFramework>netstandard2.1</TargetFramework>\n",
                "    <LangVersion>9.0</LangVersion>\n",
                "    <Nullable>enable</Nullable>\n",
                "    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>\n",
                "  </PropertyGroup>\n",
                "  <ItemGroup>\n",
                references.ToString(),
                "  </ItemGroup>\n",
                "</Project>\n");
        }

        /// <summary>Every namespace imported, and every type named by its simple name alone in a typeof.</summary>
        private static string SourceNaming(IReadOnlyCollection<Type> types)
        {
            var source = new StringBuilder();
            IEnumerable<string> namespaces = types
                .Select(type => type.Namespace ?? throw new InvalidOperationException(type.FullName + " is in the global namespace."))
                .Concat(CommonNamespaces)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal);
            foreach (string name in namespaces)
            {
                source.Append("using ").Append(name).Append(";\n");
            }

            source.Append("\nnamespace Consumer\n{\n    public static class EveryExportedType\n    {\n        public static readonly Type[] Types =\n        {\n");
            foreach (Type type in types.OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                source.Append("            typeof(").Append(SimpleName(type)).Append("),\n");
            }

            source.Append("        };\n    }\n}\n");
            return source.ToString();
        }

        /// <summary>"Option" for Option, "Attempt&lt;,,&gt;" for Attempt`3.</summary>
        private static string SimpleName(Type type)
        {
            if (!type.IsGenericTypeDefinition)
            {
                return type.Name;
            }

            string name = type.Name.Substring(0, type.Name.IndexOf('`', StringComparison.Ordinal));
            return name + "<" + new string(',', type.GetGenericArguments().Length - 1) + ">";
        }

        private (int ExitCode, string Output) BuildConsumer()
        {
            string host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path ? path : "dotnet";
            var start = new ProcessStartInfo(host)
            {
                WorkingDirectory = _folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            // MSBuild and NuGet warnings fail the build too; the messages stay English whatever the machine's language.
            start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
            foreach (string argument in new[] { "build", Path.Combine(_folder, "Consumer.csproj"), "-nologo", "-nodeReuse:false", "-warnaserror" })
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + host);
            System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output + errors.Result);
        }
    }
}
