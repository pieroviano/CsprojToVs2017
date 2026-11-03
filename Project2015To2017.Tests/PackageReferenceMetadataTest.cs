using System.IO;
using System.Linq;
using System.Xml.Linq;
using Project2015To2017.Definition;
using Project2015To2017.Reading;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>PackageReference item metadata survives the conversion (#268, #278).</summary>
	public class PackageReferenceMetadataTest
	{
		private static string Wrap(string body) => $@"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <Configuration Condition="" '$(Configuration)' == '' "">Debug</Configuration>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <RootNamespace>Lib</RootNamespace>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
  <ItemGroup>
{body}
  </ItemGroup>
</Project>";

		private static XElement Package(XElement project, string id) =>
			project.Elements("ItemGroup").Elements("PackageReference").Single(x => x.Attribute("Include").Value == id);

		[Theory]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""2.9.6"" PrivateAssets=""All"" />", "PrivateAssets", "All")]
		[InlineData(@"<PackageReference Include=""Pkg"" GeneratePathProperty=""true""><Version>2.38.0.2</Version></PackageReference>", "GeneratePathProperty", "true")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0""><PrivateAssets>compile;runtime</PrivateAssets></PackageReference>", "PrivateAssets", "compile;runtime")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0""><IncludeAssets>runtime; build</IncludeAssets></PackageReference>", "IncludeAssets", "runtime; build")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0"" ExcludeAssets=""contentFiles"" />", "ExcludeAssets", "contentFiles")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0"" privateassets=""none"" />", "privateassets", "none")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0"" Aliases=""Foo"" NoWarn=""NU1701"" />", "NoWarn", "NU1701")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0""><SomeCustomMetadata>x</SomeCustomMetadata></PackageReference>", "SomeCustomMetadata", "x")]
		[InlineData(@"<PackageReference Include=""Pkg"" Version=""1.0.0"" Condition="" '$(Configuration)' == 'Debug' "" />", "Condition", " '$(Configuration)' == 'Debug' ")]
		public void KeepsMetadataWhateverItsFormAndCasing(string reference, string name, string value)
		{
			var result = ConversionTestHelper.Convert(Wrap(reference), "Metadata_" + (uint) reference.GetHashCode());

			var package = Package(result, "Pkg");
			Assert.Equal(value, package.Attribute(name)?.Value);
			Assert.NotNull(package.Attribute("Version"));
			// metadata is not duplicated as a child element
			Assert.Empty(package.Elements());
		}

		[Fact]
		public void KeepsAllMetadataOfAReference()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				@"<PackageReference Include=""Pkg"" Version=""1.0.0"" PrivateAssets=""all"" GeneratePathProperty=""true""><IncludeAssets>build</IncludeAssets></PackageReference>"));

			var package = Package(result, "Pkg");
			Assert.Equal("all", package.Attribute("PrivateAssets").Value);
			Assert.Equal("true", package.Attribute("GeneratePathProperty").Value);
			Assert.Equal("build", package.Attribute("IncludeAssets").Value);
		}

		[Theory]
		[InlineData("all", true)]
		[InlineData("All", true)]
		[InlineData("compile;all", true)]
		[InlineData("compile;runtime", false)]
		[InlineData("none", false)]
		public void IsDevelopmentDependencyReflectsPrivateAssetsAll(string privateAssets, bool expected)
		{
			var file = ConversionTestHelper.WriteProject(
				Wrap($@"<PackageReference Include=""Pkg"" Version=""1.0.0"" PrivateAssets=""{privateAssets}"" />"),
				"IsDevelopmentDependency_" + privateAssets.Replace(';', '_'));
			var project = new ProjectReader().Read(file.FullName);

			var package = project.PackageReferences.Single();
			Assert.Equal(expected, package.IsDevelopmentDependency);
			Assert.Equal(privateAssets, package.GetMetadata("PRIVATEASSETS"));
		}

		[Fact]
		public void PackagesConfigDevelopmentDependencyStillBecomesPrivateAssets()
		{
			var dir = Path.Combine("TestFiles", "Generated", nameof(PackagesConfigDevelopmentDependencyStillBecomesPrivateAssets));
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "packages.config"),
				@"<packages><package id=""Dev"" version=""1.0.0"" developmentDependency=""true"" /><package id=""Normal"" version=""2.0.0"" /></packages>");

			var result = ConversionTestHelper.Convert(Wrap(""));

			Assert.Equal("all", Package(result, "Dev").Element("PrivateAssets")?.Value);
			Assert.Empty(Package(result, "Normal").Elements());
		}

		[Fact]
		public void NewPackageReferencesHaveNoMetadata()
		{
			var reference = new PackageReference {Id = "x"};
			Assert.Empty(reference.Metadata);
			Assert.Null(reference.GetMetadata("PrivateAssets"));
		}
	}
}
