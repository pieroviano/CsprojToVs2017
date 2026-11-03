using System.IO;
using System.Linq;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017;
using Project2015To2017.Migrate2017.Transforms;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>Opt-in removal of Reference items hinting into a packages\Id.Version\ folder of a known package (#272).</summary>
	public class PackageDllReferencesRemovalTest
	{
		private static Project Build(string hintPath, params string[] packageIds)
		{
			return new Project
			{
				AssemblyReferences = new[]
				{
					new AssemblyReference {Include = "Lib, Version=1.0.0.0, Culture=neutral", HintPath = hintPath},
					new AssemblyReference {Include = "System.Net.Http"}
				},
				PackageReferences = packageIds.Select(x => new PackageReference {Id = x, Version = "1.0.0"}).ToArray(),
				FilePath = new FileInfo(@".\dummy.csproj")
			};
		}

		[Theory]
		[InlineData(@"..\..\..\packages\Autofac.4.2.1\lib\net45\Autofac.dll")]
		[InlineData(@"..\packages\autofac.4.2.1-beta1\lib\net45\Autofac.dll")]
		[InlineData(@"../../packages/Autofac.4.2.1/lib/net45/Autofac.dll")]
		[InlineData(@"$(SolutionDir)packages\Autofac.4.2.1\lib\net45\Autofac.dll")]
		[InlineData(@"C:\somewhere\else\packages\Autofac.4.2\lib\Autofac.dll")]
		public void RemovesReferenceHintingIntoAKnownPackageFolder(string hintPath)
		{
			var project = Build(hintPath, "Autofac");

			new AssemblyFilterPackageVersionedHintPathTransformation().Transform(project);

			var remaining = Assert.Single(project.AssemblyReferences);
			Assert.Equal("System.Net.Http", remaining.Include);
		}

		[Theory]
		[InlineData(@"..\packages\Autofac.4.2.1\lib\net45\Autofac.dll", "Other.Package")]
		[InlineData(@"..\packages\Autofac.Extras.Plugins.1.0.0\lib\Autofac.dll", "Autofac")]
		[InlineData(@"..\libs\Autofac.4.2.1\Autofac.dll", "Autofac")]
		[InlineData(@"..\packages\Autofac\Autofac.dll", "Autofac")]
		[InlineData(null, "Autofac")]
		public void KeepsReferencesWhosePackageIsNotKnownOrPathDoesNotMatch(string hintPath, string packageId)
		{
			var project = Build(hintPath, packageId);

			new AssemblyFilterPackageVersionedHintPathTransformation().Transform(project);

			Assert.Equal(2, project.AssemblyReferences.Count);
		}

		[Fact]
		public void KeepsReferencesWhenProjectHasNoPackages()
		{
			var project = Build(@"..\packages\Autofac.4.2.1\lib\Autofac.dll");

			new AssemblyFilterPackageVersionedHintPathTransformation().Transform(project);

			Assert.Equal(2, project.AssemblyReferences.Count);
		}

		private const string ProjectXml = @"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include=""Autofac, Version=4.2.1.0, Culture=neutral, PublicKeyToken=17863af14b0044da, processorArchitecture=MSIL"">
      <HintPath>..\..\..\packages\Autofac.4.2.1\lib\net45\Autofac.dll</HintPath>
      <Private>True</Private>
    </Reference>
    <Reference Include=""Unknown"">
      <HintPath>..\..\..\packages\Unknown.1.0.0\lib\Unknown.dll</HintPath>
    </Reference>
  </ItemGroup>
</Project>";

		private static Project Convert(bool optIn, string name)
		{
			var dir = Path.Combine("TestFiles", "Generated", name);
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "packages.config"), @"<packages><package id=""Autofac"" version=""4.2.1"" /></packages>");
			return ConversionTestHelper.ConvertProject(ProjectXml, name,
				new ConversionOptions {RemovePackageDllReferences = optIn});
		}

		[Fact]
		public void IsOffByDefault()
		{
			Assert.False(new ConversionOptions().RemovePackageDllReferences);
			var project = Convert(false, nameof(IsOffByDefault));

			Assert.Contains(project.AssemblyReferences, x => x.Include.StartsWith("Autofac"));
		}

		[Fact]
		public void PipelineRemovesOnlyKnownPackageReferencesWhenOptedIn()
		{
			var project = Convert(true, nameof(PipelineRemovesOnlyKnownPackageReferencesWhenOptedIn));

			Assert.DoesNotContain(project.AssemblyReferences, x => x.Include.StartsWith("Autofac"));
			Assert.Contains(project.AssemblyReferences, x => x.Include == "Unknown");
			Assert.Single(project.PackageReferences, x => x.Id == "Autofac");
		}
	}
}
