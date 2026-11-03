using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>The legacy language targets import is dropped for every supported language (#289).</summary>
	public class LanguageTargetsImportTest
	{
		[Theory]
		[InlineData(@"$(MSBuildToolsPath)\Microsoft.CSharp.targets")]
		[InlineData(@"$(MSBuildBinPath)\Microsoft.CSharp.targets")]
		[InlineData(@"$(MSBuildToolsPath)\Microsoft.VisualBasic.targets")]
		[InlineData(@"$(MSBuildBinPath)\Microsoft.VisualBasic.targets")]
		[InlineData(@"$(MSBuildToolsPath)\microsoft.visualbasic.targets")]
		public void RemovesLanguageTargetsImportAndKeepsOthers(string languageTargets)
		{
			var project = Read($@"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <TargetFrameworkVersion>v4.6</TargetFrameworkVersion>
  </PropertyGroup>
  <Import Project=""{languageTargets}"" />
  <Import Project=""$(MSBuildToolsPath)\Custom.targets"" />
</Project>");

			var import = Assert.Single(project.Imports);
			Assert.Equal(@"$(MSBuildToolsPath)\Custom.targets", import.Attribute("Project")?.Value);
		}

		private static Definition.Project Read(string xml, [CallerMemberName] string name = "")
		{
			var file = ConversionTestHelper.WriteProject(xml, name + "_" + Path.GetRandomFileName().Replace(".", ""));
			return new ProjectReader().Read(file);
		}
	}
}
