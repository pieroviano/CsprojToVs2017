using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>Entity Framework detection is evidence based, not a folder-name heuristic (#262).</summary>
	public class EntityFrameworkDetectionTest
	{
		private const string Header = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion></PropertyGroup>";

		[Fact]
		public void MigrationsFolderAloneIsNotEntityFramework()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var dir = NewProjectDirectory();
			Directory.CreateDirectory(Path.Combine(dir, "Migrations"));

			var project = Read(dir, "", null, logger);

			Assert.NotNull(project);
			Assert.DoesNotContain(logger.LogEntries, x => x.Contains("Entity Framework"));
			Assert.False(UnsupportedProjectTypes.DetectEntityFramework(project).Detected);
		}

		[Theory]
		[InlineData("6.2.0")]
		[InlineData("6.0.0")]
		[InlineData("5.0.0")]
		[InlineData("6.1.3")]
		public void OldEntityFrameworkPackageInPackagesConfigBlocksAndNamesProjectAndEvidence(string version)
		{
			var logger = new DummyLogger();
			var dir = NewProjectDirectory();
			Directory.CreateDirectory(Path.Combine(dir, "Migrations"));

			var project = Read(dir, "", PackagesConfig("EntityFramework", version), logger);

			Assert.Null(project);
			var error = Assert.Single(logger.LogEntries);
			Assert.Contains("P.csproj", error);
			Assert.Contains("Entity Framework", error);
			Assert.Contains("package EntityFramework " + version, error);
		}

		[Theory]
		[InlineData("6.3.0")]
		[InlineData("6.4.4")]
		[InlineData("7.0.0")]
		[InlineData("6.3.0-preview1")]
		public void EntityFramework63OrNewerIsConvertedWithAWarning(string version)
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var dir = NewProjectDirectory();

			var project = Read(dir, "", PackagesConfig("EntityFramework", version), logger);

			Assert.NotNull(project);
			var warning = Assert.Single(logger.LogEntries, x => x.Contains("Entity Framework"));
			Assert.Contains("P.csproj", warning);
			Assert.Contains("EmbeddedResourceUseDependentUponConvention", warning);
		}

		[Theory]
		[InlineData("6.2.0", false)]
		[InlineData("6.3.0", true)]
		[InlineData("[6.4.0]", true)]
		[InlineData("6.*", false)]
		[InlineData("6", false)]
		public void EntityFrameworkPackageReferenceVersionDecidesBlocking(string version, bool convertible)
		{
			var dir = NewProjectDirectory();

			var project = Read(dir, $@"<ItemGroup><PackageReference Include=""EntityFramework"" Version=""{version}"" /></ItemGroup>", null, new DummyLogger());

			Assert.Equal(convertible, project != null);
		}

		[Fact]
		public void OtherEntityFrameworkNamedPackagesAreNotEvidence()
		{
			var dir = NewProjectDirectory();
			Directory.CreateDirectory(Path.Combine(dir, "Migrations"));

			var project = Read(dir, "", PackagesConfig("Microsoft.EntityFrameworkCore", "2.1.0") , new DummyLogger());

			Assert.NotNull(project);
		}

		[Theory]
		[InlineData(@"..\packages\EntityFramework.6.4.0\lib\net45\EntityFramework.dll", true)]
		[InlineData(@"..\packages\EntityFramework.6.2.0\lib\net45\EntityFramework.dll", false)]
		[InlineData(@"..\lib\EntityFramework.dll", false)]
		public void EntityFrameworkAssemblyReferenceUsesHintPathVersion(string hintPath, bool convertible)
		{
			var dir = NewProjectDirectory();

			var project = Read(dir, $@"<ItemGroup><Reference Include=""EntityFramework, Version=6.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089""><HintPath>{hintPath}</HintPath></Reference></ItemGroup>", null, new DummyLogger());

			Assert.Equal(convertible, project != null);
		}

		[Fact]
		public void EdmxModelBlocksEvenWithNewEntityFramework()
		{
			var logger = new DummyLogger();
			var dir = NewProjectDirectory();
			File.WriteAllText(Path.Combine(dir, "Model.edmx"), "<edmx/>");

			var project = Read(dir, "", PackagesConfig("EntityFramework", "6.4.0"), logger);

			Assert.Null(project);
			Assert.Contains("Model.edmx", Assert.Single(logger.LogEntries));
		}

		[Fact]
		public void ForceOptionConvertsBlockedEntityFrameworkProjects()
		{
			var dir = NewProjectDirectory();

			var project = Read(dir, "", PackagesConfig("EntityFramework", "6.0.0"), new DummyLogger(), force: true);

			Assert.NotNull(project);
		}

		private static string PackagesConfig(string id, string version) =>
			$@"<?xml version=""1.0"" encoding=""utf-8""?><packages><package id=""{id}"" version=""{version}"" targetFramework=""net46"" /></packages>";

		private static string NewProjectDirectory()
		{
			// Outside the test output folder: other tests read projects located there and a stray .edmx would block them.
			var dir = Path.Combine(Path.GetTempPath(), "EF_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			return dir;
		}

		private static Definition.Project Read(string dir, string items, string packagesConfig, ILogger logger, bool force = false)
		{
			File.WriteAllText(Path.Combine(dir, "P.csproj"), Header + items + "</Project>");
			if (packagesConfig != null)
				File.WriteAllText(Path.Combine(dir, "packages.config"), packagesConfig);

			return new ProjectReader(logger, new ConversionOptions { ForceOnUnsupportedProjects = force }).Read(Path.Combine(dir, "P.csproj"));
		}
	}
}
