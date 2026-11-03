using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Migrate2017;
using Project2015To2017.Writing;

namespace Project2015To2017.Tests
{
	/// <summary>
	/// A linked, shared assembly info file next to a local one is a valid layout (#263): no project-name-less warning (#264),
	/// and the shared file must never be rewritten or deleted.
	/// </summary>
	public class MultipleAssemblyInfoFilesTest
	{
		private const string SharedContent =
			"using System.Reflection;\r\n[assembly: AssemblyCopyright(\"Shared Corp\")]\r\n[assembly: AssemblyVersion(\"2.0.0.0\")]\r\n[assembly: AssemblyFileVersion(\"2.0.0.0\")]\r\n";

		private const string LocalContent =
			"using System.Reflection;\r\n[assembly: AssemblyTitle(\"Local\")]\r\n";

		[Theory]
		[InlineData(@"..\GlobalAssemblyInfo.cs", true)]
		[InlineData(@"Properties\GlobalAssemblyInfo.cs", false)]
		public void SharedAssemblyInfoIsNeverRewrittenOrDeleted(string sharedInclude, bool linked)
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Information };
			var (projectFile, sharedFile, localFile) = Layout(sharedInclude, linked, SharedContent, LocalContent);

			Convert(projectFile, logger);

			Assert.True(File.Exists(sharedFile));
			Assert.True(File.Exists(localFile));
			Assert.Equal(SharedContent, File.ReadAllText(sharedFile));
			Assert.Equal(LocalContent, File.ReadAllText(localFile));

			var output = File.ReadAllText(projectFile);
			Assert.Contains("<GenerateAssemblyInfo>false</GenerateAssemblyInfo>", output);
			Assert.DoesNotContain("<AssemblyTitle>", output);
			Assert.DoesNotContain("<Copyright>", output);
		}

		[Fact]
		public void DisjointFilesLogAnInformationNamingTheProjectAndNotAWarning()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Information };
			var (projectFile, _, _) = Layout(@"..\GlobalAssemblyInfo.cs", true, SharedContent, LocalContent);

			new Reading.ProjectReader(logger).Read(projectFile);

			var message = Assert.Single(logger.LogEntries, x => x.Contains("multiple assembly information files"));
			Assert.Contains("Proj.csproj", message);
			Assert.Contains("GlobalAssemblyInfo.cs", message);
			Assert.Contains("AssemblyInfo.cs", message);

			var warnings = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			new Reading.ProjectReader(warnings).Read(projectFile);
			Assert.DoesNotContain(warnings.LogEntries, x => x.Contains("multiple assembly information files"));
		}

		[Fact]
		public void AttributesDeclaredInSeveralFilesAreWarnedAboutByName()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var local = LocalContent + "[assembly: System.Reflection.AssemblyVersionAttribute(\"1.0.0.0\")]\r\n[assembly: AssemblyCopyright(\"x\")]\r\n";
			var (projectFile, sharedFile, localFile) = Layout(@"..\GlobalAssemblyInfo.cs", true, SharedContent, local);

			new Reading.ProjectReader(logger).Read(projectFile);

			var warning = Assert.Single(logger.LogEntries);
			Assert.Contains("Proj.csproj", warning);
			Assert.Contains("AssemblyCopyright, AssemblyVersion", warning);
			Assert.Equal(SharedContent, File.ReadAllText(sharedFile));
			Assert.Equal(local, File.ReadAllText(localFile));
		}

		private static void Convert(string projectFile, ILogger logger)
		{
			var project = new ProjectConverter(logger, Vs15TransformationSet.Instance).ProcessProjectFile(new FileInfo(projectFile), null);
			Assert.NotNull(project);
			Assert.True(new ProjectWriter(logger).TryWrite(project));
		}

		private static (string project, string shared, string local) Layout(string sharedInclude, bool linked, string shared, string local)
		{
			var root = Path.Combine(Path.GetTempPath(), "AI_" + Path.GetRandomFileName().Replace(".", ""));
			var projectDir = Path.Combine(root, "Proj");
			Directory.CreateDirectory(Path.Combine(projectDir, "Properties"));

			var sharedFile = Path.GetFullPath(Path.Combine(projectDir, sharedInclude));
			File.WriteAllText(sharedFile, shared);
			var localFile = Path.Combine(projectDir, "Properties", "AssemblyInfo.cs");
			File.WriteAllText(localFile, local);

			var link = linked ? @"<Link>Properties\GlobalAssemblyInfo.cs</Link>" : string.Empty;
			var projectFile = Path.Combine(projectDir, "Proj.csproj");
			File.WriteAllText(projectFile, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion><AssemblyName>Proj</AssemblyName></PropertyGroup>
  <ItemGroup>
    <Compile Include=""{sharedInclude}"">{link}</Compile>
    <Compile Include=""Properties\AssemblyInfo.cs"" />
  </ItemGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
</Project>");
			return (projectFile, sharedFile, localFile);
		}
	}
}
