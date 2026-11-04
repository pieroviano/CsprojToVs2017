using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Project2015To2017.Caching;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017;
using Project2015To2017.Transforms;
using Project2015To2017.Writing;
using Xunit;

namespace Project2015To2017.Tests
{
	/// <summary>
	/// A project file reached several times in one run (several solutions, a solution and its project, a glob)
	/// is transformed once per converter; transforming its own output would turn the sources into <c>Compile Remove</c>.
	/// </summary>
	public class ProjectProcessedOnceTest
	{
		private const string Project = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Project ToolsVersion=""14.0"" DefaultTargets=""Build"" xmlns=""http://schemas.microsoft.com/developer/msbuild/2003"">
  <PropertyGroup>
    <OutputType>Library</OutputType>
    <AssemblyName>S</AssemblyName>
    <RootNamespace>S</RootNamespace>
    <TargetFrameworkVersion>v4.6.2</TargetFrameworkVersion>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include=""Class1.cs"" />
    <Compile Include=""Sub\Class2.cs"" />
  </ItemGroup>
</Project>";

		private const string Sln = @"Microsoft Visual Studio Solution File, Format Version 12.00
Project(""{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}"") = ""S"", ""S.csproj"", ""{11111111-1111-1111-1111-111111111111}""
EndProject
";

		private const string Slnx = @"<Solution><Project Path=""S.csproj"" Type=""Classic C#"" /></Solution>";

		private static string NewDirectory()
		{
			var dir = Path.Combine(Path.GetTempPath(), "Once_" + Path.GetRandomFileName().Replace(".", ""));
			Directory.CreateDirectory(Path.Combine(dir, "Sub"));
			File.WriteAllText(Path.Combine(dir, "S.csproj"), Project);
			File.WriteAllText(Path.Combine(dir, "Class1.cs"), "class Class1 {}");
			File.WriteAllText(Path.Combine(dir, "Sub", "Class2.cs"), "class Class2 {}");
			File.WriteAllText(Path.Combine(dir, "S.sln"), Sln);
			File.WriteAllText(Path.Combine(dir, "Two.sln"), Sln);
			File.WriteAllText(Path.Combine(dir, "S.slnx"), Slnx);
			return dir;
		}

		private static string Migrate(Func<string, IReadOnlyCollection<string>> items, params PatternProcessor[] processors)
		{
			var dir = NewDirectory();
			new MigrationFacility(NoopLogger.Instance, processors).ExecuteMigrate(
				items(dir), Vs15TransformationSet.Instance,
				new ConversionOptions { ProjectCache = new DefaultProjectCache() },
				new ProjectWriteOptions());
			return File.ReadAllText(Path.Combine(dir, "S.csproj"));
		}

		/// <summary>Stands in for the CLI glob: every supported file of a directory, in the given order.</summary>
		private static PatternProcessor Glob(bool descending) => (converter, pattern, callback, self) =>
		{
			if (!pattern.EndsWith("*", StringComparison.Ordinal)) return false;
			var files = new DirectoryInfo(pattern.TrimEnd('*', '/', Path.DirectorySeparatorChar)).GetFiles()
				.Where(x => self.Extensions.Contains(x.Extension.ToLowerInvariant()))
				.OrderBy(x => x.Name, StringComparer.Ordinal);
			foreach (var file in descending ? files.Reverse() : files)
			{
				callback(file, file.Extension.ToLowerInvariant());
			}

			return true;
		};

		private static readonly string SinglePass = Migrate(d => new[] { Path.Combine(d, "S.csproj") });

		public static IEnumerable<object[]> Inputs()
		{
			yield return new object[] { "sln+slnx", (Func<string, string[]>)(d => new[] { Path.Combine(d, "S.sln"), Path.Combine(d, "S.slnx") }), false, false };
			yield return new object[] { "slnx+sln", (Func<string, string[]>)(d => new[] { Path.Combine(d, "S.slnx"), Path.Combine(d, "S.sln") }), false, false };
			yield return new object[] { "sln+sln", (Func<string, string[]>)(d => new[] { Path.Combine(d, "S.sln"), Path.Combine(d, "Two.sln") }), false, false };
			yield return new object[] { "sln+csproj", (Func<string, string[]>)(d => new[] { Path.Combine(d, "S.sln"), Path.Combine(d, "S.csproj") }), false, false };
			yield return new object[] { "csproj+sln", (Func<string, string[]>)(d => new[] { Path.Combine(d, "S.csproj"), Path.Combine(d, "S.sln") }), false, false };
			yield return new object[] { "csproj twice", (Func<string, string[]>)(d => new[] { Path.Combine(d, "S.csproj"), Path.Combine(d, "S.csproj") }), false, false };
			yield return new object[] { "glob ascending", (Func<string, string[]>)(d => new[] { Path.Combine(d, "*") }), true, false };
			yield return new object[] { "glob descending", (Func<string, string[]>)(d => new[] { Path.Combine(d, "*") }), true, true };
		}

		[Theory]
		[MemberData(nameof(Inputs))]
		public void ProjectReachedSeveralTimesEqualsSinglePass(string name, Func<string, string[]> items, bool glob, bool descending)
		{
			var result = glob ? Migrate(d => items(d), Glob(descending)) : Migrate(d => items(d));

			Assert.DoesNotContain("Compile", result);
			Assert.Equal(SinglePass, result);
		}

		private sealed class CountingTransformation : ITransformation
		{
			public int Calls;
			public void Transform(Project definition) => Calls++;
		}

		private static FileInfo Csproj() => new FileInfo(Path.Combine(NewDirectory(), "S.csproj"));

		[Fact]
		public void ConverterReturnsTheSameInstanceAndTransformsOnce()
		{
			var counter = new CountingTransformation();
			var options = new ConversionOptions { ProjectCache = new DefaultProjectCache(), PreDefaultTransforms = new ITransformation[] { counter } };
			var converter = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, options);
			var file = Csproj();

			var first = converter.ProcessProjectFile(file, null);
			var second = converter.ProcessProjectFile(new FileInfo(file.FullName), null);

			Assert.NotNull(first);
			Assert.Same(first, second);
			Assert.Equal(1, counter.Calls);
		}

		[Fact]
		public void ANewConverterTransformsAgain()
		{
			var counter = new CountingTransformation();
			var options = new ConversionOptions { ProjectCache = new DefaultProjectCache(), PreDefaultTransforms = new ITransformation[] { counter } };
			var file = Csproj();

			new ProjectConverter(NoopLogger.Instance, BasicReadTransformationSet.Instance, options).ProcessProjectFile(file, null);
			new ProjectConverter(NoopLogger.Instance, BasicReadTransformationSet.Instance, options).ProcessProjectFile(file, null);

			Assert.Equal(2, counter.Calls);
		}

		[Fact]
		public void WorksWithoutProjectCache()
		{
			var counter = new CountingTransformation();
			var options = new ConversionOptions { ProjectCache = NoProjectCache.Instance, PreDefaultTransforms = new ITransformation[] { counter } };
			var converter = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, options);
			var file = Csproj();

			var first = converter.ProcessProjectFile(file, null);
			var second = converter.ProcessProjectFile(file, null);

			Assert.Same(first, second);
			Assert.Equal(1, counter.Calls);
		}

		[Fact]
		public void FailedProjectsAreNotRemembered()
		{
			var counter = new CountingTransformation();
			var options = new ConversionOptions { PreDefaultTransforms = new ITransformation[] { counter } };
			var converter = new ProjectConverter(NoopLogger.Instance, Vs15TransformationSet.Instance, options);
			var file = new FileInfo(Path.Combine(NewDirectory(), "Missing.csproj"));

			Assert.Null(converter.ProcessProjectFile(file, null));
			File.Copy(Path.Combine(file.DirectoryName, "S.csproj"), file.FullName);
			Assert.NotNull(converter.ProcessProjectFile(new FileInfo(file.FullName), null));
			Assert.Equal(1, counter.Calls);
		}
	}
}
