using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Project2015To2017.Tests
{
	public class LegacyMetadataPropertiesTest
	{
		[Theory]
		[InlineData("ProductVersion", "8.0.30703")]
		[InlineData("ProductVersion", "9.0.21022")]
		[InlineData("ProductVersion", "")]
		[InlineData("FileUpgradeFlags", "")]
		[InlineData("UpgradeBackupLocation", "")]
		public void LegacyProjectDropsVisualStudioMetadata(string property, string value)
		{
			var xml = $@"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
    <{property}>{value}</{property}>
    <NoWarn>1591</NoWarn>
  </PropertyGroup>
  <PropertyGroup Condition=""'$(Configuration)' == 'Debug'"">
    <{property} Condition=""'$(Configuration)' == 'Debug'"">{value}</{property}>
  </PropertyGroup>
</Project>";
			var result = ConversionTestHelper.Convert(xml, nameof(LegacyProjectDropsVisualStudioMetadata) + property + value.Length);

			Assert.Empty(result.Elements("PropertyGroup").Elements(property));
			Assert.Single(result.Elements("PropertyGroup").Elements("NoWarn"));
		}

		[Fact]
		public void ModernProjectDropsProductVersion()
		{
			const string xml = @"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ProductVersion>8.0.30703</ProductVersion>
    <Version>2.0.0</Version>
  </PropertyGroup>
</Project>";
			var result = ConversionTestHelper.Convert(xml);

			Assert.Empty(result.Elements("PropertyGroup").Elements("ProductVersion"));
			Assert.Single(result.Elements("PropertyGroup").Elements("Version"));
		}
	}
}
