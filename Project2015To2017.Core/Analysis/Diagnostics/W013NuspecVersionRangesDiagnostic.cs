using System.Collections.Generic;
using System.Linq;
using Project2015To2017.Definition;

namespace Project2015To2017.Analysis.Diagnostics
{
	/// <summary>
	/// W013 (#141, informational): version ranges of nuspec dependencies, such as <c>[2.1, 3)</c>, move into the
	/// <c>PackageReference</c> version of the project file. Updating the package from the NuGet UI replaces that
	/// value with a single version, so the range has to be restored by hand afterwards.
	/// </summary>
	public sealed class W013NuspecVersionRangesDiagnostic : DiagnosticBase
	{
		public W013NuspecVersionRangesDiagnostic() : base(13)
		{
		}

		public override bool SkipForModernProject => true;

		/// <inheritdoc />
		public override IReadOnlyList<IDiagnosticResult> Analyze(Project project)
		{
			var list = new List<IDiagnosticResult>();
			var dependencies = project.PackageConfiguration?.Dependencies;
			if (dependencies == null)
			{
				return list;
			}

			foreach (var dependency in dependencies)
			{
				var id = dependency.Attribute("id")?.Value;
				var version = dependency.Attribute("version")?.Value?.Trim();
				if (string.IsNullOrWhiteSpace(id) || !IsRange(version))
				{
					continue;
				}

				list.Add(
					CreateDiagnosticResult(project,
							$"The nuspec dependency '{id}' has the version range '{version}'; it becomes the PackageReference version of the project file, " +
							"and updating the package through the NuGet UI overwrites it with a single version. Check the range after every update.",
							project.PackageConfiguration.NuspecFile ?? project.FilePath)
						.LoadLocationFromElement(dependency));
			}

			return list;
		}

		/// <summary>NuGet interval notation: starts with [ or ( and/or contains a comma.</summary>
		internal static bool IsRange(string version)
		{
			return !string.IsNullOrEmpty(version)
				&& (version[0] == '[' || version[0] == '(' || version.Contains(","));
		}
	}
}
