using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Writing;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>PackageReference-only migration that keeps the legacy project format (#284).</summary>
	public class PackagesOnlyMigrationTest
	{
		private static readonly XNamespace Ns = "http://schemas.microsoft.com/developer/msbuild/2003";

		private const string Legacy = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""15.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <Import Project=""$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props"" Condition=""Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')"" />
  <Import Project=""..\packages\Foo.Build.1.2.0\build\Foo.Build.props"" Condition=""Exists('..\packages\Foo.Build.1.2.0\build\Foo.Build.props')"" />
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>Old</AssemblyName>
    <TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include=""System"" />
    <Reference Include=""Newtonsoft.Json, Version=12.0.0.0"">
      <HintPath>..\packages\Newtonsoft.Json.12.0.3\lib\net45\Newtonsoft.Json.dll</HintPath>
      <Private>True</Private>
    </Reference>
    <Reference Include=""Other"">
      <HintPath>..\libs\Other.dll</HintPath>
    </Reference>
    <Reference Include=""Unlisted"">
      <HintPath>..\packages\Unlisted.3.0.0\lib\net45\Unlisted.dll</HintPath>
    </Reference>
  </ItemGroup>
  <ItemGroup>
    <Compile Include=""Class1.cs"" />
    <Compile Include=""Sub\Class2.cs"" />
  </ItemGroup>
  <ItemGroup>
    <None Include=""packages.config"" />
    <Analyzer Include=""..\packages\Analyz.Dev.2.0.0\analyzers\dotnet\cs\Analyz.dll"" />
  </ItemGroup>
  <Import Project=""$(MSBuildToolsPath)\Microsoft.CSharp.targets"" />
  <Target Name=""EnsureNuGetPackageBuildImports"" BeforeTargets=""PrepareForBuild"">
    <PropertyGroup>
      <ErrorText>This project references NuGet package(s) that are missing.</ErrorText>
    </PropertyGroup>
    <Error Condition=""!Exists('..\packages\Foo.Build.1.2.0\build\Foo.Build.props')"" Text=""$([System.String]::Format('$(ErrorText)', '..\packages\Foo.Build.1.2.0\build\Foo.Build.props'))"" />
  </Target>
</Project>";

		private const string Packages = @"<?xml version=""1.0"" encoding=""utf-8""?>
<packages>
  <package id=""Newtonsoft.Json"" version=""12.0.3"" targetFramework=""net461"" />
  <package id=""Foo.Build"" version=""1.2.0"" targetFramework=""net461"" />
  <package id=""Analyz.Dev"" version=""2.0.0"" targetFramework=""net461"" developmentDependency=""true"" />
</packages>";

		private static string NewDir()
		{
			var dir = Path.Combine(Path.GetTempPath(), "PackagesOnly_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			return dir;
		}

		private static string Write(string dir, string project, string packages, string name = "Old.csproj")
		{
			var path = Path.Combine(dir, name);
			File.WriteAllText(path, project);
			if (packages != null)
			{
				File.WriteAllText(Path.Combine(dir, "packages.config"), packages);
			}

			return path;
		}

		private static bool Run(string path, DummyLogger logger = null, bool backups = false)
		{
			return new PackagesOnlyMigrator(logger ?? new DummyLogger(), new ProjectWriteOptions { MakeBackups = backups })
				.TryMigrate(new FileInfo(path));
		}

		private static XElement Load(string path)
		{
			return XDocument.Load(path).Root;
		}

		[Fact]
		public void MigratesPackagesKeepingLegacyFormat()
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, Packages);

			Assert.True(Run(path));

			var root = Load(path);
			Assert.Equal(Ns + "Project", root.Name);
			Assert.Null(root.Attribute("Sdk"));
			Assert.Equal("15.0", root.Attribute("ToolsVersion")?.Value);

			var references = root.Elements(Ns + "ItemGroup").Elements(Ns + "PackageReference").ToList();
			Assert.Equal(new[] { "Newtonsoft.Json", "Foo.Build", "Analyz.Dev" }, references.Select(x => x.Attribute("Include").Value));
			Assert.Equal("12.0.3", references[0].Attribute("Version").Value);
			Assert.Null(references[0].Element(Ns + "PrivateAssets"));
			Assert.Equal("all", references[2].Element(Ns + "PrivateAssets")?.Value);

			// Compile items and properties are untouched
			Assert.Equal(new[] { "Class1.cs", @"Sub\Class2.cs" },
				root.Elements(Ns + "ItemGroup").Elements(Ns + "Compile").Select(x => x.Attribute("Include").Value));
			Assert.Equal("v4.6.1", root.Elements(Ns + "PropertyGroup").Elements(Ns + "TargetFrameworkVersion").Single().Value);
			Assert.False(File.Exists(Path.Combine(dir, "packages.config")));
		}

		[Fact]
		public void RemovesOnlyReferencesOfPackagesInPackagesConfig()
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, Packages);

			Run(path);

			var includes = Load(path).Elements(Ns + "ItemGroup").Elements(Ns + "Reference")
				.Select(x => x.Attribute("Include").Value).ToList();
			Assert.Contains("System", includes);
			Assert.Contains("Other", includes);      // unrelated HintPath
			Assert.Contains("Unlisted", includes);   // a packages folder of a package that is not in packages.config
			Assert.DoesNotContain(includes, x => x.StartsWith("Newtonsoft.Json"));
		}

		[Fact]
		public void RemovesAnalyzersImportsEnsureTargetAndPackagesConfigItem()
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, Packages);

			Run(path);

			var root = Load(path);
			Assert.Empty(root.Elements(Ns + "ItemGroup").Elements(Ns + "Analyzer"));
			Assert.Empty(root.Elements(Ns + "ItemGroup").Elements(Ns + "None"));
			Assert.DoesNotContain(root.Elements(Ns + "Import"), x => x.Attribute("Project").Value.Contains("packages"));
			// the unrelated imports stay
			Assert.Equal(2, root.Elements(Ns + "Import").Count());
			Assert.Empty(root.Elements(Ns + "Target"));
			Assert.DoesNotContain("EnsureNuGetPackageBuildImports", File.ReadAllText(path));
		}

		[Fact]
		public void KeepsEnsureTargetWhenErrorsOfOtherPackagesRemain()
		{
			var dir = NewDir();
			var project = Legacy.Replace("  </Target>",
				"    <Error Condition=\"!Exists('..\\packages\\Unlisted.3.0.0\\build\\Unlisted.props')\" Text=\"missing\" />\n  </Target>");
			var path = Write(dir, project, Packages);

			Run(path);

			var target = Load(path).Elements(Ns + "Target").Single();
			var error = Assert.Single(target.Elements(Ns + "Error"));
			Assert.Contains("Unlisted", error.Attribute("Condition").Value);
		}

		[Fact]
		public void PackageIdsMatchCaseInsensitivelyAndOnlyWithVersionedFolder()
		{
			var dir = NewDir();
			var project = Legacy.Replace(@"..\packages\Newtonsoft.Json.12.0.3\", @"$(SolutionDir)PACKAGES\newtonsoft.json.12.0.3\");
			var path = Write(dir, project, Packages);

			Run(path);

			Assert.DoesNotContain(Load(path).Elements(Ns + "ItemGroup").Elements(Ns + "Reference").Select(x => x.Attribute("Include").Value),
				x => x.StartsWith("Newtonsoft.Json"));
		}

		[Fact]
		public void ExistingPackageReferencesAreNeverDuplicatedInAnyCasing()
		{
			var dir = NewDir();
			var project = Legacy.Replace("<Compile Include=\"Class1.cs\" />",
				"<Compile Include=\"Class1.cs\" />\n    <PackageReference Include=\"newtonsoft.JSON\" Version=\"12.0.3\" />");
			var path = Write(dir, project, Packages);

			Assert.True(Run(path));

			var ids = Load(path).Elements(Ns + "ItemGroup").Elements(Ns + "PackageReference")
				.Select(x => x.Attribute("Include").Value).ToList();
			Assert.Equal(3, ids.Count);
			Assert.Single(ids, x => string.Equals(x, "Newtonsoft.Json", StringComparison.OrdinalIgnoreCase));
		}

		[Fact]
		public void ProjectWithoutPackagesConfigIsSkippedAndNamed()
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, null);
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Information };

			Assert.False(Run(path, logger));

			Assert.Equal(Legacy, File.ReadAllText(path));
			Assert.Contains(logger.LogEntries, x => x.Contains("Old.csproj") && x.Contains("no packages.config"));
		}

		[Fact]
		public void SdkProjectIsSkippedAndNamed()
		{
			var dir = NewDir();
			const string sdk = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>";
			var path = Write(dir, sdk, Packages, "New.csproj");
			var logger = new DummyLogger { MinimumLogLevel = LogLevel.Information };

			Assert.False(Run(path, logger));

			Assert.Equal(sdk, File.ReadAllText(path));
			Assert.True(File.Exists(Path.Combine(dir, "packages.config")));
			Assert.Contains(logger.LogEntries, x => x.Contains("New.csproj") && x.Contains("SDK-style"));
		}

		[Fact]
		public void RerunIsIdempotent()
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, Packages);

			Assert.True(Run(path));
			var afterFirst = File.ReadAllText(path);

			Assert.False(Run(path));
			Assert.Equal(afterFirst, File.ReadAllText(path));

			// a leftover packages.config listing the same packages adds nothing and changes no reference
			File.WriteAllText(Path.Combine(dir, "packages.config"), Packages);
			Run(path);
			Assert.Equal(3, Load(path).Elements(Ns + "ItemGroup").Elements(Ns + "PackageReference").Count());
		}

		[Fact]
		public void OnlyUnreferencedPackagesGetAddedWhenSomeExist()
		{
			var dir = NewDir();
			var project = Legacy.Replace("<Compile Include=\"Class1.cs\" />",
				"<Compile Include=\"Class1.cs\" />\n    <PackageReference Include=\"Foo.Build\" Version=\"1.2.0\" />");
			var path = Write(dir, project, Packages);

			Run(path);

			var ids = Load(path).Elements(Ns + "ItemGroup").Elements(Ns + "PackageReference")
				.Select(x => x.Attribute("Include").Value).OrderBy(x => x).ToList();
			Assert.Equal(new[] { "Analyz.Dev", "Foo.Build", "Newtonsoft.Json" }, ids);
		}

		[Fact]
		public void KeepsEncodingBomAndLineEndings()
		{
			var dir = NewDir();
			var crlf = Legacy.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n";
			var path = Path.Combine(dir, "Old.csproj");
			File.WriteAllText(path, crlf, new UTF8Encoding(true));
			File.WriteAllText(Path.Combine(dir, "packages.config"), Packages);

			Run(path);

			var bytes = File.ReadAllBytes(path);
			Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
			var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
			Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty));
			Assert.EndsWith("\r\n", text);
			Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", text);
		}

		[Fact]
		public void KeepsNonUnicodeEncodingWithoutBom()
		{
			var dir = NewDir();
			EncodingSupportForTests();
			var latin = Encoding.GetEncoding("Windows-1252");
			var project = Legacy.Replace("encoding=\"utf-8\"", "encoding=\"Windows-1252\"").Replace("<AssemblyName>Old", "<AssemblyName>Café");
			var path = Path.Combine(dir, "Old.csproj");
			File.WriteAllBytes(path, latin.GetBytes(project));
			File.WriteAllText(Path.Combine(dir, "packages.config"), Packages);

			Assert.True(Run(path));

			var bytes = File.ReadAllBytes(path);
			Assert.NotEqual((byte)0xEF, bytes[0]);
			Assert.Contains((byte)0xE9, bytes); // 'e acute' is still one Windows-1252 byte
			Assert.Equal("Café", Load(path).Elements(Ns + "PropertyGroup").Elements(Ns + "AssemblyName").Single().Value);
		}

		private static void EncodingSupportForTests()
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void BackupFollowsTheWriterConvention(bool backups)
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, Packages);

			Run(path, backups: backups);

			Assert.Equal(backups, File.Exists(Path.Combine(dir, "Backup", "Old.csproj.old")));
			Assert.Equal(backups, File.Exists(Path.Combine(dir, "Backup", "packages.config.old")));
			if (backups)
			{
				Assert.Equal(Legacy, File.ReadAllText(Path.Combine(dir, "Backup", "Old.csproj.old")));
				// a second run needs a packages.config again and then uses Backup1
				File.WriteAllText(Path.Combine(dir, "packages.config"), "<packages><package id=\"Extra\" version=\"1.0.0\" /></packages>");
				Assert.True(Run(path, backups: true));
				Assert.True(File.Exists(Path.Combine(dir, "Backup1", "Old.csproj.old")));
			}
		}

		[Fact]
		public void FacilityMigratesProjectsOfASolutionAndSkipsTheOthers()
		{
			var dir = NewDir();
			Directory.CreateDirectory(Path.Combine(dir, "Old"));
			Directory.CreateDirectory(Path.Combine(dir, "New"));
			var oldPath = Write(Path.Combine(dir, "Old"), Legacy, Packages);
			const string sdk = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>";
			Write(Path.Combine(dir, "New"), sdk, Packages, "New.csproj");
			var sln = Path.Combine(dir, "S.sln");
			File.WriteAllText(sln, string.Join("\r\n",
				"Microsoft Visual Studio Solution File, Format Version 12.00",
				"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"Old\", \"Old\\Old.csproj\", \"{11111111-1111-1111-1111-111111111111}\"",
				"EndProject",
				"Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"New\", \"New\\New.csproj\", \"{22222222-2222-2222-2222-222222222222}\"",
				"EndProject", ""));

			var facility = new MigrationFacility(new DummyLogger());
			var count = facility.ExecutePackagesOnly(new[] { sln }, new ProjectWriteOptions());

			Assert.Equal(1, count);
			Assert.NotEmpty(Load(oldPath).Elements(Ns + "ItemGroup").Elements(Ns + "PackageReference"));
			Assert.Equal(sdk, File.ReadAllText(Path.Combine(dir, "New", "New.csproj")));
			Assert.True(File.Exists(Path.Combine(dir, "New", "packages.config")));
		}

		[Fact]
		public void FacilityAcceptsAProjectFile()
		{
			var dir = NewDir();
			var path = Write(dir, Legacy, Packages);

			var count = new MigrationFacility(new DummyLogger()).ExecutePackagesOnly(new[] { path }, new ProjectWriteOptions());

			Assert.Equal(1, count);
			Assert.False(File.Exists(Path.Combine(dir, "packages.config")));
		}
	}
}
