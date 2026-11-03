using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Migrate2017;

namespace Project2015To2017.Tests
{
	/// <summary>Opt-in <see cref="ConversionOptions.SkipSdkProjects"/> (#224).</summary>
	public class SkipSdkProjectsTest
	{
		private const string Legacy = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion><AssemblyName>Old</AssemblyName></PropertyGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
</Project>";

		private const string Sdk = @"<Project Sdk=""Microsoft.NET.Sdk""><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>";

		[Theory]
		[InlineData(false, 2)]
		[InlineData(true, 1)]
		public void SolutionInputSkipsSdkProjectsOnlyWhenAsked(bool skip, int expectedProjects)
		{
			var dir = NewDir();
			Directory.CreateDirectory(Path.Combine(dir, "Old"));
			Directory.CreateDirectory(Path.Combine(dir, "New"));
			File.WriteAllText(Path.Combine(dir, "Old", "Old.csproj"), Legacy);
			File.WriteAllText(Path.Combine(dir, "New", "New.csproj"), Sdk);
			var sln = Path.Combine(dir, "S.sln");
			File.WriteAllText(sln, string.Join("\r\n",
				"Microsoft Visual Studio Solution File, Format Version 12.00",
				"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"Old\", \"Old\\Old.csproj\", \"{11111111-1111-1111-1111-111111111111}\"",
				"EndProject",
				"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"New\", \"New\\New.csproj\", \"{22222222-2222-2222-2222-222222222222}\"",
				"EndProject", ""));

			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Information };
			var facility = new MigrationFacility(logger);
			var (projects, _) = facility.ParseProjects(new[] { sln }, Vs15TransformationSet.Instance, new ConversionOptions { SkipSdkProjects = skip });

			Assert.Equal(expectedProjects, projects.Count);
			if (skip)
			{
				Assert.DoesNotContain(projects, x => x.IsModernProject);
				var info = Assert.Single(logger.LogEntries, x => x.Contains("already SDK-style"));
				Assert.Contains("New.csproj", info);
			}
			else
			{
				Assert.Contains(projects, x => x.IsModernProject);
				Assert.DoesNotContain(logger.LogEntries, x => x.Contains("already SDK-style"));
			}
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void SingleProjectInput(bool skip)
		{
			var dir = NewDir();
			var file = Path.Combine(dir, "New.csproj");
			File.WriteAllText(file, Sdk);

			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Information };
			var project = new ProjectConverter(logger, Vs15TransformationSet.Instance, new ConversionOptions { SkipSdkProjects = skip })
				.ProcessProjectFile(new FileInfo(file), null);

			Assert.Equal(skip, project == null);
			Assert.Equal(skip, logger.LogEntries.Any(x => x.Contains("New.csproj") && x.Contains("already SDK-style")));
		}

		[Fact]
		public void LegacyProjectIsNeverSkipped()
		{
			var dir = NewDir();
			var file = Path.Combine(dir, "Old.csproj");
			File.WriteAllText(file, Legacy);

			var project = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, new ConversionOptions { SkipSdkProjects = true })
				.ProcessProjectFile(new FileInfo(file), null);

			Assert.NotNull(project);
		}

		private static string NewDir()
		{
			var dir = Path.Combine(Path.GetTempPath(), "SK_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			return dir;
		}
	}
}
