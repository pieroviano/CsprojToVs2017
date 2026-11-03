using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Analysis;
using Project2015To2017.Analysis.Diagnostics;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>W012 (files kept out by Compile Remove, #94/#141) and W013 (nuspec version ranges, #141) plus the documentation link.</summary>
	public class W012W013DiagnosticsTest
	{
		private const string Header = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion></PropertyGroup>";

		[Fact]
		public void W012ReportsFilesNotIncludedBefore()
		{
			var results = Convert(Header + "<ItemGroup><Compile Include=\"A.cs\" /></ItemGroup></Project>",
				new[] { "A.cs", "Stray.cs", "sub\\Old(1).cs" }, null, out _);

			var w012 = results.Where(r => r.Code == "W012").ToList();
			Assert.Equal(2, w012.Count);
			Assert.Contains(w012, r => r.Message.Contains("'Stray.cs'"));
			Assert.Contains(w012, r => r.Message.Contains("'sub\\Old(1).cs'"));
		}

		[Theory]
		[InlineData("<Compile Include=\"**\\*.cs\" />")]
		[InlineData("<Compile Include=\"*.cs\" /><Compile Include=\"sub\\*.cs\" />")]
		public void W012DoesNotFireForFilesCoveredByAnExistingWildcard(string compile)
		{
			var results = Convert(Header + "<ItemGroup>" + compile + "</ItemGroup></Project>",
				new[] { "A.cs", "Stray.cs", "sub\\B.cs" }, null, out _);

			Assert.DoesNotContain(results, r => r.Code == "W012");
		}

		[Fact]
		public void W012DoesNotFireWhenEveryFileWasIncluded()
		{
			var results = Convert(Header + "<ItemGroup><Compile Include=\"A.cs\" /><Compile Include=\"B.cs\" /></ItemGroup></Project>",
				new[] { "A.cs", "B.cs" }, null, out _);

			Assert.DoesNotContain(results, r => r.Code == "W012");
		}

		[Fact]
		public void W012IgnoresRemoveItemsWithoutAFileAndWildcardRemoves()
		{
			Directory.CreateDirectory(Path.Combine("TestFiles", "Generated"));
			var project = new Project
			{
				FilePath = new FileInfo(Path.Combine("TestFiles", "Generated", "w012_x.csproj")),
				ItemGroups = new List<XElement>
				{
					new XElement("ItemGroup",
						new XElement("Compile", new XAttribute("Remove", "Missing.cs")),
						new XElement("Compile", new XAttribute("Remove", "bin\\**")))
				}
			};

			Assert.Empty(new W012ExcludedFilesDiagnostic().Analyze(project));
		}

		[Theory]
		[InlineData("[2.1, 3)", true)]
		[InlineData("(1.0,)", true)]
		[InlineData("[1.0]", true)]
		[InlineData("1.0,2.0", true)]
		[InlineData("2.1.0", false)]
		[InlineData("1.0-beta", false)]
		[InlineData("", false)]
		[InlineData(null, false)]
		public void W013RangeDetection(string version, bool isRange)
		{
			Assert.Equal(isRange, W013NuspecVersionRangesDiagnostic.IsRange(version));
		}

		[Fact]
		public void W013ReportsOnlyRangedNuspecDependencies()
		{
			var nuspec = @"<?xml version=""1.0""?><package><metadata><id>P</id><version>1.0.0</version><authors>a</authors><description>d</description>
<dependencies>
<dependency id=""Ranged"" version=""[2.1, 3)"" />
<dependency id=""Plain"" version=""1.2.3"" />
<dependency id=""Open"" version=""(1.0,)"" />
</dependencies></metadata></package>";

			var results = Convert(Header + "<ItemGroup><Compile Include=\"A.cs\" /></ItemGroup></Project>", new[] { "A.cs" }, nuspec, out var project);

			Assert.NotNull(project.PackageConfiguration);
			var w013 = results.Where(r => r.Code == "W013").ToList();
			Assert.Equal(2, w013.Count);
			Assert.Contains(w013, r => r.Message.Contains("'Ranged'") && r.Message.Contains("[2.1, 3)"));
			Assert.Contains(w013, r => r.Message.Contains("'Open'"));
			Assert.DoesNotContain(w013, r => r.Message.Contains("'Plain'"));
		}

		[Fact]
		public void W013IsSilentWithoutNuspec()
		{
			var results = Convert(Header + "<ItemGroup><Compile Include=\"A.cs\" /></ItemGroup></Project>", new[] { "A.cs" }, null, out _);

			Assert.DoesNotContain(results, r => r.Code == "W013");
		}

		[Fact]
		public void NewDiagnosticsAreRegisteredAndDocumentationUrlIsFixed()
		{
			Assert.Contains(DiagnosticSet.W012, DiagnosticSet.All);
			Assert.Contains(DiagnosticSet.W013, DiagnosticSet.All);
			Assert.Contains(DiagnosticSet.W012, Vs15DiagnosticSet.All);
			Assert.EndsWith("#diagnostics", DiagnosticBase.DocumentationUrl);
		}

		[Fact]
		public void LoggerReporterAppendsTheDocumentationLink()
		{
			var logger = new CapturingLogger();
			var reporter = new LoggerReporter(logger);
			var result = new DiagnosticResult { Code = "W012", Message = "text", Location = new DiagnosticLocation() };

			reporter.Report(new[] { result }, reporter.DefaultOptions);

			Assert.Contains(DiagnosticBase.DocumentationUrl, logger.Text);
		}

		private static IReadOnlyList<IDiagnosticResult> Convert(string xml, string[] files, string nuspec, out Project project,
			[CallerMemberName] string name = "")
		{
			var dir = Path.Combine("TestFiles", "Generated", "Diag_" + name + "_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			foreach (var file in files)
			{
				var path = Path.Combine(dir, file);
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, "class C {}");
			}

			if (nuspec != null)
			{
				File.WriteAllText(Path.Combine(dir, "P.nuspec"), nuspec);
			}

			var csproj = Path.Combine(dir, "P.csproj");
			File.WriteAllText(csproj, xml);
			project = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, null).ProcessProjectFile(new FileInfo(csproj), null);

			var converted = project;
			return DiagnosticSet.GenericProjectIssues.SelectMany(d => d.Analyze(converted)).ToList();
		}

		private sealed class CapturingLogger : ILogger
		{
			public string Text { get; private set; } = "";

			public System.IDisposable BeginScope<TState>(TState state) => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, System.Exception exception, System.Func<TState, System.Exception, string> formatter)
			{
				Text += formatter(state, exception);
			}
		}
	}
}
