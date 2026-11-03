using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Project2015To2017.Reading
{
	public sealed class ProjectReader
	{
		private readonly Caching.IProjectCache projectCache;
		private readonly NuSpecReader nuspecReader;
		private readonly bool forceConversion;
		private readonly AssemblyInfoReader assemblyInfoReader;
		private readonly ProjectPropertiesReader projectPropertiesReader;
		private readonly ILogger logger;

		static ProjectReader() => EncodingSupport.EnsureRegistered();

		public ProjectReader(ILogger logger = null, ConversionOptions conversionOptions = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
			this.projectCache = conversionOptions?.ProjectCache ?? Caching.NoProjectCache.Instance;
			this.nuspecReader = new NuSpecReader(this.logger);
			this.forceConversion = conversionOptions?.ForceOnUnsupportedProjects ?? false;
			this.assemblyInfoReader = new AssemblyInfoReader(this.logger);
			this.projectPropertiesReader = new ProjectPropertiesReader(this.logger, conversionOptions?.UnknownTargetFrameworkCallback, conversionOptions);
		}

		public Project Read(string projectFilePath)
		{
			projectFilePath = projectFilePath ?? throw new ArgumentNullException(nameof(projectFilePath));
			return Read(new FileInfo(projectFilePath));
		}

		public Project Read(FileInfo projectFile)
		{
			projectFile = projectFile ?? throw new ArgumentNullException(nameof(projectFile));

			var filePath = projectFile.FullName;
			if (this.projectCache.TryGetValue(filePath, out var projectDefinition))
			{
				return projectDefinition;
			}

			XDocument projectXml;
			using (var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				projectXml = XDocument.Load(stream, LoadOptions.SetLineInfo);
			}

			var isLegacy = projectXml.Element(Project.XmlLegacyNamespace + "Project") != null;
			var isModern = projectXml.Element(XNamespace.None + "Project") != null;
			if (!isModern && !isLegacy)
			{
				this.logger.LogWarning("Project {Project}: this is not a MSBuild (Visual Studio) project file.", projectFile.Name);
				return null;
			}

			var packageConfig = this.nuspecReader.Read(projectFile);

			projectDefinition = new Project
			{
				IsModernProject = isModern,
				FilePath = projectFile,
				ProjectDocument = projectXml,
				PackageConfiguration = packageConfig,
				Deletions = Array.Empty<FileSystemInfo>(),
				AssemblyAttributeProperties = Array.Empty<XElement>()
			};

			projectDefinition.ProjectGuid = ReadProjectGuid(projectDefinition);
			projectDefinition.AssemblyReferences = LoadAssemblyReferences(projectDefinition);
			projectDefinition.ProjectReferences = LoadProjectReferences(projectDefinition);
			projectDefinition.PackagesConfigFile = FindPackagesConfigFile(projectFile);
			projectDefinition.PackageReferences = LoadPackageReferences(projectDefinition);
			projectDefinition.ItemGroups = LoadFileIncludes(projectDefinition);

			ProcessProjectReferences(projectDefinition);

			projectPropertiesReader.Read(projectDefinition);

			if (!projectDefinition.Valid)
			{
				return null;
			}

			projectDefinition.IntermediateOutputPaths = ReadIntermediateOutputPaths(projectDefinition);

			var assemblyAttributes = this.assemblyInfoReader.Read(projectDefinition);

			projectDefinition.AssemblyAttributes = assemblyAttributes;

			var projectSupported = UnsupportedProjectTypes.IsUnsupportedProjectType(projectDefinition);
			var entityFramework = UnsupportedProjectTypes.DetectEntityFramework(projectDefinition);
			var projectName = projectFile.Name;
			// get ProjectTypeGuids and check for unsupported types
			if (!this.forceConversion && projectSupported != UnsupportedProjectReason.Supported)
			{
				var message = default(string);
				switch (projectSupported)
				{
					case UnsupportedProjectReason.EntityFramework:
						message = $"Project '{projectName}': Entity Framework was detected ({entityFramework.Evidence}). " +
						          "Conversion of projects using Entity Framework older than 6.3 or EDMX models is not supported; " +
						          "use the force option to convert it anyway.";
						break;
					case UnsupportedProjectReason.NotSupportedProjectType:
						message = DescribeUnsupportedProjectType(projectName, projectDefinition);
						break;
				}
				this.logger.LogError(message);
				return null;
			}

			if (entityFramework.Detected)
			{
				// EmbeddedResourceUseDependentUponConvention is deliberately not added: it changes the resource naming of
				// every .resx in the project, which is only wanted when the EF migrations resources are affected.
				this.logger.LogWarning(
					$"Project '{projectName}': Entity Framework was detected ({entityFramework.Evidence}). " +
					"If the project has EF migrations, add <EmbeddedResourceUseDependentUponConvention>true</EmbeddedResourceUseDependentUponConvention> " +
					"to the converted project (it is not added automatically), otherwise migration resources are not found at run time.");
			}

			this.projectCache.Add(filePath, projectDefinition);

			return projectDefinition;
		}

		private static string DescribeUnsupportedProjectType(string projectName, Project project)
		{
			var types = UnsupportedProjectTypes.GetUnsupportedProjectTypes(project);
			var detected = string.Join(", ", types.Select(t => $"{t.name} {t.guid:B}"));
			return $"Project '{projectName}': unsupported project type detected in ProjectTypeGuids: {detected}. " +
			       "These web project types are not supported by the SDK-style project system " +
			       "(see https://github.com/dotnet/project-system/blob/master/docs/feature-comparison.md). " +
			       "Use the force option (--force) to convert it anyway.";
		}

		private Guid? ReadProjectGuid(Project projectDefinition)
		{
			var projectTypeNode = projectDefinition
				.ProjectDocument
				.Descendants(projectDefinition.XmlNamespace + "ProjectGuid")
				.FirstOrDefault();

			return projectTypeNode != null
				? Guid.Parse(projectTypeNode.Value)
				: default(Guid?);
		}

		private IReadOnlyList<string> ReadIntermediateOutputPaths(Project projectDefinition)
		{
			return projectDefinition
				.ProjectDocument
				.Descendants(projectDefinition.XmlNamespace + "IntermediateOutputPath")
				.Select(x => Path.IsPathRooted(x.Value) ? x.Value : projectDefinition.FilePath.DirectoryName + Path.DirectorySeparatorChar + x.Value)
				.Union(projectDefinition.Configurations.Select(x => projectDefinition.FilePath.DirectoryName + Path.DirectorySeparatorChar + "obj\\" + x))
				.ToArray();
		}

		private static void ProcessProjectReferences(Project projectDefinition)
		{
			foreach (var reference in projectDefinition.ProjectReferences)
			{
				if (reference.ProjectFile != null)
				{
					continue;
				}

				var path = reference.Include;
				var projectDirectory = projectDefinition.FilePath.DirectoryName;
				var adjustedPath = Extensions.MaybeAdjustFilePath(path, projectDirectory);
				reference.ProjectFile = new FileInfo(Path.Combine(projectDirectory, adjustedPath));
			}
		}

		private FileInfo FindPackagesConfigFile(FileInfo projectFile)
		{
			var packagesConfig = new FileInfo(Path.Combine(projectFile.DirectoryName, "packages.config"));

			if (!packagesConfig.Exists)
			{
				this.logger.LogDebug("Packages.config file not found.");
				return null;
			}

			return packagesConfig;
		}

		private IReadOnlyList<PackageReference> LoadPackageReferences(Project project)
		{
			try
			{
				var existingPackageReferences = project.ProjectDocument.Root
					.Elements(project.XmlNamespace + "ItemGroup")
					.Elements(project.XmlNamespace + "PackageReference")
					.Select(x =>
					{
						var includeAttribute = x.Attribute("Include");
						if (includeAttribute == null)
						{
							this.logger.LogWarning("Project {Project}: PackageReference {Tag} is missing the required Include attribute", project.GetDisplayName(), x);
							return null;
						}

						var packageReference = new PackageReference
						{
							Id = includeAttribute.Value,
							Version = x.Attribute("Version")?.Value ??
									  x.Element(project.XmlNamespace + "Version")?.Value,
							DefinitionElement = x
						};

						foreach (var attribute in x.Attributes())
						{
							var name = attribute.Name.LocalName;
							if (!attribute.IsNamespaceDeclaration && !IsIdentityMetadata(name))
							{
								packageReference.Metadata.Add(new KeyValuePair<string, string>(name, attribute.Value));
							}
						}

						foreach (var child in x.Elements())
						{
							var name = child.Name.LocalName;
							if (!IsIdentityMetadata(name))
							{
								packageReference.Metadata.Add(new KeyValuePair<string, string>(name, child.Value));
							}
						}

						packageReference.IsDevelopmentDependency =
							PackageReference.PrivateAssetsContainAll(packageReference.GetMetadata("PrivateAssets"));

						return packageReference;
					})
					.Where(x => x != null);

				var packageConfigPackages = ExtractReferencesFromPackagesConfig(project.PackagesConfigFile);

				var packageReferences = packageConfigPackages
					.Concat(existingPackageReferences)
					.ToList();

				foreach (var reference in packageReferences)
				{
					this.logger.LogDebug($"Found NuGet reference to {reference.Id}, version {reference.Version}.");
				}

				return packageReferences;
			}
			catch (XmlException e)
			{
				this.logger.LogError(default, e, "Project {Project}: got xml exception reading packages.config", project.GetDisplayName());
			}

			return Array.Empty<PackageReference>();
		}

		private static bool IsIdentityMetadata(string name)
		{
			return string.Equals(name, "Include", StringComparison.OrdinalIgnoreCase) ||
				   string.Equals(name, "Version", StringComparison.OrdinalIgnoreCase);
		}

		internal IEnumerable<PackageReference> ExtractReferencesFromPackagesConfig(FileInfo packagesConfig)
		{
			if (packagesConfig == null)
			{
				return Enumerable.Empty<PackageReference>();
			}

			XDocument packagesConfigDoc;
			using (var stream = File.Open(packagesConfig.FullName, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				packagesConfigDoc = XDocument.Load(stream);
			}

			var packageConfigPackages = (packagesConfigDoc.Element("packages")?.Elements("package") ?? Enumerable.Empty<XElement>())
				.Select(x =>
				{
					var id = x.Attribute("id")?.Value;
					if (string.IsNullOrWhiteSpace(id))
					{
						this.logger.LogWarning("Package {Tag} in {File} has no id, ignoring it", x, packagesConfig.FullName);
						return null;
					}

					// A missing version is tolerated: the package reference is kept without one
					return new PackageReference
					{
						Id = id,
						Version = x.Attribute("version")?.Value,
						IsDevelopmentDependency = x.Attribute("developmentDependency")?.Value == "true"
					};
				})
				.Where(x => x != null);

			return packageConfigPackages;
		}

		private IReadOnlyList<ProjectReference> LoadProjectReferences(Project project)
		{
			var projectReferences = project.ProjectDocument.Root
				.Elements(project.XmlNamespace + "ItemGroup")
				.Elements(project.XmlNamespace + "ProjectReference")
				.Select(CreateProjectReference)
				.ToList();

			return projectReferences;

			ProjectReference CreateProjectReference(XElement x)
			{
				var projectGuid = x.Element(project.XmlNamespace + "Project")?.Value;
				var embedInteropTypes = x.Element(project.XmlNamespace + "EmbedInteropTypes")?.Value;

				var reference = new ProjectReference
				{
					Include = x.Attribute("Include").Value,
					ProjectName = x.Element(project.XmlNamespace + "Name")?.Value,
					Aliases = x.Element(project.XmlNamespace + "Aliases")?.Value,
					EmbedInteropTypes = string.Equals(embedInteropTypes, "true", StringComparison.OrdinalIgnoreCase),
					DefinitionElement = x
				};

				if (!string.IsNullOrEmpty(projectGuid))
				{
					reference.ProjectGuid = Guid.Parse(projectGuid);
				}

				return reference;
			}
		}

		private List<AssemblyReference> LoadAssemblyReferences(Project project)
		{
			return project.ProjectDocument.Root
				?.Elements(project.XmlNamespace + "ItemGroup")
				.Elements(project.XmlNamespace + "Reference")
				.Select(FormatAssemblyReference)
				.ToList();

			AssemblyReference FormatAssemblyReference(XElement referenceElement)
			{
				var include = referenceElement.Attribute("Include")?.Value;

				var specificVersion = GetElementValue(referenceElement, "SpecificVersion");

				var hintPath = GetElementValue(referenceElement, "HintPath");

				var isPrivate = GetElementValue(referenceElement, "Private");

				var embedInteropTypes = GetElementValue(referenceElement, "EmbedInteropTypes");

				var output = new AssemblyReference
				{
					Include = include,
					EmbedInteropTypes = embedInteropTypes,
					HintPath = hintPath,
					Private = isPrivate,
					SpecificVersion = specificVersion,
					DefinitionElement = referenceElement,
				};

				return output;
			}
		}

		private static string GetElementValue(XElement reference, string elementName)
		{
			var element = reference.Descendants().FirstOrDefault(x => x.Name.LocalName == elementName);

			return element?.Value;
		}

		private static List<XElement> LoadFileIncludes(Project project)
		{
			var items = project.ProjectDocument
							?.Element(project.XmlNamespace + "Project")
							?.Elements(project.XmlNamespace + "ItemGroup")
							.ToList()
						?? new List<XElement>();

			return items;
		}
	}
}