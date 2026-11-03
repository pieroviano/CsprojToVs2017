using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;

namespace Project2015To2017.Transforms
{
	public sealed class NuGetPackageTransformation
		: ITransformationWithTargetMoment, ILegacyOnlyProjectTransformation
	{
		private readonly ILogger logger;

		public NuGetPackageTransformation(ILogger logger = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
		}

		public void Transform(Project definition)
		{
			if (definition.PackageConfiguration == null)
			{
				return;
			}

			var packageConfig = PopulatePlaceHolders(definition);

			ConstrainPackageReferences(definition, packageConfig);

			definition.PackageConfiguration = packageConfig;
		}

		private void ConstrainPackageReferences(Project definition, PackageConfiguration packageConfig)
		{
			var rawPackageReferences = definition.PackageReferences;
			var dependencies = packageConfig.Dependencies;
			if (dependencies == null || rawPackageReferences == null)
			{
				return;
			}

			// A nuspec dependency without id or version (tolerated by e.g. Chocolatey) cannot constrain anything:
			// the version of the matching package reference, if any, is kept.
			var packageIdConstraints = new List<(string PackageId, string Version)>();
			foreach (var dependency in dependencies)
			{
				var id = dependency.Attribute("id")?.Value;
				var version = dependency.Attribute("version")?.Value;
				if (string.IsNullOrWhiteSpace(id))
				{
					logger.LogWarning("Project {Project}: nuspec dependency {Dependency} has no id, ignoring it", definition.ProjectName, dependency.ToString());
					continue;
				}

				if (string.IsNullOrWhiteSpace(version))
				{
					logger.LogWarning("Project {Project}: nuspec dependency {Dependency} has no version, keeping the version of the package reference, if any", definition.ProjectName, id);
					continue;
				}

				packageIdConstraints.Add((id, version));
			}

			foreach (var packageReference in rawPackageReferences)
			{
				var matchingPackage = packageIdConstraints
					.Where(dependency => packageReference.Id.Equals(dependency.PackageId, StringComparison.OrdinalIgnoreCase))
					.Select(dependency => ((string PackageId, string Version)?)dependency)
					.FirstOrDefault();

				if (matchingPackage.HasValue)
				{
					packageReference.Version = matchingPackage.Value.Version;
				}
			}
		}

		private PackageConfiguration PopulatePlaceHolders(Project project)
		{
			var rawPackageConfig = project.PackageConfiguration;
			var assemblyAttributes = project.AssemblyAttributes;

			return new PackageConfiguration
			{
				//Id does not need to be specified in new project format if it is just the same as the assembly name
				Id = rawPackageConfig.Id == "$id$" ? null : rawPackageConfig.Id,
				Version = PopulatePlaceHolder("version", rawPackageConfig.Version, assemblyAttributes?.InformationalVersion ?? assemblyAttributes?.Version),
				Authors = PopulatePlaceHolder("author", rawPackageConfig.Authors, assemblyAttributes?.Company),
				Description = PopulatePlaceHolder("description", rawPackageConfig.Description, assemblyAttributes?.Description ),
				Copyright = PopulatePlaceHolder("copyright", rawPackageConfig.Copyright, assemblyAttributes?.Copyright),
				LicenseUrl = rawPackageConfig.LicenseUrl,
				ProjectUrl = rawPackageConfig.ProjectUrl,
				IconUrl = rawPackageConfig.IconUrl,
				Tags = rawPackageConfig.Tags,
				ReleaseNotes = rawPackageConfig.ReleaseNotes,
				RequiresLicenseAcceptance = rawPackageConfig.RequiresLicenseAcceptance,
				Dependencies = rawPackageConfig.Dependencies,
				NuspecFile = rawPackageConfig.NuspecFile
			};
		}

		private string PopulatePlaceHolder(string placeHolder, string nuSpecValue, string assemblyAttributeValue)
		{
			if (nuSpecValue == $"${placeHolder}$")
			{
				return assemblyAttributeValue ?? nuSpecValue;
			}

			return nuSpecValue;
		}

		public TargetTransformationExecutionMoment ExecutionMoment =>
			TargetTransformationExecutionMoment.Early;
	}
}
