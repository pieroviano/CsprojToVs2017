using System.IO;
using Xunit;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>
	/// Explicit <see cref="ConversionOptions.TargetFrameworks"/> (the wizard's -t option and question, #275) mean
	/// there is nothing left to ask or report when the project's own target framework is ambiguous.
	/// </summary>
	public class ExplicitTargetFrameworksTest
	{
		private const string Ambiguous = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <TargetFrameworkVersion Condition=""'$(A)' == '1'"">v4.0</TargetFrameworkVersion>
    <TargetFrameworkVersion Condition=""'$(A)' == '2'"">v4.5</TargetFrameworkVersion>
  </PropertyGroup>
</Project>";

		[Theory]
		[InlineData("net48")]
		[InlineData("net40", "net45")]
		[InlineData("net48", "netstandard2.0", "net6.0")]
		public void ExplicitFrameworksSkipTheCallbackAndTheErrorAndAreUsed(params string[] frameworks)
		{
			var logger = new DummyLogger();
			var callbackCalls = 0;
			var options = new ConversionOptions
			{
				TargetFrameworks = frameworks,
				UnknownTargetFrameworkCallback = (p, found) => { callbackCalls++; return false; }
			};

			var project = new ProjectReader(logger, options).Read(Write(Ambiguous));

			Assert.NotNull(project);
			Assert.True(project.Valid);
			Assert.Equal(0, callbackCalls);
			Assert.Empty(logger.LogEntries);
			Assert.Equal(frameworks, project.TargetFrameworks);
		}

		[Fact]
		public void WithoutExplicitFrameworksTheCallbackIsStillAsked()
		{
			var callbackCalls = 0;
			var options = new ConversionOptions { UnknownTargetFrameworkCallback = (p, found) => { callbackCalls++; return true; } };

			new ProjectReader(new DummyLogger(), options).Read(Write(Ambiguous));

			Assert.Equal(1, callbackCalls);
		}

		private static string Write(string xml)
		{
			var dir = Path.Combine(Path.GetTempPath(), "ET_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			var path = Path.Combine(dir, "Proj.csproj");
			File.WriteAllText(path, xml);
			return path;
		}
	}
}
