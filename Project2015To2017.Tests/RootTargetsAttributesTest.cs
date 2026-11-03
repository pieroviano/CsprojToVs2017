using Xunit;

namespace Project2015To2017.Tests
{
	public class RootTargetsAttributesTest
	{
		private static string Legacy(string attributes) => $@"<Project ToolsVersion=""14.0"" {attributes} xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
  <Target Name=""CheckThings""><Message Text=""hi"" /></Target>
</Project>";

		[Theory]
		[InlineData("InitialTargets=\"CheckThings\"", "CheckThings")]
		[InlineData("InitialTargets=\"CheckThings;Other\"", "CheckThings;Other")]
		[InlineData("InitialTargets=\" CheckThings \" DefaultTargets=\"Build\"", "CheckThings")]
		public void LegacyProjectKeepsInitialTargets(string attributes, string expected)
		{
			var result = ConversionTestHelper.Convert(Legacy(attributes), nameof(LegacyProjectKeepsInitialTargets) + expected.Length + attributes.Length);

			Assert.Equal(expected, result.Attribute("InitialTargets")?.Value);
			Assert.Null(result.Attribute("DefaultTargets"));
			Assert.NotNull(result.Element("Target"));
		}

		[Theory]
		[InlineData("DefaultTargets=\"Build\"")]
		[InlineData("DefaultTargets=\"build\"")]
		[InlineData("")]
		public void DefaultBuildTargetIsDropped(string attributes)
		{
			var result = ConversionTestHelper.Convert(Legacy(attributes), nameof(DefaultBuildTargetIsDropped) + attributes.Length);

			Assert.Null(result.Attribute("DefaultTargets"));
			Assert.Null(result.Attribute("InitialTargets"));
		}

		[Theory]
		[InlineData("DefaultTargets=\"Rebuild\"", "Rebuild")]
		[InlineData("DefaultTargets=\"Clean;Build\"", "Clean;Build")]
		public void CustomDefaultTargetsAreKept(string attributes, string expected)
		{
			var result = ConversionTestHelper.Convert(Legacy(attributes), nameof(CustomDefaultTargetsAreKept) + expected.Length);

			Assert.Equal(expected, result.Attribute("DefaultTargets")?.Value);
		}

		[Fact]
		public void AlreadyModernProjectKeepsInitialAndCustomDefaultTargets()
		{
			const string xml = @"<Project Sdk=""Microsoft.NET.Sdk"" InitialTargets=""CheckThings"" DefaultTargets=""Pack"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
  <Target Name=""CheckThings""><Message Text=""hi"" /></Target>
</Project>";
			var result = ConversionTestHelper.Convert(xml);

			Assert.Equal("CheckThings", result.Attribute("InitialTargets")?.Value);
			Assert.Equal("Pack", result.Attribute("DefaultTargets")?.Value);
			Assert.Equal("Microsoft.NET.Sdk", result.Attribute("Sdk")?.Value);
		}

		[Fact]
		public void AlreadyModernProjectWithoutAttributesGetsNone()
		{
			const string xml = @"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>";
			var result = ConversionTestHelper.Convert(xml);

			Assert.Null(result.Attribute("InitialTargets"));
			Assert.Null(result.Attribute("DefaultTargets"));
		}
	}
}
