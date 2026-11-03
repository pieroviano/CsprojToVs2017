using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;
using Project2015To2017.Migrate2017.Transforms;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>MSBuild unescapes %XX in item specs, so escaped includes must match files on disk (#276).</summary>
	public class FileTransformationEscapedNamesTest
	{
		[Theory]
		[InlineData("RelayCommand%28Of T%29.cs", "RelayCommand(Of T).cs")]
		[InlineData("Caf%C3%A9.cs", "Café.cs")]
		[InlineData("a%2Db%5bx%5D.cs", "a-b[x].cs")]
		[InlineData("50%off.cs", "50%off.cs")]
		[InlineData("100%.cs", "100%.cs")]
		[InlineData("plain.cs", "plain.cs")]
		public void EscapedCompileIncludeMatchesFileOnDisk(string include, string diskName)
		{
			var removes = Transform(include, new[] { diskName }, null);

			Assert.Empty(removes);
		}

		[Fact]
		public void UnreferencedFileStillGetsRemoveAndIsEscaped()
		{
			var removes = Transform("A%28b%29.cs", new[] { "A(b).cs", "Other(1).cs", "Per%cent.cs", "Semi;colon.cs" }, null);

			Assert.Equal(new[] { "Other(1).cs", "Per%25cent.cs", "Semi%3Bcolon.cs" }, removes.OrderBy(x => x).ToArray());
		}

		[Fact]
		public void RetainedNonCompileCodeItemIsRemovedWithUnescapedName()
		{
			var removes = Transform("A.cs", new[] { "A.cs", "Sample(x).cs" }, "<Content Include=\"Sample%28x%29.cs\" />");

			Assert.Equal(new[] { "Sample(x).cs" }, removes);
		}

		[Theory]
		[InlineData("a%28b%29", "a(b)")]
		[InlineData("100%", "100%")]
		[InlineData("%zz%4", "%zz%4")]
		[InlineData("%25", "%")]
		[InlineData("%2", "%2")]
		[InlineData("Caf%C3%A9", "Café")]
		[InlineData("%C3x", "%C3x")]
		[InlineData("", "")]
		public void UnescapeKeepsInvalidSequences(string input, string expected)
		{
			Assert.Equal(expected, input.UnescapeMSBuild());
		}

		private static string[] Transform(string compileInclude, string[] diskFiles, string extraItem,
			[CallerMemberName] string name = "")
		{
			var dir = Path.Combine("TestFiles", "Generated", "Escaped_" + name + "_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(dir);
			foreach (var diskFile in diskFiles)
			{
				File.WriteAllText(Path.Combine(dir, diskFile), "class C {}");
			}

			var path = Path.Combine(dir, "P.csproj");
			File.WriteAllText(path, $@"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion></PropertyGroup>
  <ItemGroup><Compile Include=""{compileInclude}"" />{extraItem}</ItemGroup>
</Project>");

			var project = new ProjectReader().Read(path);
			project.CodeFileExtension = "cs";
			new FileTransformation().Transform(project);

			return project.ItemGroups.SelectMany(x => x.Elements())
				.Where(x => x.Name.LocalName == "Compile")
				.Select(x => x.Attribute("Remove")?.Value)
				.Where(x => x != null)
				.ToArray();
		}
	}
}
