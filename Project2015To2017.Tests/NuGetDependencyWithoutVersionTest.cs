using System.IO;
using System.Linq;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>Nuspec dependencies and packages.config entries missing id or version must not crash the conversion (#273).</summary>
	public class NuGetDependencyWithoutVersionTest
	{
		private const string Project = @"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include=""vcredist2017""><Version>1.2.3</Version></PackageReference>
    <PackageReference Include=""constrained""><Version>1.0.0</Version></PackageReference>
  </ItemGroup>
</Project>";

		private static string Nuspec(string dependencies) => $@"<?xml version=""1.0""?>
<package><metadata><id>Lib</id><version>1.0.0</version><authors>me</authors><description>d</description>
<dependencies>{dependencies}</dependencies></metadata></package>";

		private static void Prepare(string name, string nuspec, string packagesConfig = null)
		{
			var file = ConversionTestHelper.WriteProject(Project, name);
			var nuspecFile = Path.Combine(file.DirectoryName, "lib.nuspec");
			if (nuspec != null)
			{
				File.WriteAllText(nuspecFile, nuspec);
			}
			else if (File.Exists(nuspecFile))
			{
				File.Delete(nuspecFile);
			}

			var config = Path.Combine(file.DirectoryName, "packages.config");
			if (packagesConfig != null)
			{
				File.WriteAllText(config, packagesConfig);
			}
			else if (File.Exists(config))
			{
				File.Delete(config);
			}
		}

		[Theory]
		[InlineData(@"<dependency id=""dotnet4.7.1"" /><dependency id=""vcredist2017"" />")]
		[InlineData(@"<dependency id=""vcredist2017"" version="""" />")]
		[InlineData(@"<dependency version=""1.0.0"" /><dependency />")]
		[InlineData(@"<dependency id=""unrelated"" version=""3.0.0"" /><dependency id=""unrelated"" version=""4.0.0"" />")]
		public void DependenciesWithoutIdOrVersionDoNotCrash(string dependencies)
		{
			var name = "NuspecDependencies_" + (uint) dependencies.GetHashCode();
			Prepare(name, Nuspec(dependencies));

			var project = ConversionTestHelper.ConvertProject(Project, name);

			Assert.True(project.Valid);
			// the version of the package reference is kept
			Assert.Equal("1.2.3", project.PackageReferences.Single(x => x.Id == "vcredist2017").Version);
		}

		[Fact]
		public void DependencyWithVersionStillConstrainsWhenAnotherHasNone()
		{
			var name = nameof(DependencyWithVersionStillConstrainsWhenAnotherHasNone);
			Prepare(name, Nuspec(@"<dependency id=""vcredist2017"" /><dependency id=""CONSTRAINED"" version=""[2.0,3)"" />"));

			var project = ConversionTestHelper.ConvertProject(Project, name);

			Assert.Equal("1.2.3", project.PackageReferences.Single(x => x.Id == "vcredist2017").Version);
			Assert.Equal("[2.0,3)", project.PackageReferences.Single(x => x.Id == "constrained").Version);
		}

		[Fact]
		public void VersionComesFromPackagesConfigWhenDependencyHasNone()
		{
			var name = nameof(VersionComesFromPackagesConfigWhenDependencyHasNone);
			Prepare(name, Nuspec(@"<dependency id=""FromConfig"" />"), @"<packages><package id=""FromConfig"" version=""5.4.3"" /></packages>");

			var project = ConversionTestHelper.ConvertProject(Project, name);

			Assert.Equal("5.4.3", project.PackageReferences.Single(x => x.Id == "FromConfig").Version);
		}

		[Fact]
		public void PackagesConfigEntriesWithoutVersionOrIdDoNotCrash()
		{
			var name = nameof(PackagesConfigEntriesWithoutVersionOrIdDoNotCrash);
			Prepare(name, null,
				@"<packages><package id=""NoVersion"" /><package version=""1.0.0"" /><package id=""Fine"" version=""2.0.0"" /></packages>");

			var project = ConversionTestHelper.ConvertProject(Project, name);

			Assert.Null(project.PackageReferences.Single(x => x.Id == "NoVersion").Version);
			Assert.Equal("2.0.0", project.PackageReferences.Single(x => x.Id == "Fine").Version);
			Assert.DoesNotContain(project.PackageReferences, x => string.IsNullOrEmpty(x.Id));
		}
	}
}
