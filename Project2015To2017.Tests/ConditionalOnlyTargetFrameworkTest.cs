using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>
	/// Projects whose only TargetFrameworkVersion values are conditional have no single answer (#171): the tool must
	/// not guess or crash; it reports the candidates, asks the callback, and honours explicit target frameworks.
	/// </summary>
	public class ConditionalOnlyTargetFrameworkTest
	{
		[Theory]
		[InlineData("!$(DefineConstants.Contains('NET45'))", "$(DefineConstants.Contains('NET45'))", "v4.0", "v4.5", "net40", "net45")]
		[InlineData("'$(Configuration)' == 'Debug'", "'$(Configuration)' == 'Release'", "v4.6.1", "v4.7.2", "net461", "net472")]
		public void WithoutCallbackLogsAnErrorNamingProjectAndCandidatesAndDoesNotThrow(
			string condition1, string condition2, string version1, string version2, string tfm1, string tfm2)
		{
			var logger = new DummyLogger();

			var project = Read(Xml(condition1, condition2, version1, version2), logger, null);

			Assert.NotNull(project);
			Assert.Empty(project.TargetFrameworks);
			var error = Assert.Single(logger.LogEntries);
			Assert.Contains("TargetFramework cannot be determined", error);
			Assert.Contains("Proj.csproj", error);
			Assert.Contains(tfm1, error);
			Assert.Contains(tfm2, error);
			Assert.Contains(condition1, error);
		}

		[Fact]
		public void CallbackReceivesEveryConditionalVariantAndItsAnswerIsUsed()
		{
			var received = new List<(string[] frameworks, string condition)>();
			var project = Read(Xml("!$(DefineConstants.Contains('NET45'))", "$(DefineConstants.Contains('NET45'))", "v4.0", "v4.5"),
				new DummyLogger(),
				(p, found) =>
				{
					received.AddRange(found.Select(x => (x.frameworks.ToArray(), x.condition)));
					p.TargetFrameworks.Add("net45");
					return true;
				});

			Assert.Equal(new[] { "net40", "net45" }, received.SelectMany(x => x.frameworks).OrderBy(x => x).ToArray());
			Assert.All(received, x => Assert.False(string.IsNullOrEmpty(x.condition)));
			Assert.Equal(new[] { "net45" }, project.TargetFrameworks.ToArray());
		}

		[Fact]
		public void DecliningCallbackSkipsTheProject()
		{
			var project = Read(Xml("'$(A)' == '1'", "'$(A)' == '2'", "v4.0", "v4.5"), new DummyLogger(), (p, found) => false);

			Assert.Null(project);
		}

		[Fact]
		public void ExplicitTargetFrameworksOverrideTheConditionalOnesInTheConvertedProject()
		{
			var xml = Xml("!$(DefineConstants.Contains('NET45'))", "$(DefineConstants.Contains('NET45'))", "v4.0", "v4.5");

			var output = ConversionTestHelper.Convert(xml, options: new ConversionOptions { TargetFrameworks = new[] { "net40", "net45" } });

			Assert.Equal("net40;net45", output.Descendants("TargetFrameworks").Single().Value);
		}

		private static string Xml(string condition1, string condition2, string version1, string version2) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <TargetFrameworkVersion Condition="" {condition1} "">{version1}</TargetFrameworkVersion>
    <TargetFrameworkVersion Condition="" {condition2} "">{version2}</TargetFrameworkVersion>
  </PropertyGroup>
</Project>";

		private static Definition.Project Read(string xml, ILogger logger, UnknownTargetFrameworkCallback callback, [CallerMemberName] string name = "")
		{
			var dir = Path.Combine(Path.GetTempPath(), "TF_" + name + "_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			var path = Path.Combine(dir, "Proj.csproj");
			File.WriteAllText(path, xml);
			return new ProjectReader(logger, new ConversionOptions { UnknownTargetFrameworkCallback = callback }).Read(path);
		}
	}
}
