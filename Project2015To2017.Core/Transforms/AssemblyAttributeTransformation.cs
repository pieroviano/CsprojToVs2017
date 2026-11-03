using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;

namespace Project2015To2017.Transforms
{
	public sealed class AssemblyAttributeTransformation
		: ITransformationWithTargetMoment, ILegacyOnlyProjectTransformation
	{
		private readonly ILogger logger;

		/// <summary>
		/// Attribute names (without the "Attribute" suffix) that can be ignored, with the action that drops the attribute
		/// from the AssemblyInfo model and the name of the project property it would otherwise be moved to.
		/// </summary>
		private static readonly Dictionary<string, (System.Action<AssemblyAttributes> drop, string property)> IgnorableAttributes =
			new Dictionary<string, (System.Action<AssemblyAttributes>, string)>(System.StringComparer.OrdinalIgnoreCase)
			{
				{ "AssemblyTitle", (a => a.Title = null, "AssemblyTitle") },
				{ "AssemblyCompany", (a => a.Company = null, "Company") },
				{ "AssemblyProduct", (a => a.Product = null, "Product") },
				{ "AssemblyCopyright", (a => a.Copyright = null, "Copyright") },
				{ "AssemblyDescription", (a => a.Description = null, "Description") },
				{ "AssemblyTrademark", (a => a.Trademark = null, null) },
				{ "AssemblyCulture", (a => a.Culture = null, null) },
				{ "AssemblyConfiguration", (a => a.Configuration = null, null) },
				{ "NeutralResourcesLanguage", (a => a.NeutralLanguage = null, "NeutralLanguage") },
				{ "AssemblyVersion", (a => a.Version = null, "AssemblyVersion") },
				{ "AssemblyFileVersion", (a => a.FileVersion = null, "FileVersion") },
				{ "AssemblyInformationalVersion", (a => a.InformationalVersion = null, "Version") },
			};

		public AssemblyAttributeTransformation(ILogger logger, bool keepAssemblyInfoFile = false,
			IReadOnlyCollection<string> ignoredAttributes = null)
		{
			this.logger = logger;
			this.KeepAssemblyInfoFile = keepAssemblyInfoFile;
			this.IgnoredAttributes = ignoredAttributes ?? new string[0];
		}

		public bool KeepAssemblyInfoFile { get; }

		/// <summary>
		/// Assembly attribute names (with or without the "Attribute" suffix, case-insensitive) that are dropped
		/// instead of being moved into the project file. See <see cref="ConversionOptions.IgnoredAssemblyAttributes"/>.
		/// </summary>
		public IReadOnlyCollection<string> IgnoredAttributes { get; }

		private static string NormalizeAttributeName(string name)
		{
			name = (name ?? string.Empty).Trim();
			return name.EndsWith("Attribute", System.StringComparison.OrdinalIgnoreCase) && name.Length > "Attribute".Length
				? name.Substring(0, name.Length - "Attribute".Length)
				: name;
		}

		/// <summary>Drops the ignored attributes from the model and returns the project property names that must not be emitted.</summary>
		private HashSet<string> ApplyIgnoredAttributes(Project definition)
		{
			var ignoredProperties = new HashSet<string>();
			foreach (var requested in IgnoredAttributes)
			{
				var name = NormalizeAttributeName(requested);
				if (!IgnorableAttributes.TryGetValue(name, out var entry))
				{
					logger.LogWarning(
						"Project '{ProjectName}': cannot ignore assembly attribute '{Attribute}', supported names are: {Known}",
						definition.GetDisplayName(), requested, string.Join(", ", IgnorableAttributes.Keys));
					continue;
				}

				entry.drop(definition.AssemblyAttributes);
				if (entry.property != null)
				{
					ignoredProperties.Add(entry.property);
				}
			}

			return ignoredProperties;
		}

		public void Transform(Project definition)
		{
			if (definition.AssemblyAttributes == null)
			{
				if (definition.HasMultipleAssemblyInfoFiles)
				{
					definition.SetProperty("GenerateAssemblyInfo", "false");
				}

				return;
			}

			if (definition.AssemblyAttributeProperties.Count > 0)
			{
				// Already applied to this Project instance (it was run through the pipeline again, e.g. via a project cache);
				// adding the properties again would repeat them in the primary property group.
				return;
			}

			if (!this.KeepAssemblyInfoFile)
			{
				var contentsBefore = definition.AssemblyAttributes.FileContents.ToFullString();
				var ignoredProperties = ApplyIgnoredAttributes(definition);
				var ignoredSomething = contentsBefore != definition.AssemblyAttributes.FileContents.ToFullString();
				var nodes = AssemblyAttributeNodes(definition.AssemblyAttributes, definition.PackageConfiguration, logger, definition.GetDisplayName(),
					ignoredSomething);
				definition.AssemblyAttributeProperties = definition.AssemblyAttributeProperties
					.Concat(nodes.Where(x => !ignoredProperties.Contains(x.Name.LocalName)))
					.ToArray();
			}
			else
			{
				if (IgnoredAttributes.Count > 0)
				{
					logger.LogWarning("Project '{ProjectName}': ignored assembly attributes are not applied because the AssemblyInfo file is kept",
						definition.GetDisplayName());
				}

				logger.LogInformation("Keep AssemblyInfo");
				definition.AssemblyAttributeProperties = new[] { new XElement("GenerateAssemblyInfo", "false") };
			}

			//Add to the primary property group, which then gives scope for other generic transforms to process it
			definition.PrimaryPropertyGroup().Add(definition.AssemblyAttributeProperties);

			MarkForDeletion(definition);
		}

		private void MarkForDeletion(Project definition)
		{
			if (definition.AssemblyAttributes.File != null && PointlessAssemblyInfo(definition.AssemblyAttributes))
			{
				definition.Deletions = definition
					.Deletions
					.Concat(new[] { definition.AssemblyAttributes.File })
					.ToArray();

				if (AssemblyInfoFolderJustAssemblyInfo(definition.AssemblyAttributes))
				{
					definition.Deletions = definition
						.Deletions
						.Concat(new[] { definition.AssemblyAttributes.File.Directory })
						.ToArray();
				}
			}
		}

		private bool AssemblyInfoFolderJustAssemblyInfo(AssemblyAttributes assemblyAttributes)
		{
			//Look if only the assembly info file is in the directory
			return assemblyAttributes.File.Directory.EnumerateFileSystemInfos().Count() <= 1;
		}

		private bool PointlessAssemblyInfo(AssemblyAttributes assemblyAttributes)
		{
			var file = assemblyAttributes.FileContents;

			return !file.Members.Any() && !file.AttributeLists.Any();
		}

		private static IReadOnlyList<XElement> AssemblyAttributeNodes(AssemblyAttributes assemblyAttributes, PackageConfiguration packageConfig, ILogger logger, string projectName, bool ignoredAny)
		{
			logger.LogDebug("Moving attributes from AssemblyInfo to project file");

			var versioningProperties = VersioningProperties(assemblyAttributes, packageConfig, logger, projectName);
			var otherProperties = OtherProperties(assemblyAttributes, packageConfig, logger, projectName);

			var childNodes = otherProperties.Concat(versioningProperties).ToArray();

			if (childNodes.Length == 0 && !ignoredAny)
			{
				//Assume that the assembly info is coming from another file
				//which we don't have sight of so leave it up to consumer to
				//convert over if they wish
				return new[] { new XElement("GenerateAssemblyInfo", "false") };
			}

			return childNodes;
		}

		private static IReadOnlyList<XElement> OtherProperties(AssemblyAttributes assemblyAttributes, PackageConfiguration packageConfig, ILogger logger, string projectName)
		{
			var configCanBeStripped = string.IsNullOrEmpty(assemblyAttributes.Configuration);

			var toReturn = new[]
			{
				CreateElementIfNotNullOrEmpty(assemblyAttributes.Title, "AssemblyTitle"),
				CreateElementIfNotNullOrEmpty(assemblyAttributes.Company, "Company"),
				CreateElementIfNotNullOrEmpty(assemblyAttributes.Product, "Product"),
				CreateElementIfNotNullOrEmpty(assemblyAttributes.NeutralLanguage, "NeutralLanguage"),


				//And a couple of properties which can be superceded by the package config
				CreateElementIfNotNullOrEmpty(assemblyAttributes.Description, packageConfig?.Description, "Description", logger, projectName),
				CreateElementIfNotNullOrEmpty(assemblyAttributes.Copyright, packageConfig?.Copyright, "Copyright", logger, projectName),

				!configCanBeStripped
					?
					//If it is included, chances are that the developer has used
					//preprocessor flags which we can't yet process
					//so just leave it in AssemblyInfo file
					new XElement("GenerateAssemblyConfigurationAttribute", false)
					: null
			}.Where(x => x != null).ToArray();

			assemblyAttributes.Title = null;
			assemblyAttributes.Company = null;
			assemblyAttributes.Description = null;
			assemblyAttributes.Product = null;
			assemblyAttributes.Copyright = null;
			assemblyAttributes.NeutralLanguage = null;

			if (assemblyAttributes.Culture == string.Empty)
			{
				assemblyAttributes.Culture = null;
			}

			if (assemblyAttributes.Trademark == string.Empty)
			{
				assemblyAttributes.Trademark = null;
			}

			if (configCanBeStripped)
			{
				assemblyAttributes.Configuration = null;
			}

			return toReturn;
		}

		private static XElement CreateElementIfNotNullOrEmpty(string assemblyInfoValue, string packageConfigValue, string description, ILogger logger, string projectName)
		{
			if (packageConfigValue != null && packageConfigValue != assemblyInfoValue)
			{
				if (assemblyInfoValue != null)
				{
					logger.LogWarning(
						$"Project '{projectName}': taking nuspec {description} property value {packageConfigValue} " +
						$"over AssemblyInfo value {assemblyInfoValue}");
				}

				return CreateElementIfNotNullOrEmpty(packageConfigValue, description);
			}
			else
			{
				return CreateElementIfNotNullOrEmpty(assemblyInfoValue, description);
			}
		}

		private static IReadOnlyList<XElement> VersioningProperties(AssemblyAttributes assemblyAttributes,
			PackageConfiguration packageConfig, ILogger logger, string projectName)
		{
			var toReturn = new[]
			{
				assemblyAttributes.IsNonDeterministic ? new XElement("Deterministic", false) : null,
				CreateElementIfNotNullOrEmpty(assemblyAttributes.InformationalVersion, packageConfig?.Version, "Version", logger, projectName),
				CreateElementIfNotNullOrEmpty(assemblyAttributes.Version, "AssemblyVersion"),

				//The AssemblyInfo behaviour was to fallback on the AssemblyVersion for the file version
				//but in the new format, this doesn't happen so we explicitly copy the value across
				CreateElementIfNotNullOrEmpty(assemblyAttributes.FileVersion, "FileVersion") ?? CreateElementIfNotNullOrEmpty(assemblyAttributes.Version, "FileVersion")
			}.Where(x => x != null).ToArray();

			assemblyAttributes.InformationalVersion = null;
			assemblyAttributes.Version = null;
			assemblyAttributes.FileVersion = null;

			return toReturn;
		}

		private static XElement CreateElementIfNotNullOrEmpty(string attribute, string name)
		{
			return !string.IsNullOrEmpty(attribute) ? new XElement(name, attribute) : null;
		}

		public TargetTransformationExecutionMoment ExecutionMoment =>
			TargetTransformationExecutionMoment.Early;
	}
}