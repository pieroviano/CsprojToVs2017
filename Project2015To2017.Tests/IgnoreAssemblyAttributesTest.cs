using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Migrate2017;
using Project2015To2017.Writing;

namespace Project2015To2017.Tests
{
	/// <summary>Opt-in <see cref="ConversionOptions.IgnoredAssemblyAttributes"/> (#231).</summary>
	public class IgnoreAssemblyAttributesTest
	{
		private const string Info =
			"using System.Reflection;\r\n[assembly: AssemblyTitle(\"The Title\")]\r\n[assembly: AssemblyProduct(\"The Product\")]\r\n" +
			"[assembly: AssemblyCopyright(\"The Copyright\")]\r\n[assembly: AssemblyCompany(\"The Company\")]\r\n[assembly: AssemblyVersion(\"1.2.3.4\")]\r\n" +
			"[assembly: System.Runtime.InteropServices.ComVisible(false)]\r\n";

		[Fact]
		public void DefaultMovesEveryAttribute()
		{
			var (output, _, _) = Run(Info);
			Assert.Contains("<AssemblyTitle>The Title</AssemblyTitle>", output);
			Assert.Contains("<Product>The Product</Product>", output);
			Assert.Contains("<Copyright>The Copyright</Copyright>", output);
		}

		[Theory]
		[InlineData("AssemblyTitle", "AssemblyTitle")]
		[InlineData("AssemblyTitleAttribute", "AssemblyTitle")]
		[InlineData("assemblytitle", "AssemblyTitle")]
		[InlineData("AssemblyProduct", "Product")]
		[InlineData("ASSEMBLYCOPYRIGHTATTRIBUTE", "Copyright")]
		[InlineData("AssemblyCompany", "Company")]
		[InlineData("AssemblyVersion", "AssemblyVersion")]
		public void IgnoredAttributeIsNeitherInTheProjectNorLeftInAssemblyInfo(string ignored, string property)
		{
			var (output, info, _) = Run(Info, ignored);

			Assert.DoesNotContain("<" + property + ">", output);
			Assert.Contains("ComVisible", info);
			Assert.DoesNotContain(property == "AssemblyVersion" ? "AssemblyVersion(" : "Assembly" + (property == "AssemblyTitle" ? "Title" : property) + "(", info);
			// the others are still moved
			var others = new[] { "AssemblyTitle", "Product", "Copyright", "Company", "AssemblyVersion" }.Where(x => x != property);
			foreach (var other in others)
			{
				Assert.Contains("<" + other + ">", output);
			}
		}

		[Fact]
		public void SeveralIgnoredAttributesAndTheAssemblyInfoFileIsStillDeleted()
		{
			var (output, info, deletions) = Run("using System.Reflection;\r\n[assembly: AssemblyTitle(\"T\")]\r\n[assembly: AssemblyProduct(\"P\")]\r\n",
				"AssemblyTitle", "AssemblyProduct");

			Assert.DoesNotContain("<AssemblyTitle>", output);
			Assert.DoesNotContain("<Product>", output);
			// nothing else to move, but the user asked for it, so the SDK generates its defaults
			Assert.DoesNotContain("<GenerateAssemblyInfo>false", output);
			Assert.Null(info);
			Assert.Contains(deletions, x => x.Name == "AssemblyInfo.cs");
		}

		[Fact]
		public void UnknownNamesWarnWithoutAbortingAndKnownOnesStillApply()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var (output, _, _) = Run(Info, logger, "NotAnAttribute", "AssemblyTitle");

			var warning = Assert.Single(logger.LogEntries, x => x.Contains("cannot ignore"));
			Assert.Contains("NotAnAttribute", warning);
			Assert.Contains("Proj", warning);
			Assert.DoesNotContain("<AssemblyTitle>", output);
			Assert.Contains("<Product>", output);
		}

		private static (string output, string info, FileSystemInfo[] deletions) Run(string info, params string[] ignored)
			=> Run(info, NoopLogger.Instance, ignored);

		private static (string output, string info, FileSystemInfo[] deletions) Run(string info, ILogger logger, params string[] ignored)
		{
			var root = Path.Combine(Path.GetTempPath(), "IA_" + Path.GetRandomFileName().Replace(".", ""));
			var projectDir = Path.Combine(root, "Proj");
			Directory.CreateDirectory(Path.Combine(projectDir, "Properties"));
			var infoFile = Path.Combine(projectDir, "Properties", "AssemblyInfo.cs");
			File.WriteAllText(infoFile, info);
			var projectFile = Path.Combine(projectDir, "Proj.csproj");
			File.WriteAllText(projectFile, @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion><AssemblyName>Proj</AssemblyName></PropertyGroup>
  <ItemGroup><Compile Include=""Properties\AssemblyInfo.cs"" /></ItemGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
</Project>");

			var options = new ConversionOptions { IgnoredAssemblyAttributes = ignored };
			var project = new ProjectConverter(logger, Vs15TransformationSet.Instance, options).ProcessProjectFile(new FileInfo(projectFile), null);
			Assert.NotNull(project);
			var deletions = project.Deletions.ToArray();
			Assert.True(new ProjectWriter(logger, new ProjectWriteOptions()).TryWrite(project));
			return (File.ReadAllText(projectFile), File.Exists(infoFile) ? File.ReadAllText(infoFile) : null, deletions);
		}
	}
}
