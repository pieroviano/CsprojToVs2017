using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Project2015To2017.Tests
{
	public class PropertyDeduplicationTransformationTest
	{
		private static string Legacy(string groups) => $@"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <RootNamespace>Lib</RootNamespace>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
{groups}
</Project>";

		[Fact]
		public void DoesNotHoistPropertiesOfTheOnlyConditionalGroup()
		{
			var result = ConversionTestHelper.Convert(Legacy(
				@"<PropertyGroup Condition=""'$(Configuration)' == 'Debug'""><NoWarn>1591</NoWarn></PropertyGroup>"));

			var group = Assert.Single(result.Elements("PropertyGroup"), x => x.Element("NoWarn") != null);
			Assert.Equal("'$(Configuration)' == 'Debug'", group.Attribute("Condition")?.Value);
		}

		[Fact]
		public void HoistsPropertiesEqualInEveryConditionalGroup()
		{
			var result = ConversionTestHelper.Convert(Legacy(
				@"<PropertyGroup Condition=""'$(Configuration)' == 'Debug'""><NoWarn>1591</NoWarn></PropertyGroup>
<PropertyGroup Condition=""'$(Configuration)' == 'Release'""><NoWarn>1591</NoWarn></PropertyGroup>"));

			var noWarn = result.Elements("PropertyGroup").Elements("NoWarn").ToArray();
			Assert.Single(noWarn);
			Assert.Null(noWarn[0].Parent.Attribute("Condition"));
		}
	}
}
