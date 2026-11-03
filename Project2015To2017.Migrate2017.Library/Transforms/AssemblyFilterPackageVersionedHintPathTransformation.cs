using System.Linq;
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
			return PackageFolderMatcher.PointsIntoPackageFolder(assembly.HintPath, packageIds);
		}
	}
}
