using System.IO;
using System.Linq;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>Test packages are never duplicated (#317); legacy MSTest assembly references are replaced by them, Coded UI projects are left alone (#89).</summary>
	public class TestProjectDuplicatesAndLegacyReferencesTest
	{
		private static string Project(string testProjectType, string items) => $@"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <ProjectTypeGuids>{{3AC096D0-A1C2-E12C-1390-A8335801FDAB}};{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}</ProjectTypeGuids>
    <OutputType>Library</OutputType>
    <AssemblyName>Tests</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>{testProjectType}
  </PropertyGroup>
  <ItemGroup>
{items}
  </ItemGroup>
</Project>";

		private const string MsTestFrameworkReference = @"<Reference Include=""Microsoft.VisualStudio.QualityTools.UnitTestFramework, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a, processorArchitecture=MSIL"" />";

		private static Definition.Project Convert(string xml, string name) =>
			ConversionTestHelper.ConvertProject(xml, name);

		private static void WithPackagesConfig(string name, string packages)
		{
			var dir = Path.Combine("TestFiles", "Generated", name);
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "packages.config"), $"<packages>{packages}</packages>");
		}

		[Theory]
		[InlineData("MSTest.TestAdapter", "MSTest.TestFramework")]
		[InlineData("mstest.testadapter", "MSTEST.TESTFRAMEWORK")]
		public void DoesNotDuplicateMsTestPackagesOfAnyCasingOrVersion(string adapter, string framework)
		{
			var name = "NoDuplicates_" + adapter.Length + framework[0];
			var project = Convert(Project("", $@"<PackageReference Include=""{adapter}""><Version>2.2.10</Version></PackageReference>
<PackageReference Include=""{framework}"" Version=""2.2.10"" />"), name);

			Assert.Single(project.PackageReferences, x => x.Id.ToLowerInvariant() == "mstest.testadapter");
			Assert.Single(project.PackageReferences, x => x.Id.ToLowerInvariant() == "mstest.testframework");
			Assert.All(project.PackageReferences.Where(x => x.Id.StartsWith("mstest", System.StringComparison.OrdinalIgnoreCase)),
				x => Assert.Equal("2.2.10", x.Version));
		}

		[Fact]
		public void DoesNotDuplicateMsTestPackagesFromPackagesConfig()
		{
			var name = nameof(DoesNotDuplicateMsTestPackagesFromPackagesConfig);
			WithPackagesConfig(name, @"<package id=""MSTest.TestAdapter"" version=""2.2.10"" /><package id=""MSTest.TestFramework"" version=""2.2.10"" />");

			var project = Convert(Project("", ""), name);

			Assert.Single(project.PackageReferences, x => x.Id == "MSTest.TestAdapter");
			Assert.Single(project.PackageReferences, x => x.Id == "MSTest.TestFramework");
			Assert.Equal("2.2.10", project.PackageReferences.Single(x => x.Id == "MSTest.TestFramework").Version);
		}

		[Fact]
		public void AddsOnlyTheMissingMsTestPackage()
		{
			var project = Convert(Project("", @"<PackageReference Include=""MSTest.TestFramework"" Version=""2.2.10"" />"), nameof(AddsOnlyTheMissingMsTestPackage));

			Assert.Single(project.PackageReferences, x => x.Id == "MSTest.TestFramework" && x.Version == "2.2.10");
			Assert.Single(project.PackageReferences, x => x.Id == "MSTest.TestAdapter");
			Assert.Single(project.PackageReferences, x => x.Id == "Microsoft.NET.Test.Sdk");
		}

		[Fact]
		public void AddsTestPackagesToAPlainTestProject()
		{
			var project = Convert(Project("", ""), nameof(AddsTestPackagesToAPlainTestProject));

			Assert.Equal(new[] {"Microsoft.NET.Test.Sdk", "MSTest.TestAdapter", "MSTest.TestFramework"},
				project.PackageReferences.Select(x => x.Id).OrderBy(x => x).ToArray());
		}

		[Theory]
		[InlineData("xunit")]
		[InlineData("NUnit")]
		[InlineData("NUnit3TestAdapter")]
		public void DoesNotAddMsTestToAProjectUsingAnotherFramework(string other)
		{
			var project = Convert(Project("", $@"<PackageReference Include=""{other}"" Version=""1.0.0"" />"), "OtherFramework_" + other);

			Assert.DoesNotContain(project.PackageReferences, x => x.Id.StartsWith("MSTest"));
			Assert.Single(project.PackageReferences, x => x.Id == "Microsoft.NET.Test.Sdk");
		}

		[Theory]
		[InlineData(@"<Reference Include=""Microsoft.VisualStudio.QualityTools.UnitTestFramework, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a, processorArchitecture=MSIL"" />")]
		[InlineData(@"<Reference Include=""Microsoft.VisualStudio.QualityTools.UnitTestFramework""><HintPath>..\..\Program Files (x86)\Microsoft Visual Studio 10.0\Common7\IDE\PublicAssemblies\Microsoft.VisualStudio.QualityTools.UnitTestFramework.dll</HintPath></Reference>")]
		[InlineData(@"<Reference Include=""microsoft.visualstudio.qualitytools.unittestframework, Version=14.0.0.0""><SpecificVersion>False</SpecificVersion></Reference>")]
		public void RemovesLegacyMsTestReferenceWhateverItsShape(string reference)
		{
			var project = Convert(Project("", reference + @"<Reference Include=""System"" />"), "LegacyRef_" + (uint) reference.GetHashCode());

			Assert.DoesNotContain(project.AssemblyReferences, x => x.Include.Contains("QualityTools", System.StringComparison.OrdinalIgnoreCase));
			Assert.Single(project.PackageReferences, x => x.Id == "MSTest.TestFramework");
		}

		[Fact]
		public void RemovesLegacyMsTestReferenceWhenFrameworkPackageWasAlreadyThere()
		{
			var project = Convert(Project("", MsTestFrameworkReference + @"<PackageReference Include=""MSTest.TestFramework"" Version=""2.2.10"" />"),
				nameof(RemovesLegacyMsTestReferenceWhenFrameworkPackageWasAlreadyThere));

			Assert.DoesNotContain(project.AssemblyReferences, x => x.Include.Contains("QualityTools"));
		}

		[Fact]
		public void KeepsLegacyReferenceWhenNoMsTestPackageReplacesIt()
		{
			var project = Convert(Project("", MsTestFrameworkReference + @"<PackageReference Include=""xunit"" Version=""2.4.1"" />"),
				nameof(KeepsLegacyReferenceWhenNoMsTestPackageReplacesIt));

			Assert.Contains(project.AssemblyReferences, x => x.Include.Contains("QualityTools"));
		}

		[Theory]
		[InlineData("\n    <TestProjectType>CodedUITest</TestProjectType>", "")]
		[InlineData("", @"<Reference Include=""Microsoft.VisualStudio.TestTools.UITest.Extension, Version=12.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a, processorArchitecture=MSIL"" />")]
		[InlineData("", @"<Reference Include=""Microsoft.VisualStudio.TestTools.UITesting, Version=12.0.0.0"" />")]
		public void KeepsCodedUiProjectReferencesAndAddsNoPackages(string testProjectType, string codedUiReference)
		{
			var project = Convert(Project(testProjectType, MsTestFrameworkReference + codedUiReference),
				"CodedUi_" + testProjectType.Length + codedUiReference.Length);

			Assert.Empty(project.PackageReferences);
			Assert.Contains(project.AssemblyReferences, x => x.Include.Contains("QualityTools"));
		}
	}
}
