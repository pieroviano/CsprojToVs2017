using System.Linq;
using System.Xml.Linq;
using Project2015To2017.Caching;
using Project2015To2017.Migrate2017;
using Project2015To2017.Writing;
using Xunit;

namespace Project2015To2017.Tests
{
	public class BuildEventTest
	{
		private static string Wrap(string body) => $@"<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""{ConversionTestHelper.LegacyNamespace}"">
  <PropertyGroup>
    <Configuration Condition="" '$(Configuration)' == '' "">Debug</Configuration>
    <OutputType>Library</OutputType>
    <AssemblyName>Lib</AssemblyName>
    <RootNamespace>Lib</RootNamespace>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
{body}
</Project>";

		private static int EventProperties(XElement project) =>
			project.Elements("PropertyGroup").Elements()
				.Count(x => x.Name.LocalName == "PreBuildEvent" || x.Name.LocalName == "PostBuildEvent");

		[Fact]
		public void ConvertsMultiLinePostBuildEventToExecTarget()
		{
			var result = ConversionTestHelper.Convert(Wrap(@"<PropertyGroup><PostBuildEvent>xcopy ""$(TargetPath)"" ""$(SolutionDir)..\_bin\"" /y /c
xcopy ""$(TargetDir)$(TargetName).pdb"" ""$(SolutionDir)..\_bin\"" /y /c</PostBuildEvent></PropertyGroup>"));

			Assert.Equal(0, EventProperties(result));
			var target = Assert.Single(result.Elements("Target"));
			Assert.Equal("PostBuild", target.Attribute("Name").Value);
			Assert.Equal("PostBuildEvent", target.Attribute("AfterTargets").Value);
			Assert.Null(target.Attribute("BeforeTargets"));
			Assert.Null(target.Attribute("Condition"));
			var command = Assert.Single(target.Elements("Exec")).Attribute("Command").Value;
			Assert.Equal(@"xcopy ""$(TargetPath)"" ""$(SolutionDir)..\_bin\"" /y /c" + "\n" +
				@"xcopy ""$(TargetDir)$(TargetName).pdb"" ""$(SolutionDir)..\_bin\"" /y /c", command);
			// the serialized form must keep the line break and the quotes
			Assert.Contains("&#xA;", result.ToString());
			Assert.Contains("&quot;$(TargetPath)&quot;", result.ToString());
		}

		[Theory]
		[InlineData("PreBuildEvent", "PreBuild", "BeforeTargets")]
		[InlineData("PostBuildEvent", "PostBuild", "AfterTargets")]
		public void ConvertsEventUsingTheMatchingHook(string property, string targetName, string hook)
		{
			var result = ConversionTestHelper.Convert(
				Wrap($@"<PropertyGroup><{property}>
    ""$(ProjectDir)run.bat"" ""$(TargetDir)""
    </{property}></PropertyGroup>"), name: nameof(ConvertsEventUsingTheMatchingHook) + property);

			Assert.Equal(0, EventProperties(result));
			var target = Assert.Single(result.Elements("Target"));
			Assert.Equal(targetName, target.Attribute("Name").Value);
			Assert.Equal(property, target.Attribute(hook).Value);
			Assert.Equal(@"""$(ProjectDir)run.bat"" ""$(TargetDir)""", target.Element("Exec").Attribute("Command").Value);
		}

		[Fact]
		public void ConvertsBothEvents()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				"<PropertyGroup><PreBuildEvent>echo pre</PreBuildEvent><PostBuildEvent>echo post</PostBuildEvent></PropertyGroup>"));

			Assert.Equal(0, EventProperties(result));
			Assert.Equal(new[] { "PreBuild", "PostBuild" }, result.Elements("Target").Select(x => x.Attribute("Name").Value));
		}

		[Theory]
		[InlineData("<PostBuildEvent />")]
		[InlineData("<PostBuildEvent></PostBuildEvent>")]
		[InlineData("<PostBuildEvent>   \n   </PostBuildEvent>")]
		public void DropsEmptyEvents(string emptyEvent)
		{
			var result = ConversionTestHelper.Convert(
				Wrap($"<PropertyGroup>{emptyEvent}<PreBuildEvent /></PropertyGroup>"),
				name: nameof(DropsEmptyEvents) + emptyEvent.Length);

			Assert.Equal(0, EventProperties(result));
			Assert.Empty(result.Elements("Target"));
			Assert.DoesNotContain("BuildEvent", result.ToString());
		}

		[Fact]
		public void KeepsSingleCopyWhenSetInSeveralGroups()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				@"<PropertyGroup><PostBuildEvent>echo first</PostBuildEvent></PropertyGroup>
<PropertyGroup><PostBuildEvent>echo second</PostBuildEvent></PropertyGroup>
<PropertyGroup><PostBuildEvent>echo second</PostBuildEvent></PropertyGroup>"));

			Assert.Equal(0, EventProperties(result));
			var target = Assert.Single(result.Elements("Target"));
			// MSBuild evaluation: the last assignment wins
			Assert.Equal("echo second", target.Element("Exec").Attribute("Command").Value);
		}

		[Fact]
		public void KeepsGroupConditionOnTarget()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				@"<PropertyGroup Condition="" '$(Configuration)' == 'Debug' ""><PostBuildEvent>echo debug</PostBuildEvent></PropertyGroup>
<PropertyGroup Condition="" '$(Configuration)' == 'Release' ""><PostBuildEvent>echo release</PostBuildEvent></PropertyGroup>"));

			Assert.Equal(0, EventProperties(result));
			var targets = result.Elements("Target").ToArray();
			Assert.Equal(2, targets.Length);
			Assert.Equal(2, targets.Select(x => x.Attribute("Name").Value).Distinct().Count());
			var debug = targets.Single(x => x.Element("Exec").Attribute("Command").Value == "echo debug");
			var release = targets.Single(x => x.Element("Exec").Attribute("Command").Value == "echo release");
			Assert.Equal("'$(Configuration)' == 'Debug'", debug.Attribute("Condition").Value);
			Assert.Equal("'$(Configuration)' == 'Release'", release.Attribute("Condition").Value);
			Assert.All(targets, x => Assert.Equal("PostBuildEvent", x.Attribute("AfterTargets").Value));
		}

		[Fact]
		public void CombinesElementAndGroupConditions()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				@"<PropertyGroup Condition=""'$(Configuration)' == 'Debug'""><PostBuildEvent Condition=""'$(OS)' == 'Windows_NT'"">echo x</PostBuildEvent></PropertyGroup>"));

			var target = Assert.Single(result.Elements("Target"));
			Assert.Equal("('$(Configuration)' == 'Debug') and ('$(OS)' == 'Windows_NT')", target.Attribute("Condition").Value);
		}

		[Fact]
		public void ConditionalEventOverridesEarlierUnconditionalOne()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				@"<PropertyGroup><PostBuildEvent>echo always</PostBuildEvent></PropertyGroup>
<PropertyGroup Condition=""'$(Configuration)' == 'Release'""><PostBuildEvent></PostBuildEvent></PropertyGroup>"));

			// Release disables the event: the unconditional target must not run there, and no empty target is created
			var target = Assert.Single(result.Elements("Target"));
			Assert.Equal("echo always", target.Element("Exec").Attribute("Command").Value);
			Assert.Equal("!('$(Configuration)' == 'Release')", target.Attribute("Condition").Value);
		}

		[Fact]
		public void AvoidsNameCollisionWithExistingTarget()
		{
			var result = ConversionTestHelper.Convert(Wrap(
				@"<PropertyGroup><PostBuildEvent>echo post</PostBuildEvent></PropertyGroup>
<Target Name=""PostBuild"" AfterTargets=""Build""><Message Text=""mine"" /></Target>"));

			var targets = result.Elements("Target").ToArray();
			Assert.Equal(2, targets.Length);
			Assert.Equal(2, targets.Select(x => x.Attribute("Name").Value).Distinct().Count());
			Assert.Single(targets, x => x.Element("Message") != null && x.Attribute("Name").Value == "PostBuild");
			Assert.Single(targets, x => x.Element("Exec") != null && x.Attribute("Name").Value == "PostBuild2");
		}

		[Fact]
		public void RepeatedProcessingOfTheSameProjectDoesNotDuplicate()
		{
			var file = ConversionTestHelper.WriteProject(Wrap(
				"<PropertyGroup><PreBuildEvent>echo pre</PreBuildEvent><PostBuildEvent>echo post</PostBuildEvent></PropertyGroup>"),
				nameof(RepeatedProcessingOfTheSameProjectDoesNotDuplicate));
			var options = new ConversionOptions { ProjectCache = new DefaultProjectCache() };

			string first = null;
			for (var pass = 0; pass < 4; pass++)
			{
				// a new converter per pass: one converter transforms a file only once, the shared cache hands back the same Project
				var project = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, options).ProcessProjectFile(file, null);
				var xml = new ProjectWriter().CreateXml(project);
				first = first ?? xml.ToString();
				Assert.Equal(first, xml.ToString());
				Assert.Equal(0, EventProperties(xml));
				Assert.Equal(2, xml.Elements("Target").Count());
			}
		}

		[Fact]
		public void LeavesModernProjectsAlone()
		{
			const string modern = @"<Project Sdk=""Microsoft.NET.Sdk"">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <PostBuildEvent>echo post</PostBuildEvent>
  </PropertyGroup>
</Project>";
			var result = ConversionTestHelper.Convert(modern);

			Assert.Equal(1, EventProperties(result));
			Assert.Empty(result.Elements("Target"));
		}
	}
}
