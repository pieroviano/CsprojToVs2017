using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Xunit;
using Project2015To2017.Migrate2017;
using Project2015To2017.Transforms;
using Project2015To2017.Writing;

namespace Project2015To2017.Tests
{
	/// <summary>
	/// The modernization pass (#189 modernize command, #197 PCL to .NET Standard, #168 Guid/ComVisible, SolutionDir),
	/// driven through <see cref="MigrationFacility.ExecuteModernize"/>.
	/// </summary>
	public class ModernizeTest
	{
		private const string PortableImport = @"<Import Project=""$(MSBuildExtensionsPath32)\Microsoft\Portable\$(TargetFrameworkVersion)\Microsoft.Portable.CSharp.targets"" />";

		private static string Sdk(string body) => $@"<Project Sdk=""Microsoft.NET.Sdk"">{body}</Project>";

		private static string Tfm(string tfm, string extra = "") =>
			Sdk($"<PropertyGroup><TargetFramework>{tfm}</TargetFramework>{extra}</PropertyGroup>");

		[Fact]
		public void ModernizeUpgradesSdkProjectsAndSkipsLegacyOnesUntouched()
		{
			var legacy = Dir();
			const string legacyXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion><DebugType>full</DebugType></PropertyGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
</Project>";
			File.WriteAllText(Path.Combine(legacy, "Old.csproj"), legacyXml);
			var modern = Dir();
			File.WriteAllText(Path.Combine(modern, "New.csproj"), Tfm("net8.0", "<DebugType>full</DebugType>"));
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };

			new MigrationFacility(logger).ExecuteModernize(
				new[] { Path.Combine(legacy, "Old.csproj"), Path.Combine(modern, "New.csproj") }, Set(), null, new ProjectWriteOptions());

			Assert.DoesNotContain("DebugType", File.ReadAllText(Path.Combine(modern, "New.csproj")));
			Assert.Equal(legacyXml, File.ReadAllText(Path.Combine(legacy, "Old.csproj")));
			var warning = Assert.Single(logger.LogEntries, x => x.Contains("not SDK-style"));
			Assert.Contains("Old", warning);
		}

		[Fact]
		public void ModernizeHonoursBackupOption()
		{
			var dir = Dir();
			File.WriteAllText(Path.Combine(dir, "New.csproj"), Tfm("net8.0", "<DebugType>full</DebugType>"));

			new MigrationFacility(NoopLogger.Instance).ExecuteModernize(
				new[] { Path.Combine(dir, "New.csproj") }, Set(), null, new ProjectWriteOptions { MakeBackups = true });

			Assert.True(File.Exists(Path.Combine(dir, "Backup", "New.csproj.old")));
		}

		[Theory]
		[InlineData("<PropertyGroup><SolutionDir Condition=\"$(SolutionDir) == '' Or $(SolutionDir) == '*Undefined*'\">..\\</SolutionDir></PropertyGroup>", true)]
		[InlineData("<PropertyGroup Condition=\"'$(Configuration)' == 'Debug'\"><SolutionDir>..\\..\\</SolutionDir></PropertyGroup>", true)]
		[InlineData("<PropertyGroup><SolutionDir>..\\</SolutionDir></PropertyGroup><ItemGroup><None Include=\"$(SolutionDir)x.txt\" /></ItemGroup>", false)]
		[InlineData("<PropertyGroup><SolutionDir>..\\</SolutionDir><OutDir>$(SolutionDir)bin\\</OutDir></PropertyGroup>", false)]
		public void SolutionDirIsDroppedOnlyWhenNothingElseUsesIt(string extra, bool dropped)
		{
			var xml = Modernize(Sdk("<PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>" + extra));

			Assert.Equal(dropped, !xml.Descendants("SolutionDir").Any());
		}

		[Theory]
		[InlineData("portable-net45+win8", "netstandard1.1")]
		[InlineData("portable-win81+wp81", "netstandard1.0")]
		[InlineData("portable-win81+wpa81", "netstandard1.2")]
		[InlineData("portable-net451+win81", "netstandard1.2")]
		[InlineData("portable-net45+wp8", "netstandard1.0")]
		[InlineData("portable-net45+win8+wp8", "netstandard1.0")]
		[InlineData("portable-wp81+wpa81", "netstandard1.0")]
		[InlineData("portable-net45+win8+wpa81", "netstandard1.1")]
		[InlineData("portable-net451+win81+wpa81", "netstandard1.2")]
		[InlineData("portable-win81+wpa81+wp81", "netstandard1.0")]
		[InlineData("portable-net45+win8+wpa81+wp8", "netstandard1.0")]
		[InlineData("portable-wpa81+wp8+win8+net45", "netstandard1.0")] // platform order does not matter
		[InlineData("PORTABLE-NET45+WIN8", "netstandard1.1")]
		public void PortableTargetFrameworkIsMappedToTheDocumentedNetStandardAndTheImportRemoved(string pcl, string expected)
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };

			var xml = Modernize(Tfm(pcl).Replace("</Project>", PortableImport + "</Project>"), logger);

			Assert.Equal(expected, xml.Descendants("TargetFramework").Single().Value);
			Assert.DoesNotContain(xml.Descendants("Import"), x => x.Attribute("Project").Value.Contains("Portable"));
			Assert.Contains(logger.LogEntries, x => x.Contains("may not compile"));
		}

		[Theory]
		[InlineData("Profile7", "netstandard1.1")]
		[InlineData("Profile44", "netstandard1.2")]
		[InlineData("Profile111", "netstandard1.1")]
		[InlineData("Profile259", "netstandard1.0")]
		[InlineData("profile151", "netstandard1.2")]
		public void ProfilePropertyOfAMigratedPclIsMapped(string profile, string expected)
		{
			var xml = Modernize(Tfm("net45", $"<TargetFrameworkIdentifier>.NETPortable</TargetFrameworkIdentifier><TargetFrameworkProfile>{profile}</TargetFrameworkProfile>")
				.Replace("</Project>", PortableImport + "</Project>"));

			Assert.Equal(expected, xml.Descendants("TargetFramework").Single().Value);
			Assert.Empty(xml.Descendants("TargetFrameworkProfile"));
			Assert.Empty(xml.Descendants("TargetFrameworkIdentifier"));
			Assert.Empty(xml.Descendants("Import"));
		}

		[Fact]
		public void MixedTargetsKeepTheOthersAndDeduplicate()
		{
			var xml = Modernize(Sdk("<PropertyGroup><TargetFrameworks>net48;portable-net45+win8;netstandard1.1;portable-net45+win8+wp8</TargetFrameworks></PropertyGroup>"));

			Assert.Equal("net48;netstandard1.1;netstandard1.0", xml.Descendants("TargetFrameworks").Single().Value);
		}

		[Theory]
		[InlineData("portable-net40+sl5+win8")]
		[InlineData("portable-net45+sl5")]
		[InlineData("portable-net45+win8+wpa81+wp8+xamarinios10")]
		public void UnsupportedPclProfileIsLeftWithAWarningAndTheImportKept(string pcl)
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };

			var xml = Modernize(Tfm(pcl).Replace("</Project>", PortableImport + "</Project>"), logger);

			Assert.Equal(pcl, xml.Descendants("TargetFramework").Single().Value);
			Assert.Single(xml.Descendants("Import"));
			Assert.Contains(logger.LogEntries, x => x.Contains("no documented .NET Standard equivalent") && x.Contains(pcl));
		}

		[Fact]
		public void UnsupportedProfilePropertyIsLeftAndDoesNotAbortOtherProjects()
		{
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Warning };
			var bad = Dir();
			var good = Dir();
			var badXml = Tfm("net40", "<TargetFrameworkProfile>Profile158</TargetFrameworkProfile>").Replace("</Project>", PortableImport + "</Project>");
			File.WriteAllText(Path.Combine(bad, "Bad.csproj"), badXml);
			File.WriteAllText(Path.Combine(good, "Good.csproj"), Tfm("portable-net45+win8"));

			new MigrationFacility(logger).ExecuteModernize(
				new[] { Path.Combine(bad, "Bad.csproj"), Path.Combine(good, "Good.csproj") }, Set(), null, new ProjectWriteOptions());

			var badOut = XDocument.Load(Path.Combine(bad, "Bad.csproj"));
			Assert.Equal("Profile158", badOut.Descendants("TargetFrameworkProfile").Single().Value);
			Assert.Single(badOut.Descendants("Import"));
			Assert.Equal("netstandard1.1", XDocument.Load(Path.Combine(good, "Good.csproj")).Descendants("TargetFramework").Single().Value);
			Assert.Contains(logger.LogEntries, x => x.Contains("Profile158"));
		}

		[Fact]
		public void ProjectWithoutPclIsUntouched()
		{
			var xml = Modernize(Tfm("net8.0").Replace("</Project>", PortableImport + "</Project>"));

			// no PCL target: the portable targets import is stale in any case, but only a PCL conversion removes it
			Assert.Equal("net8.0", xml.Descendants("TargetFramework").Single().Value);
		}

		private const string Info = "using System.Reflection;\r\nusing System.Runtime.InteropServices;\r\n\r\n[assembly: AssemblyTitle(\"T\")]\r\n\r\n// typelib id\r\n[assembly: Guid(\"29644e8e-6ee0-4337-8658-c926dfa83f55\")]\r\n";

		[Theory]
		[InlineData("[assembly: ComVisible(false)]\r\n", null, true)]
		[InlineData("[assembly: System.Runtime.InteropServices.ComVisible(false)]\r\n", null, false)] // qualified: not recognised, kept
		[InlineData("[assembly: ComVisible(true)]\r\n", null, false)]
		[InlineData("", null, false)] // absent means visible by default
		[InlineData("[assembly: ComVisible(false)]\r\n", "[ComVisible(true)] public class C {}", false)]
		[InlineData("[assembly: ComVisible(false)]\r\n", "[System.Runtime.InteropServices.ComVisible(true)] public class C {}", false)]
		[InlineData("[assembly: ComVisible(false)]\r\n", "public class C {}", true)]
		public void AssemblyGuidIsDroppedOnlyWhenComVisibleIsExplicitlyFalseAndNothingIsExposed(string comVisible, string code, bool dropped)
		{
			var (xml, info) = ModernizeWithInfo(Info + comVisible, code);

			Assert.Equal(dropped, !info.Contains("Guid("));
			Assert.Contains("AssemblyTitle(\"T\")", info); // the rest of the file stays
			if (comVisible.Length > 0)
			{
				Assert.Contains("ComVisible(", info);
			}

			if (dropped)
			{
				Assert.DoesNotContain("typelib id", info);
			}
		}

		[Fact]
		public void AssemblyGuidIsKeptWhenTheProjectRegistersForCom()
		{
			var (_, info) = ModernizeWithInfo(Info + "[assembly: ComVisible(false)]\r\n", null, "<RegisterForComInterop>true</RegisterForComInterop>");

			Assert.Contains("Guid(", info);
		}

		[Fact]
		public void DefaultMigrationNeverDropsTheGuidOrTheComVisibleAttribute()
		{
			var dir = Dir();
			Directory.CreateDirectory(Path.Combine(dir, "Properties"));
			var infoFile = Path.Combine(dir, "Properties", "AssemblyInfo.cs");
			File.WriteAllText(infoFile, Info + "[assembly: ComVisible(false)]\r\n");
			var project = Path.Combine(dir, "Proj.csproj");
			File.WriteAllText(project, @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion><AssemblyName>Proj</AssemblyName><ComVisible>false</ComVisible></PropertyGroup>
  <ItemGroup><Compile Include=""Properties\AssemblyInfo.cs"" /></ItemGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
</Project>");

			new MigrationFacility(NoopLogger.Instance).ExecuteMigrate(new[] { project }, Vs15TransformationSet.Instance, null, new ProjectWriteOptions());

			var info = File.ReadAllText(infoFile);
			Assert.Contains("Guid(\"29644e8e-6ee0-4337-8658-c926dfa83f55\")", info);
			Assert.Contains("ComVisible(false)", info);
		}

		[Theory]
		[InlineData("true")]
		[InlineData("false")]
		public void ComVisibleMsBuildPropertyIsDroppedByModernization(string value)
		{
			var xml = Modernize(Tfm("net8.0", $"<ComVisible>{value}</ComVisible>"));

			Assert.Empty(xml.Descendants("ComVisible"));
		}

		private static (XElement xml, string info) ModernizeWithInfo(string infoContent, string code, string extraProperties = "")
		{
			var dir = Dir();
			Directory.CreateDirectory(Path.Combine(dir, "Properties"));
			var infoFile = Path.Combine(dir, "Properties", "AssemblyInfo.cs");
			File.WriteAllText(infoFile, infoContent);
			if (code != null)
			{
				File.WriteAllText(Path.Combine(dir, "C.cs"), "using System.Runtime.InteropServices;\r\n" + code);
			}

			var project = Path.Combine(dir, "Proj.csproj");
			File.WriteAllText(project, Tfm("net8.0", extraProperties));
			new MigrationFacility(NoopLogger.Instance).ExecuteModernize(new[] { project }, Set(), null, new ProjectWriteOptions());
			return (XDocument.Load(project).Root, File.ReadAllText(infoFile));
		}

		private static XElement Modernize(string xml, DummyLogger logger = null)
		{
			var dir = Dir();
			var project = Path.Combine(dir, "Proj.csproj");
			File.WriteAllText(project, xml);
			new MigrationFacility((Microsoft.Extensions.Logging.ILogger)logger ?? NoopLogger.Instance)
				.ExecuteModernize(new[] { project }, Set(), null, new ProjectWriteOptions());
			return XDocument.Load(project).Root;
		}

		private static ITransformationSet Set() => new ChainTransformationSet(
			new BasicSimplifyTransformationSet(Vs15TransformationSet.TargetVisualStudioVersion),
			Vs15ModernizationTransformationSet.TrueInstance);

		private static string Dir()
		{
			var dir = Path.Combine(Path.GetTempPath(), "MD_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			return dir;
		}
	}
}
