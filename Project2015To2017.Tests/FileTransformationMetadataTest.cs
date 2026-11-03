using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017.Transforms;
using Project2015To2017.Reading;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>Metadata that the SDK defaults do not provide must survive (#251, #313), and explicit Compile items can be kept (#270).</summary>
	public class FileTransformationMetadataTest
	{
		[Theory]
		[InlineData("ResXFileCodeGenerator")]
		[InlineData("PublicResXFileCodeGenerator")]
		[InlineData("CustomGenerator")]
		public void ResxGeneratorSurvivesAsUpdate(string generator)
		{
			var items = Transform($@"
<EmbeddedResource Include=""Resource.resx""><Generator>{generator}</Generator><LastGenOutput>Resource.Designer.cs</LastGenOutput></EmbeddedResource>
<Compile Include=""Resource.Designer.cs""><AutoGen>True</AutoGen><DesignTime>True</DesignTime><DependentUpon>Resource.resx</DependentUpon></Compile>");

			var resx = Assert.Single(items, x => x.Name.LocalName == "EmbeddedResource");
			Assert.Equal("Resource.resx", resx.Attribute("Update")?.Value);
			Assert.Null(resx.Attribute("Include"));
			Assert.Equal(generator, resx.Element(resx.Name.Namespace + "Generator")?.Value);
			Assert.Equal("Resource.Designer.cs", resx.Element(resx.Name.Namespace + "LastGenOutput")?.Value);

			var designer = Assert.Single(items, x => x.Name.LocalName == "Compile" && x.Attribute("Update") != null);
			Assert.Equal("Resource.Designer.cs", designer.Attribute("Update").Value);
			Assert.Equal(new[] { "AutoGen", "DesignTime", "DependentUpon" }, designer.Elements().Select(x => x.Name.LocalName).ToArray());
		}

		[Fact]
		public void ResxWithoutMetadataStaysDefault()
		{
			var items = Transform(@"<EmbeddedResource Include=""Plain.resx"" />");

			Assert.Empty(items);
		}

		[Fact]
		public void SettingsGeneratorSurvives()
		{
			var items = Transform(@"<None Include=""Settings.settings""><Generator>SettingsSingleFileGenerator</Generator><LastGenOutput>Settings.Designer.cs</LastGenOutput></None>");

			var settings = Assert.Single(items);
			Assert.Equal("SettingsSingleFileGenerator", settings.Element(settings.Name.Namespace + "Generator")?.Value);
			Assert.NotNull(settings.Element(settings.Name.Namespace + "LastGenOutput"));
		}

		[Fact]
		public void WpfPipelineKeepsResxAndSettingsGenerators()
		{
			var project = ConversionTestHelper.ConvertProject(@"
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>WinExe</OutputType><AssemblyName>W</AssemblyName><TargetFrameworkVersion>v4.6.1</TargetFrameworkVersion>
    <ProjectTypeGuids>{60dc8134-eba5-43b8-bcc9-bb4bc16c2548};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids>
  </PropertyGroup>
  <ItemGroup>
    <EmbeddedResource Include=""Resource.resx""><Generator>ResXFileCodeGenerator</Generator><LastGenOutput>Resource.Designer.cs</LastGenOutput></EmbeddedResource>
    <Compile Include=""Resource.Designer.cs""><AutoGen>True</AutoGen><DesignTime>True</DesignTime><DependentUpon>Resource.resx</DependentUpon></Compile>
    <None Include=""Settings.settings""><Generator>SettingsSingleFileGenerator</Generator><LastGenOutput>Settings.Designer.cs</LastGenOutput></None>
    <Compile Include=""Settings.Designer.cs""><AutoGen>True</AutoGen><DependentUpon>Settings.settings</DependentUpon><DesignTimeSharedInput>True</DesignTimeSharedInput></Compile>
  </ItemGroup>
</Project>");
			var items = project.ItemGroups.SelectMany(x => x.Elements()).ToList();

			Assert.Contains(items, x => x.Name.LocalName == "EmbeddedResource" && x.Attribute("Update")?.Value == "Resource.resx" && x.Elements().Any(e => e.Name.LocalName == "Generator"));
			Assert.Contains(items, x => x.Name.LocalName == "Compile" && x.Attribute("Update")?.Value == "Resource.Designer.cs" && x.Elements().Any(e => e.Name.LocalName == "DependentUpon"));
			Assert.Contains(items, x => x.Name.LocalName == "None" && x.Elements().Any(e => e.Name.LocalName == "Generator"));
			Assert.Contains(items, x => x.Name.LocalName == "Compile" && x.Attribute("Update")?.Value == "Settings.Designer.cs");
		}

		[Theory]
		[InlineData("Domain.config", "<SubType>Designer</SubType><CopyToOutputDirectory>Always</CopyToOutputDirectory>")]
		[InlineData("sub\\Domain.config", "<CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>")]
		[InlineData("Domain.CONFIG", "<CopyToOutputDirectory>Always</CopyToOutputDirectory><SubType>Designer</SubType>")]
		public void ConfigWithCopyToOutputInsideProjectBecomesUpdate(string include, string metadata)
		{
			var items = Transform($@"<None Include=""{include}"">{metadata}</None>");

			var item = Assert.Single(items);
			Assert.Equal("None", item.Name.LocalName);
			Assert.Equal(include, item.Attribute("Update")?.Value);
			Assert.Null(item.Attribute("Include"));
			Assert.Contains(item.Elements(), e => e.Name.LocalName == "CopyToOutputDirectory");
		}

		[Theory]
		[InlineData(@"..\Env\Services.config", "<Link>Services.config</Link><CopyToOutputDirectory>Always</CopyToOutputDirectory><SubType>Designer</SubType>", 3)]
		[InlineData(@"..\Env\Services.config", "<CopyToOutputDirectory>Always</CopyToOutputDirectory>", 1)]
		[InlineData(@"..\Env\Services.config", "<Link>Services.config</Link>", 1)]
		[InlineData("Inside.config", "<Link>Elsewhere\\Inside.config</Link><CopyToOutputDirectory>Always</CopyToOutputDirectory>", 2)]
		public void ConfigOutsideTheProjectOrLinkedKeepsInclude(string include, string metadata, int childCount)
		{
			var items = Transform($@"<None Include=""{include}"">{metadata}</None>");

			var item = Assert.Single(items);
			Assert.Equal(include, item.Attribute("Include")?.Value);
			Assert.Null(item.Attribute("Update"));
			Assert.Equal(childCount, item.Elements().Count());
		}

		[Theory]
		[InlineData("App.config", "")]
		[InlineData("Web.Debug.config", "<SubType>Designer</SubType>")]
		[InlineData(@"..\Shared\App.config", "")]
		public void PlainConfigIsStillDroppedAsDefault(string include, string metadata)
		{
			var items = Transform($@"<None Include=""{include}"">{metadata}</None>");

			Assert.Empty(items);
		}

		[Theory]
		[InlineData("Content")]
		[InlineData("None")]
		public void NonConfigItemsWithCopyToOutputAreKept(string tag)
		{
			var items = Transform($@"<{tag} Include=""data.xml""><CopyToOutputDirectory>Always</CopyToOutputDirectory></{tag}>
<{tag} Include=""..\x\other.xml""><Link>other.xml</Link><CopyToOutputDirectory>Always</CopyToOutputDirectory></{tag}>");

			Assert.Equal(2, items.Count);
			Assert.All(items, x => Assert.Contains(x.Elements(), e => e.Name.LocalName == "CopyToOutputDirectory"));
		}

		[Theory]
		[InlineData("Content")]
		public void ConfigContentWithCopyToOutputIsKept(string tag)
		{
			var items = Transform($@"<{tag} Include=""app.config""><CopyToOutputDirectory>Always</CopyToOutputDirectory></{tag}>");

			Assert.Single(items);
		}

		[Fact]
		public void CompileItemsAreReplacedByDefaultGlobs()
		{
			var project = TransformProject(@"<Compile Include=""A.cs"" /><Compile Include=""sub\B.cs"" />", new[] { "A.cs", "sub\\B.cs", "Extra.cs" });
			var items = project.ItemGroups.SelectMany(x => x.Elements()).ToList();

			Assert.Equal("Extra.cs", Assert.Single(items, x => x.Attribute("Remove") != null).Attribute("Remove").Value);
			Assert.DoesNotContain(items, x => x.Attribute("Include")?.Value == "A.cs");
			Assert.Null(project.Property("EnableDefaultCompileItems", true));
		}

		[Fact]
		public void KeepExplicitCompileItemsKeepsThemAndDisablesTheGlob()
		{
			var project = TransformProject(
				@"<Compile Include=""A.cs"" /><Compile Include=""sub\B.cs""><SubType>Code</SubType></Compile><Compile Include=""..\Other\C.cs""><Link>C.cs</Link></Compile>
<Content Include=""Z.cs"" /><EmbeddedResource Include=""Plain.resx"" />",
				new[] { "A.cs", "sub\\B.cs", "Extra.cs", "Z.cs" },
				keepExplicitCompileItems: true);

			var items = project.ItemGroups.SelectMany(x => x.Elements()).ToList();
			Assert.Equal(new[] { "A.cs", "sub\\B.cs", "..\\Other\\C.cs" }, items.Where(x => x.Name.LocalName == "Compile").Select(x => x.Attribute("Include")?.Value).ToArray());
			Assert.DoesNotContain(items, x => x.Attribute("Remove") != null);
			Assert.DoesNotContain(items, x => x.Attribute("Update") != null);
			Assert.Equal("false", project.Property("EnableDefaultCompileItems", true)?.Value);
			// only Compile is switched off: the default .resx item is still dropped, the EmbeddedResource glob stays on
			Assert.DoesNotContain(items, x => x.Name.LocalName == "EmbeddedResource");
			Assert.Null(project.Property("EnableDefaultItems", true));
		}

		private static IReadOnlyList<XElement> Transform(string itemXml)
		{
			return TransformProject(itemXml, new string[0]).ItemGroups.SelectMany(x => x.Elements()).ToList();
		}

		private static Project TransformProject(string itemXml, string[] diskFiles, bool keepExplicitCompileItems = false,
			[CallerMemberName] string name = "")
		{
			var dir = Path.Combine("TestFiles", "Generated", "Meta_" + name + "_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			foreach (var diskFile in diskFiles)
			{
				var path = Path.Combine(dir, diskFile);
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, "class C {}");
			}

			var projectPath = Path.Combine(dir, "P.csproj");
			File.WriteAllText(projectPath, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion></PropertyGroup>
  <ItemGroup>{itemXml}</ItemGroup>
</Project>");

			var project = new ProjectReader().Read(projectPath);
			project.CodeFileExtension = "cs";
			new FileTransformation(null, keepExplicitCompileItems).Transform(project);
			return project;
		}
	}
}
