using System.Linq;
using System.Xml.Linq;
using Project2015To2017.Migrate2017;
using Xunit;

namespace Project2015To2017.Tests
{
	public class DocumentationFileModernizeTest
	{
		private static XElement Modernize(string groups, string assemblyName = "Lib", string name = "")
		{
			var assembly = assemblyName == null ? "" : $"<AssemblyName>{assemblyName}</AssemblyName>";
			var xml = $@"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    {assembly}
  </PropertyGroup>
{groups}
</Project>";
			return ConversionTestHelper.Convert(xml, name, set: Vs15ModernizationTransformationSet.Instance);
		}

		private static string[] Values(XElement project, string property) =>
			project.Elements("PropertyGroup").Elements(property).Select(x => x.Value).ToArray();

		[Theory]
		[InlineData(@"bin\$(Configuration)\Lib.xml")]
		[InlineData(@"bin/$(Configuration)/Lib.xml")]
		[InlineData(@"bin\$(Configuration)\lib.XML")]
		[InlineData(@"bin\$(Configuration)\$(AssemblyName).xml")]
		[InlineData(@"bin\$(Configuration)\$(TargetFramework)\Lib.xml")]
		public void DefaultDocumentationFileBecomesGenerateDocumentationFile(string path)
		{
			var result = Modernize($"<PropertyGroup><DocumentationFile>{path}</DocumentationFile></PropertyGroup>",
				name: "Default" + path.GetHashCode());

			Assert.Empty(Values(result, "DocumentationFile"));
			Assert.Equal(new[] { "true" }, Values(result, "GenerateDocumentationFile"));
		}

		[Theory]
		[InlineData(@"bin\$(Configuration)\Other.xml")]
		[InlineData(@"bin\$(Configuration)\Lib.Documentation.xml")]
		[InlineData(@"docs\Lib.xml")]
		[InlineData(@"bin\Docs\$(Configuration)\Lib.xml")]
		[InlineData(@"bin\$(Configuration)\Sub\Lib.xml")]
		[InlineData(@"Lib.xml")]
		[InlineData(@"bin\$(Configuration)\Lib.txt")]
		public void CustomDocumentationFileIsKept(string path)
		{
			var result = Modernize($"<PropertyGroup><DocumentationFile>{path}</DocumentationFile></PropertyGroup>",
				name: "Custom" + path.GetHashCode());

			Assert.Equal(new[] { path }, Values(result, "DocumentationFile"));
			Assert.Empty(Values(result, "GenerateDocumentationFile"));
		}

		[Fact]
		public void UsesProjectNameWhenAssemblyNameIsNotSet()
		{
			var result = Modernize(@"<PropertyGroup><DocumentationFile>bin\$(Configuration)\UsesProjectNameWhenAssemblyNameIsNotSet.xml</DocumentationFile></PropertyGroup>",
				assemblyName: null, name: nameof(UsesProjectNameWhenAssemblyNameIsNotSet));

			Assert.Equal(new[] { "true" }, Values(result, "GenerateDocumentationFile"));
		}

		[Fact]
		public void RespectsCustomAssemblyName()
		{
			var result = Modernize(@"<PropertyGroup><DocumentationFile>bin\$(Configuration)\Lib.xml</DocumentationFile></PropertyGroup>",
				assemblyName: "Different", name: nameof(RespectsCustomAssemblyName));

			Assert.Equal(new[] { @"bin\$(Configuration)\Lib.xml" }, Values(result, "DocumentationFile"));
		}

		[Fact]
		public void KeepsConditionOfConditionalDocumentationFile()
		{
			var result = Modernize(
				@"<PropertyGroup Condition=""'$(Configuration)' == 'Release'""><DocumentationFile>bin\$(Configuration)\Lib.xml</DocumentationFile></PropertyGroup>
<PropertyGroup Condition=""'$(Configuration)' == 'Debug'""><DocumentationFile>docs\debug.xml</DocumentationFile></PropertyGroup>",
				name: nameof(KeepsConditionOfConditionalDocumentationFile));

			var generate = Assert.Single(result.Elements("PropertyGroup"), x => x.Element("GenerateDocumentationFile") != null);
			Assert.Equal("'$(Configuration)' == 'Release'", generate.Attribute("Condition").Value);
			var custom = Assert.Single(result.Elements("PropertyGroup"), x => x.Element("DocumentationFile") != null);
			Assert.Equal("'$(Configuration)' == 'Debug'", custom.Attribute("Condition").Value);
		}
	}
}
