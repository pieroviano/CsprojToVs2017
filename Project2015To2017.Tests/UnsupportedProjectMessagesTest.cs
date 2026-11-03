using System;
using System.IO;
using Microsoft.Extensions.Logging;
using Project2015To2017.Reading;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>The messages of unsupported project types name the detected type and say how to override (#274).</summary>
	public class UnsupportedProjectMessagesTest
	{
		private const string ProjectTemplate = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""15.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <ProjectGuid>{11111111-1111-1111-1111-111111111111}</ProjectGuid>
    <ProjectTypeGuids>{TYPES}</ProjectTypeGuids>
    <OutputType>Library</OutputType>
    <AssemblyName>Web</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
</Project>";

		private static string WriteProject(string types)
		{
			var dir = Path.Combine(Path.GetTempPath(), "Unsupported_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			var path = Path.Combine(dir, "Web.csproj");
			File.WriteAllText(path, ProjectTemplate.Replace("{TYPES}", types));
			return path;
		}

		[Theory]
		[InlineData("{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}", "ASP.NET MVC 5")]
		[InlineData("{E3E379DF-F4C6-4180-9B81-6769533ABE47};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}", "ASP.NET MVC 4")]
		[InlineData("{8BB2217D-0F2D-49D1-97BC-3654ED321F3B}", "ASP.NET 5")]
		public void ProjectErrorNamesTheDetectedTypeAndTheForceOption(string types, string expectedName)
		{
			var logger = new DummyLogger();

			var project = new ProjectReader(logger).Read(WriteProject(types));

			Assert.Null(project);
			var message = Assert.Single(logger.LogEntries);
			Assert.Contains("Web.csproj", message);
			Assert.Contains(expectedName, message);
			Assert.Contains("--force", message);
			Assert.DoesNotContain("{fae04ec0", message, StringComparison.OrdinalIgnoreCase); // only the unsupported types are listed
		}

		[Theory]
		[InlineData("{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}")]
		[InlineData("{603C0E0B-DB56-11DC-BE95-000D561079B0}")]
		public void ForceOverridesTheProjectTypeGuidBlock(string types)
		{
			var logger = new DummyLogger();

			var project = new ProjectReader(logger, new ConversionOptions { ForceOnUnsupportedProjects = true }).Read(WriteProject(types));

			Assert.NotNull(project);
			Assert.Empty(logger.LogEntries);
		}

		[Theory]
		[InlineData("8BB2217D-0F2D-49D1-97BC-3654ED321F3B", "ASP.NET 5")]
		[InlineData("E24C65DC-7377-472B-9ABA-BC803B73C61A", null)] // web site project: not a known unsupported project GUID
		public void SolutionWarningNamesTheTypeAndSaysForceDoesNotApply(string typeGuid, string expectedName)
		{
			var dir = Path.Combine(Path.GetTempPath(), "UnsupportedSln_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			var sln = Path.Combine(dir, "S.sln");
			File.WriteAllText(sln, string.Join("\r\n",
				"Microsoft Visual Studio Solution File, Format Version 12.00",
				"Project(\"{" + typeGuid + "}\") = \"Web\", \"Web/Web.xproj\", \"{11111111-1111-1111-1111-111111111111}\"",
				"EndProject", ""));
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };

			var solution = SolutionReader.Instance.Read(new FileInfo(sln), logger);

			Assert.Single(solution.UnsupportedProjectPaths);
			var message = Assert.Single(logger.LogEntries);
			Assert.Contains("[Web]", message);
			Assert.Contains(typeGuid, message, StringComparison.OrdinalIgnoreCase);
			Assert.Contains("force option does not apply", message);
			if (expectedName != null)
				Assert.Contains("(" + expectedName + ")", message);
			else
				Assert.DoesNotContain("(ASP.NET", message);
		}
	}
}
