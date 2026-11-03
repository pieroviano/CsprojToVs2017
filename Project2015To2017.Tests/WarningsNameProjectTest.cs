using System.IO;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Migrate2017.Transforms;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>Warnings and errors must say which project they are about when converting a whole solution (#264).</summary>
	public class WarningsNameProjectTest
	{
		[Fact]
		public void MultipleNuspecsErrorNamesProject()
		{
			var dir = NewDirectory();
			File.WriteAllText(Path.Combine(dir, "a.nuspec"), "<package/>");
			File.WriteAllText(Path.Combine(dir, "b.nuspec"), "<package/>");
			var logger = new DummyLogger();

			new NuSpecReader(logger).Read(new FileInfo(Path.Combine(dir, "Named.csproj")));

			Assert.Contains("Named.csproj", Assert.Single(logger.LogEntries));
		}

		[Fact]
		public void WildcardIncludeWarningNamesProject()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var project = Read(NewDirectory(), "<ItemGroup><Compile Include=\"**/*.cs\" /></ItemGroup>");

			new FileTransformation(logger).Transform(project);

			var warning = Assert.Single(logger.LogEntries);
			Assert.Contains("Wildcard.csproj", warning);
		}

		[Fact]
		public void MultipleBeforeBuildTargetsWarningNamesProject()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var project = Read(NewDirectory(),
				"<Target Name=\"BeforeBuild\"/><Target Name=\"BeforeBuild\"/>");

			new BrokenHookTargetsTransformation(logger).Transform(project);

			Assert.Contains("Wildcard.csproj", Assert.Single(logger.LogEntries));
		}

		private static string NewDirectory()
		{
			var dir = Path.Combine(Path.GetTempPath(), "W_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			return dir;
		}

		private static Definition.Project Read(string dir, string content)
		{
			var path = Path.Combine(dir, "Wildcard.csproj");
			File.WriteAllText(path, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion></PropertyGroup>
  {content}
</Project>");
			return new ProjectReader().Read(path);
		}
	}
}
