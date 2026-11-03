using System.IO;
using System.Linq;
using System.Text;
using Xunit;
using Project2015To2017.Reading;

namespace Project2015To2017.Tests
{
	/// <summary>Legacy files declare code-page encodings that .NET Core does not know by default (#309).</summary>
	public class LegacyEncodingTest
	{
		[Theory]
		[InlineData("Windows-1252")]
		[InlineData("windows-1250")]
		[InlineData("iso-8859-1")]
		public void ReadsProjectDeclaringCodePageEncoding(string encoding)
		{
			var dir = Path.Combine("TestFiles", "Generated", "Encoding_" + encoding);
			Directory.CreateDirectory(dir);
			var path = Path.Combine(dir, "Legacy.csproj");

			// Raw bytes (0xE9 is e-acute in these code pages) so that the test does not need the provider itself.
			var xml = "<?xml version=\"1.0\" encoding=\"" + encoding + "\"?>\n" +
					  "<Project ToolsVersion=\"14.0\" DefaultTargets=\"Build\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n" +
					  "<PropertyGroup><OutputType>Library</OutputType><TargetFrameworkVersion>v4.6</TargetFrameworkVersion><RootNamespace>Café</RootNamespace></PropertyGroup>\n" +
					  "</Project>";
			var bytes = Encoding.Latin1.GetBytes(xml);
			File.WriteAllBytes(path, bytes);

			var project = new ProjectReader().Read(path);

			Assert.NotNull(project);
			Assert.Equal("net46", project.TargetFrameworks.Single());
			Assert.Contains("Café", project.ProjectDocument.ToString());
		}

		[Fact]
		public void ReadsSlnxDeclaringCodePageEncoding()
		{
			var dir = Path.Combine("TestFiles", "Generated", "Encoding_slnx");
			Directory.CreateDirectory(dir);
			var path = Path.Combine(dir, "Legacy.slnx");
			File.WriteAllBytes(path, Encoding.ASCII.GetBytes(
				"<?xml version=\"1.0\" encoding=\"Windows-1252\"?>\n<Solution><Project Path=\"A.csproj\" TypeGuid=\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\" /></Solution>"));

			var solution = SolutionReader.Instance.Read(path, NoopLogger.Instance);

			Assert.Single(solution.ProjectPaths);
		}
	}
}
