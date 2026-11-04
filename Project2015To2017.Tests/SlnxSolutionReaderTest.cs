using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017;
using Project2015To2017.Reading;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>Real-format <c>.slnx</c> files (Microsoft.VisualStudio.SolutionPersistence schema).</summary>
	public class SlnxSolutionReaderTest
	{
		private const string CpsCs = "{9A19103F-16F7-4668-BE54-9A1E7A4F7556}";
		private const string CpsVb = "{778DAE3C-4631-46EA-AA77-85C1314464D9}";
		private const string SdkFs = "{6EC3EE1D-3C4E-46DD-8F32-0CC8E7565705}";
		private const string ClassicCs = "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}";
		private const string ClassicVb = "{F184B08F-C81C-45F6-A57F-5ABD9991F28F}";
		private const string ClassicFs = "{F2A71F9B-5D33-465A-A702-920D77279786}";

		[Theory]
		[InlineData("A.csproj", CpsCs)]
		[InlineData("A.vbproj", CpsVb)]
		[InlineData("A.fsproj", SdkFs)]
		public void InfersTypeFromExtensionWhenTypeIsAbsent(string file, string expectedGuid)
		{
			var solution = Read($"<Solution><Project Path=\"{file}\" /></Solution>", out var logger);

			var project = Assert.Single(solution.ProjectPaths);
			Assert.Equal(expectedGuid, project.ProjectTypeGuid);
			Assert.Empty(solution.UnsupportedProjectPaths);
			Assert.Empty(logger.LogEntries);
		}

		[Theory]
		[InlineData("C#", CpsCs)]
		[InlineData("VB", CpsVb)]
		[InlineData("F#", SdkFs)]
		[InlineData("Classic C#", ClassicCs)]
		[InlineData("Classic VB", ClassicVb)]
		[InlineData("Classic F#", ClassicFs)]
		[InlineData("classic c#", ClassicCs)]
		[InlineData("vb", CpsVb)]
		[InlineData("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}", ClassicCs)]
		[InlineData("FAE04EC0-301F-11D3-BF4B-00C04F79EFBC", ClassicCs)]
		[InlineData("{6ec3ee1d-3c4e-46dd-8f32-0cc8e7565705}", SdkFs)]
		[InlineData("6EC3EE1D-3C4E-46DD-8F32-0CC8E7565705", SdkFs)]
		public void ExplicitTypeIsResolved(string type, string expectedGuid)
		{
			// the extension is deliberately misleading: an explicit Type wins
			var solution = Read($"<Solution><Project Path=\"A.proj\" Type=\"{type}\" /></Solution>", out _);

			Assert.Equal(expectedGuid, Assert.Single(solution.ProjectPaths).ProjectTypeGuid);
		}

		[Fact]
		public void FindsProjectsInNestedFoldersAndIgnoresOtherElements()
		{
			var solution = Read(@"<Solution>
  <Configurations><Platform Name=""Any CPU"" /></Configurations>
  <Folder Name=""/src/"">
    <File Path=""readme.txt"" />
    <Project Path=""src/A/A.csproj"">
      <BuildDependency Project=""src/B/B.vbproj"" />
      <Build Solution=""Debug|*"" Project=""false"" />
      <Deploy />
    </Project>
    <Folder Name=""/src/inner/"">
      <Project Path=""src\inner\C.fsproj"" />
    </Folder>
  </Folder>
  <Project Path=""src\B\B.vbproj"" Type=""Classic VB"" />
</Solution>", out var logger);

			Assert.Equal(new[] { "A", "C", "B" }, solution.ProjectPaths.Select(x => x.ProjectName).ToArray());
			Assert.Empty(solution.UnsupportedProjectPaths);
			Assert.Empty(logger.LogEntries);
		}

		[Theory]
		[InlineData("src/A/A.csproj")]
		[InlineData(@"src\A\A.csproj")]
		public void BothSlashStylesResolveToTheSameFile(string path)
		{
			var solution = Read($"<Solution><Project Path=\"{path}\" /></Solution>", out _);

			var file = Assert.Single(solution.ProjectPaths).ProjectFile;
			Assert.Equal(Path.Combine(solution.SolutionFolder.FullName, "src", "A", "A.csproj"), file.FullName);
		}

		[Theory]
		[InlineData("S.shproj", null, "shared project")]
		[InlineData("V.vcxproj", null, ".vcxproj")]
		[InlineData("Q.sqlproj", null, ".sqlproj")]
		[InlineData("E.esproj", null, ".esproj")]
		[InlineData("P.proj", null, ".proj")]
		[InlineData("A.csproj", "Something Else", "Something Else")]
		[InlineData("A.csproj", "{00000000-1111-2222-3333-444444444444}", "{00000000-1111-2222-3333-444444444444}")]
		[InlineData("S.shproj", "Shared", "shared project")]
		public void UnsupportedProjectsWarnWithMeaningfulText(string file, string type, string expectedText)
		{
			var typeAttribute = type == null ? string.Empty : $" Type=\"{type}\"";
			var solution = Read($"<Solution><Project Path=\"{file}\"{typeAttribute} /><Project Path=\"Ok.csproj\" /></Solution>", out var logger);

			Assert.Equal("Ok", Assert.Single(solution.ProjectPaths).ProjectName);
			Assert.Equal(file, Assert.Single(solution.UnsupportedProjectPaths));
			var warning = Assert.Single(logger.LogEntries);
			Assert.DoesNotContain("null", warning, StringComparison.OrdinalIgnoreCase);
			Assert.Contains(expectedText, warning);
		}

		[Fact]
		public void DisplayNameAndIdAreRead()
		{
			var id = Guid.NewGuid();
			var solution = Read($"<Solution><Project Path=\"x/Folder.csproj\" DisplayName=\"Shown\" Id=\"{id}\" /><Project Path=\"x/Plain.csproj\" /></Solution>", out _);

			Assert.Equal("Shown", solution.ProjectPaths[0].ProjectName);
			Assert.Equal(id, solution.ProjectPaths[0].ProjectGuid);
			Assert.Equal("Plain", solution.ProjectPaths[1].ProjectName);
			Assert.Equal(Guid.Empty, solution.ProjectPaths[1].ProjectGuid);
		}

		[Fact]
		public void LegacyAttributeAliasesStillWork()
		{
			var solution = Read($"<Solution><Project Path=\"A.csproj\" TypeGuid=\"{ClassicCs}\" Name=\"Aliased\" /></Solution>", out _);

			var project = Assert.Single(solution.ProjectPaths);
			Assert.Equal("Aliased", project.ProjectName);
			Assert.Equal(ClassicCs, project.ProjectTypeGuid);
		}

		[Fact]
		public void EmptySolutionHasNoProjects()
		{
			foreach (var content in new[] { "<Solution />", "<Solution><Configurations /></Solution>" })
			{
				var solution = Read(content, out _);
				Assert.Empty(solution.ProjectPaths);
				Assert.Empty(solution.UnsupportedProjectPaths);
			}
		}

		[Fact]
		public void MalformedXmlThrowsClearException()
		{
			var ex = Assert.Throws<InvalidOperationException>(() => Read("<Solution><Project", out _));
			Assert.Contains("as .slnx XML", ex.Message);
		}

		[Fact]
		public void ClassicSlnStillReadsWithAllFSharpGuids()
		{
			var dir = NewDirectory();
			var sln = Path.Combine(dir, "S.sln");
			File.WriteAllText(sln, string.Join("\n",
				$"Project(\"{ClassicFs}\") = \"Old\", \"Old.fsproj\", \"{{11111111-1111-1111-1111-111111111111}}\"",
				"EndProject",
				$"Project(\"{SdkFs}\") = \"New\", \"New.fsproj\", \"{{22222222-2222-2222-2222-222222222222}}\"",
				"EndProject",
				"Project(\"{8BC9CEB8-8B4A-11D0-8D11-00A0C91BC942}\") = \"Native\", \"N.vcxproj\", \"{33333333-3333-3333-3333-333333333333}\"",
				"EndProject"));

			var solution = SolutionReader.Instance.Read(sln, NoopLogger.Instance);

			Assert.Equal(new[] { "Old", "New" }, solution.ProjectPaths.Select(x => x.ProjectName).ToArray());
			Assert.Equal("N.vcxproj", Assert.Single(solution.UnsupportedProjectPaths));
		}

		[Fact]
		public void SeveralProjectsWithoutIdAllConvert()
		{
			// Missing Id means Guid.Empty for every project: nothing may key on it.
			var dir = NewDirectory();
			var slnx = WriteRealisticSolution(dir);

			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var solution = SolutionReader.Instance.Read(slnx, logger);
			Assert.All(solution.ProjectPaths, x => Assert.Equal(Guid.Empty, x.ProjectGuid));

			var projects = new ProjectConverter(logger, Vs15TransformationSet.Instance)
				.ProcessSolutionFile(solution).ToArray();

			Assert.Equal(new[] { "A", "B", "C" }, projects.Select(x => x.ProjectName).OrderBy(x => x).ToArray());
			Assert.Equal(3, projects.Distinct(Project.ProjectNameFilePathComparer).Count());
		}

		[Fact]
		public void MigrationFacilityConvertsEverySlnxProject()
		{
			var dir = NewDirectory();
			var slnx = WriteRealisticSolution(dir);
			var facility = new MigrationFacility(NoopLogger.Instance);

			var (projects, solutions) = facility.ParseProjects(new[] { slnx }, Vs15TransformationSet.Instance, new ConversionOptions());

			Assert.Equal(3, projects.Count);
			Assert.Single(solutions);
			Assert.Single(Assert.Single(solutions).UnsupportedProjectPaths);
		}

		[Fact]
		public void ConverterFindsTheOnlySolutionInADirectory()
		{
			var dir = NewDirectory();
			WriteRealisticSolution(dir);

			var converted = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance)
				.Convert(dir).ToArray();

			Assert.Equal(3, converted.Length);
			Assert.All(converted, p => Assert.NotNull(p.Solution));
		}

		[Fact]
		public void ConverterFindsTheOnlyClassicSolutionInADirectory()
		{
			var dir = NewDirectory();
			WriteProject(dir, Path.Combine("src", "A", "A.csproj"));
			File.WriteAllText(Path.Combine(dir, "Only.sln"),
				$"Project(\"{ClassicCs}\") = \"A\", \"src\\A\\A.csproj\", \"{{11111111-1111-1111-1111-111111111111}}\"\nEndProject");

			var converted = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance)
				.Convert(dir).ToArray();

			Assert.Single(converted);
			Assert.NotNull(converted[0].Solution);
		}

		[Theory]
		[InlineData("Upper.SLNX")]
		[InlineData("Lower.slnx")]
		public void ConverterAcceptsAnySolutionExtensionCase(string name)
		{
			var dir = NewDirectory();
			var target = Path.Combine(dir, name);
			File.Move(WriteRealisticSolution(dir), target);

			var converted = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance)
				.Convert(target).ToArray();

			Assert.Equal(3, converted.Length);
		}

		[Fact]
		public void TwoSolutionsInADirectoryAreNotPickedAutomatically()
		{
			// one .sln + one .slnx count as two solutions: fall back to the project scan
			var dir = NewDirectory();
			WriteRealisticSolution(dir);
			File.WriteAllText(Path.Combine(dir, "Other.sln"), string.Empty);

			var converted = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance)
				.Convert(dir).ToArray();

			Assert.Equal(3, converted.Length);
			Assert.All(converted, p => Assert.Null(p.Solution));
		}

		private static string WriteRealisticSolution(string dir)
		{
			WriteProject(dir, Path.Combine("src", "A", "A.csproj"));
			WriteProject(dir, Path.Combine("src", "B", "B.vbproj"));
			WriteProject(dir, Path.Combine("src", "C", "C.csproj"));
			var path = Path.Combine(dir, "Real.slnx");
			File.WriteAllText(path, @"<Solution>
  <Configurations><Platform Name=""Any CPU"" /></Configurations>
  <Folder Name=""/src/"">
    <File Path=""readme.txt"" />
    <Project Path=""src/A/A.csproj"" />
  </Folder>
  <Project Path=""src\B\B.vbproj"" Type=""Classic VB"" />
  <Project Path=""src/C/C.csproj"" Type=""Classic C#"">
    <BuildDependency Project=""src/A/A.csproj"" />
  </Project>
  <Project Path=""native/N.vcxproj"" />
</Solution>");
			return path;
		}

		private static void WriteProject(string dir, string relativePath)
		{
			var path = Path.Combine(dir, relativePath);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllText(path, @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion></PropertyGroup>
</Project>");
		}

		private static string NewDirectory()
		{
			var dir = Path.Combine(Path.GetTempPath(), "Slnx_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			return dir;
		}

		private static Solution Read(string content, out DummyLogger logger)
		{
			var dir = NewDirectory();
			var path = Path.Combine(dir, "Test.slnx");
			File.WriteAllText(path, content);
			logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			return SolutionReader.Instance.Read(path, logger);
		}
	}
}
