using System.IO;
using System.Linq;
using System.Xml.Linq;
using Project2015To2017.Caching;
using Project2015To2017.Migrate2017;
using Project2015To2017.Writing;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>
	/// The same <c>Project</c> object can be run through the pipeline several times (project cache, wizard stages);
	/// the result must not accumulate repeated properties.
	/// </summary>
	public class RepeatedProcessingTest
	{
		private static string Legacy() => $@"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <RootNamespace>Lib</RootNamespace>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
    <ProductVersion>8.0.30703</ProductVersion>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include=""Properties\AssemblyInfo.cs"" />
  </ItemGroup>
</Project>";

		private static void AssertNoRepeatedProperties(XElement project)
		{
			foreach (var group in project.Elements("PropertyGroup"))
			{
				var repeated = group.Elements().GroupBy(x => x.Name.LocalName).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
				Assert.True(repeated.Length == 0, "Repeated properties: " + string.Join(", ", repeated));
			}
		}

		[Theory]
		[InlineData("[assembly: System.Reflection.AssemblyTitle(\"Title\")]\n")]
		[InlineData("[assembly: System.Reflection.AssemblyTitle(\"Title\")]\n[assembly: System.Reflection.AssemblyCompany(\"Co\")]\n[assembly: System.Reflection.AssemblyVersion(\"1.2.3.4\")]\n")]
		[InlineData("// nothing mappable\nclass A {}\n")]
		public void AssemblyInfoPropertiesAreNotRepeated(string assemblyInfo)
		{
			var name = nameof(AssemblyInfoPropertiesAreNotRepeated) + (assemblyInfo.Length);
			var file = ConversionTestHelper.WriteProject(Legacy(), name);
			Directory.CreateDirectory(Path.Combine(file.DirectoryName, "Properties"));
			File.WriteAllText(Path.Combine(file.DirectoryName, "Properties", "AssemblyInfo.cs"), assemblyInfo);

			var options = new ConversionOptions { ProjectCache = new DefaultProjectCache() };

			string first = null;
			for (var pass = 0; pass < 4; pass++)
			{
				// a new converter per pass: one converter transforms a file only once, the shared cache hands back the same Project
				var converter = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, options);
				var xml = new ProjectWriter().CreateXml(converter.ProcessProjectFile(file, null));
				AssertNoRepeatedProperties(xml);
				var props = string.Concat(xml.Elements("PropertyGroup"));
				first = first ?? props;
				Assert.Equal(first, props);
			}
		}

		[Fact]
		public void SamePropertyInSeveralUnconditionalGroupsIsNotRepeatedWithinAGroup()
		{
			var xml = ConversionTestHelper.Convert(Legacy().Replace("</Project>",
				"<PropertyGroup><NoWarn>1591</NoWarn></PropertyGroup><PropertyGroup><NoWarn>1591</NoWarn></PropertyGroup></Project>"));
			AssertNoRepeatedProperties(xml);
		}
	}
}
