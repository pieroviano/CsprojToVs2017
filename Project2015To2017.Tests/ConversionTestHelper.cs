using System.IO;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017;
using Project2015To2017.Writing;

namespace Project2015To2017.Tests
{
	/// <summary>Runs the full VS15 conversion pipeline over an in-memory project and returns the written XML.</summary>
	internal static class ConversionTestHelper
	{
		public const string LegacyNamespace = "http://schemas.microsoft.com/developer/msbuild/2003";

		public static FileInfo WriteProject(string xml, string name)
		{
			var dir = Path.Combine("TestFiles", "Generated", name);
			Directory.CreateDirectory(dir);
			var file = new FileInfo(Path.Combine(dir, $"{name}.csproj"));
			File.WriteAllText(file.FullName, xml);
			return file;
		}

		public static XElement Convert(string xml, [CallerMemberName] string name = "", ConversionOptions options = null, ITransformationSet set = null)
		{
			return new ProjectWriter().CreateXml(ConvertProject(xml, name, options, set));
		}

		public static Project ConvertProject(string xml, [CallerMemberName] string name = "", ConversionOptions options = null, ITransformationSet set = null)
		{
			var file = WriteProject(xml, name);
			var converter = new ProjectConverter(NoopLogger.Instance, set ?? Vs15TransformationSet.Instance, options);
			return converter.ProcessProjectFile(file, null);
		}
	}
}
