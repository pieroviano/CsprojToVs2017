using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Project2015To2017.Definition;

namespace Project2015To2017
{
	/// <summary>
	/// Helper library to filter out unsupported project types
	/// </summary>
	public static class UnsupportedProjectTypes
	{
		/// <summary>
		/// Check for unsupported ProjectTypeGuids in project
		/// </summary>
		/// <param name="project">source project to check</param>
		/// <returns></returns>
		public static UnsupportedProjectReason IsUnsupportedProjectType(Project project)
		{
			if (project == null) throw new ArgumentNullException(nameof(project));

			if (DetectEntityFramework(project).Blocking)
				return UnsupportedProjectReason.EntityFramework;

			var guidTypes = project.IterateProjectTypeGuids();

			// if any guid matches an unsupported type, return true
			return guidTypes.Any(t => unsupportedGuids.ContainsKey(t.guid)) ? UnsupportedProjectReason.NotSupportedProjectType : UnsupportedProjectReason.Supported;
		}

		/// <summary>
		/// Entity Framework 6.3 is the first version whose tooling works with SDK-style projects.
		/// </summary>
		private static readonly Version FirstSdkStyleCompatibleEntityFramework = new Version(6, 3);

		/// <summary>
		/// Looks for evidence of Entity Framework 6 in the project: an <c>EntityFramework</c> package or assembly
		/// reference, or EDMX models. A folder named "Migrations" alone is not evidence (other migration frameworks use it).
		/// </summary>
		/// <param name="project">source project to check</param>
		public static EntityFrameworkDetection DetectEntityFramework(Project project)
		{
			if (project == null) throw new ArgumentNullException(nameof(project));

			// EF Designer models can not be converted.
			if (project.ProjectFolder != null)
			{
				var edmx = project.FindAllWildcardFiles("edmx").FirstOrDefault();
				if (edmx != null)
				{
					return new EntityFrameworkDetection(
						true, null, $"EDMX model '{project.ProjectFolder.GetRelativePathTo(edmx)}' found");
				}
			}

			var package = project.PackageReferences?.FirstOrDefault(x =>
				string.Equals(x.Id, EntityFrameworkId, StringComparison.OrdinalIgnoreCase));
			if (package != null)
			{
				var version = TryParseVersion(package.Version);
				return new EntityFrameworkDetection(
					version == null || version < FirstSdkStyleCompatibleEntityFramework,
					version,
					$"package {EntityFrameworkId} {package.Version ?? "(no version)"} referenced");
			}

			var assembly = project.AssemblyReferences?.FirstOrDefault(x =>
				string.Equals(x.Include?.Split(',')[0].Trim(), EntityFrameworkId, StringComparison.OrdinalIgnoreCase));
			if (assembly != null)
			{
				// The EF 6.x assembly version is always 6.0.0.0: the package version in the HintPath is the only hint.
				var match = Regex.Match(assembly.HintPath ?? string.Empty,
					@"EntityFramework\.(\d+(\.\d+)+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
				var version = match.Success ? TryParseVersion(match.Groups[1].Value) : null;
				return new EntityFrameworkDetection(
					version == null || version < FirstSdkStyleCompatibleEntityFramework,
					version,
					$"assembly reference '{assembly.Include}' found" +
					(version == null ? " (version unknown)" : $" (version {version})"));
			}

			return EntityFrameworkDetection.None;
		}

		private const string EntityFrameworkId = "EntityFramework";

		private static Version TryParseVersion(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
				return null;

			// NuGet ranges ("[6.2.0]", "(,7.0)"), floating versions ("6.*") and pre-release labels ("6.3.0-preview1").
			var text = value.Trim().Trim('[', ']', '(', ')').Split(',')[0].Split('-', '+')[0].Trim();
			if (text.Length > 0 && text.IndexOf('.') < 0) text += ".0";
			return Version.TryParse(text, out var version) ? version : null;
		}

		/// <summary>
		/// Guids that cannot be converted, with the product name used in messages
		/// </summary>
		/// <remarks>
		/// Types of projects that are not supported:
		/// https://github.com/dotnet/project-system/blob/master/docs/feature-comparison.md
		/// The GUIDs taken from
		/// https://www.codeproject.com/Reference/720512/List-of-Visual-Studio-Project-Type-GUIDs
		/// Note that the list here is in upper case but project file guids are normally lower case
		/// This list does not include Windows Forms apps, these have no type guid
		/// </remarks>
		private static readonly Dictionary<Guid, string> unsupportedGuids = new Dictionary<Guid, string>
		{
			{ Guid.ParseExact("8BB2217D-0F2D-49D1-97BC-3654ED321F3B", "D"), "ASP.NET 5" },
			{ Guid.ParseExact("603C0E0B-DB56-11DC-BE95-000D561079B0", "D"), "ASP.NET MVC 1" },
			{ Guid.ParseExact("F85E285D-A4E0-4152-9332-AB1D724D3325", "D"), "ASP.NET MVC 2" },
			{ Guid.ParseExact("E53F8FEA-EAE0-44A6-8774-FFD645390401", "D"), "ASP.NET MVC 3" },
			{ Guid.ParseExact("E3E379DF-F4C6-4180-9B81-6769533ABE47", "D"), "ASP.NET MVC 4" },
			{ Guid.ParseExact("349C5851-65DF-11DA-9384-00065B846F21", "D"), "ASP.NET MVC 5" },
		};

		/// <summary>
		/// The unsupported project types (GUID and product name) the project declares in <c>ProjectTypeGuids</c>.
		/// </summary>
		public static IReadOnlyList<(Guid guid, string name)> GetUnsupportedProjectTypes(Project project)
		{
			if (project == null) throw new ArgumentNullException(nameof(project));

			return project.IterateProjectTypeGuids()
				.Where(t => unsupportedGuids.ContainsKey(t.guid))
				.Select(t => (t.guid, unsupportedGuids[t.guid]))
				.ToList();
		}

		/// <summary>
		/// The product name of a known unsupported project type GUID (e.g. "ASP.NET MVC 5"), or null when it is not one of them.
		/// </summary>
		public static string GetUnsupportedProjectTypeName(Guid guid)
		{
			return unsupportedGuids.TryGetValue(guid, out var name) ? name : null;
		}
	}
}
