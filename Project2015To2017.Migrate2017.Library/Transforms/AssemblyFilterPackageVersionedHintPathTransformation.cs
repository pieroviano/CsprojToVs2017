using System;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	/// <summary>
	/// Removes assembly references whose <c>HintPath</c> points into a <c>packages\&lt;Id&gt;.&lt;Version&gt;\</c>
	/// folder, wherever that folder is, provided the package <c>Id</c> is a known package of the project
	/// (packages.config or PackageReference). Unlike <see cref="AssemblyFilterHintedPackageReferencesTransformation"/>
	/// it does not need the path to be the configured or guessed NuGet packages folder.
	/// Opt-in (<see cref="ConversionOptions.RemovePackageDllReferences"/>), as it can remove references
	/// a project still needs when the package does not provide the same assembly.
	/// </summary>
	public sealed class AssemblyFilterPackageVersionedHintPathTransformation : ILegacyOnlyProjectTransformation
	{
		private static readonly Regex PackagesFolder = new Regex(
			@"(?:^|[/\\)])packages[/\\](?<folder>[^/\\]+)[/\\]",
			RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		private static readonly Regex VersionLike = new Regex(
			@"^\d+(\.\d+)*(-[0-9A-Za-z.\-]+)?(\+[0-9A-Za-z.\-]+)?$",
			RegexOptions.CultureInvariant);

		private readonly ILogger logger;

		public AssemblyFilterPackageVersionedHintPathTransformation(ILogger logger = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
		}

		public void Transform(Project definition)
		{
			if (definition.PackageReferences == null || definition.PackageReferences.Count == 0 ||
				definition.AssemblyReferences == null)
			{
				return;
			}

			var packageIds = definition.PackageReferences
				.Select(x => x.Id)
				.Where(x => !string.IsNullOrEmpty(x))
				.ToArray();

			var (kept, removed) = definition.AssemblyReferences
				.Split(assembly => !BelongsToKnownPackage(assembly, packageIds));

			foreach (var assemblyReference in removed)
			{
				assemblyReference.DefinitionElement?.Remove();
				logger.LogInformation("Removing reference {Reference} (HintPath {HintPath}): provided by a package reference.",
					assemblyReference.Include, assemblyReference.HintPath);
			}

			definition.AssemblyReferences = kept;
		}

		private static bool BelongsToKnownPackage(AssemblyReference assembly, string[] packageIds)
		{
			if (string.IsNullOrWhiteSpace(assembly.HintPath))
			{
				return false;
			}

			return PackagesFolder.Matches(assembly.HintPath)
				.Cast<Match>()
				.Select(m => m.Groups["folder"].Value)
				.Any(folder => packageIds.Any(id =>
					folder.Length > id.Length + 1 &&
					folder.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase) &&
					VersionLike.IsMatch(folder.Substring(id.Length + 1))));
		}
	}
}
