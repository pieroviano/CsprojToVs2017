using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	public sealed class FileTransformation : ILegacyOnlyProjectTransformation
	{
		private static readonly IReadOnlyCollection<string> ItemsToProjectChecked = new[]
		{
			"None",
			"Content",
			"AdditionalFiles",
			"CodeAnalysisDictionary",
			"ApplicationDefinition",
			"Page",
			"Resource",
			"SplashScreen",
			"DesignData",
			"DesignDataWithDesignTimeCreatableTypes",
			"EntityDeploy",
			"XamlAppDef",
			"EmbeddedResource",
		};

		private static readonly IReadOnlyCollection<string> ItemsToProjectAlways = new[]
		{
			"Reference",
			"ProjectReference",
			"PackageReference",
			"COMReference",
			"Antlr4",
			"Antlr3"
		};

		private static readonly IReadOnlyCollection<string> EnableDefaultItemsPropertyNames = new[]
		{
			"EnableDefaultItems",
			"EnableDefaultCompileItems",
			"EnableDefaultEmbeddedResourceItems",
			"EnableDefaultNoneItems",
		};

		private readonly ILogger logger;
		private readonly bool keepExplicitCompileItems;

		public FileTransformation(ILogger logger = null)
			: this(logger, false)
		{
		}

		/// <param name="logger">Logger, or null.</param>
		/// <param name="keepExplicitCompileItems">
		/// Opt-in (<see cref="ConversionOptions.KeepExplicitCompileItems"/>, #270): keep every explicit
		/// <c>Compile</c> item as written and set <c>EnableDefaultCompileItems=false</c> instead of relying on the SDK globs.
		/// </param>
		public FileTransformation(ILogger logger, bool keepExplicitCompileItems)
		{
			this.logger = logger ?? NoopLogger.Instance;
			this.keepExplicitCompileItems = keepExplicitCompileItems;
		}

		public void Transform(Project definition)
		{
			var (keepItems, removeQueue) = definition.ItemGroups
				.SelectMany(x => x.Elements())
				.Split(x => KeepFileInclusion(x, definition, keepExplicitCompileItems));

			// For all retained Page, Content, etc that have .cs extension we get file paths.
			// For all these paths we add <Compile Remove="(path)" />.
			// So that there is no wildcard match like <Compile Include="**/*.cs" /> for file test.cs,
			// already included as (e.g.) Content: <Content Include="test.cs" />
			var otherIncludedFilesMatchingWildcard = keepItems
				.Where(x => x.Name.LocalName != "Compile")
				.Select(x => x.ExtractIncludeItemPath().value)
				.Where(x => !string.IsNullOrEmpty(x))
				.Select(x => x.UnescapeMSBuild())
				.Where(x => x.EndsWith("." + definition.CodeFileExtension, StringComparison.OrdinalIgnoreCase))
				.ToImmutableArray();

			foreach (var includeMatchingWildcard in otherIncludedFilesMatchingWildcard)
			{
				logger.LogTrace("Excluding non-Compile code item: {Item}", includeMatchingWildcard);
			}

			if (definition.IsModernProject)
			{
				var foundDefaultWildcardSwitch = EnableDefaultItemsPropertyNames.FirstOrDefault(x => definition.Property(x, true) != null);
				if (!string.IsNullOrEmpty(foundDefaultWildcardSwitch))
				{
					logger.LogDebug("Modern project has some default wildcards disabled ({Switch}); still, no glob search will be performed to avoid introducing errors", foundDefaultWildcardSwitch);
				}
				else
				{
					logger.LogTrace("Modern project has default wildcards, no glob search will be performed");
				}
			}
			else
			{
				var wildcardIncludes = keepItems
					.Where(x => x.Name.LocalName == "Compile")
					.Select(x => x.ExtractIncludeItemPath().value)
					.Where(x => x != null && x.Contains("*"))
					.ToImmutableArray();
				if (wildcardIncludes.Length > 0)
				{
					logger.LogWarning(
						"Project {Project}: wildcard include detected, please check for erroneous inclusion of additional files.",
						definition.GetDisplayName());

					foreach (var wildcard in wildcardIncludes)
					{
						logger.LogTrace("Wildcard include: {Item}", wildcard);
					}
				}
				else
				{
					var referencedItems = definition.ItemGroups
						.SelectMany(x => x.Elements())
						.Where(x => x.Name.LocalName == "Compile")
						.Select(x => x.ExtractIncludeItemPath().value)
						.Where(x => !string.IsNullOrEmpty(x))
						// MSBuild unescapes %XX in items (RelayCommand%28Of T%29.vb is RelayCommand(Of T).vb on disk)
						.Select(x => x.UnescapeMSBuild());

					// Do file search, find all real files matching glob pattern
					var nonReferencedWildcardMatchingItems = definition
						.FindAllWildcardFiles(definition.CodeFileExtension)
						.Select(x => definition.ProjectFolder.GetRelativePathTo(x))
						.Except(referencedItems, Extensions.PathEqualityComparer)
						.ToImmutableArray();

					foreach (var includeMatchingWildcard in nonReferencedWildcardMatchingItems)
					{
						logger.LogTrace("Excluding non-Compile-referenced wildcard-matching item: {Item}",
						                includeMatchingWildcard);
					}

					otherIncludedFilesMatchingWildcard = otherIncludedFilesMatchingWildcard
						.Union(nonReferencedWildcardMatchingItems, Extensions.PathEqualityComparer)
						.ToImmutableArray();
				}
			}

			if (keepExplicitCompileItems)
			{
				// No Compile glob is active, so there is nothing to remove from it
				definition.SetProperty("EnableDefaultCompileItems", "false");
				logger.LogDebug("Project {Project}: explicit Compile items kept, EnableDefaultCompileItems set to false", definition.GetDisplayName());
			}
			else if (otherIncludedFilesMatchingWildcard.Length > 0)
			{
				var itemGroup = new XElement(definition.XmlNamespace + "ItemGroup");
				foreach (var otherIncludeMatchingWildcard in otherIncludedFilesMatchingWildcard)
				{
					var removeOtherInclude = new XElement(definition.XmlNamespace + "Compile");
					removeOtherInclude.Add(new XAttribute("Remove", otherIncludeMatchingWildcard.EscapeMSBuild()));
					itemGroup.Add(removeOtherInclude);
				}

				definition.ItemGroups.Add(itemGroup);
			}

			var count = removeQueue.Count;

			if (count == 0)
			{
				return;
			}

			foreach (var x in removeQueue)
			{
				x.Remove();
			}

			logger.LogDebug("Removed {Count} include items thanks to Microsoft.NET.Sdk defaults", count);
		}

		private static bool KeepFileInclusion(XElement x, Project project, bool keepExplicitCompileItems)
		{
			var tagName = x.Name.LocalName;
			var include = x.Attribute("Include")?.Value;

			// Wildcards from Microsoft.NET.Sdk.DefaultItems.props
			switch (tagName)
			{
				case "Import"
					when include != null:
					return true;
				case "Compile"
					when keepExplicitCompileItems:
					return true;
				case "Compile":
				case "EmbeddedResource"
					when include != null && include.EndsWith(".resx", StringComparison.OrdinalIgnoreCase):
					return !IsWildcardMatchedFile(project, x);
			}

			if (ItemsToProjectAlways.Contains(tagName))
			{
				return true;
			}

			// Visual Studio Test Projects
			if (tagName == "Service" && string.Equals(include,
					"{82a7f48d-3b50-4b1e-b82e-3ada8210c358}", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}

			if (!ItemsToProjectChecked.Contains(tagName))
			{
				return false;
			}

			if (include == null)
			{
				return true;
			}

			// Remove packages.config since those references were already added to the CSProj file.
			if (include.Equals("packages.config", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			// Nuspec is no longer required
			if (include.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			if (tagName == "None" && include.EndsWith(".config", StringComparison.OrdinalIgnoreCase))
			{
				// A plain config file is a None item by default; but one with CopyToOutputDirectory, Link, ... (#251)
				// carries information the SDK defaults do not provide, so it must survive.
				if (!HasMeaningfulMetadata(x))
				{
					return false;
				}

				// Inside the project folder the None glob already includes the file: only add the metadata to it
				if (!include.Contains("*") && IsInsideProjectFolder(project, include) && x.Elements().All(a => a.Name.LocalName != "Link"))
				{
					x.ReplaceAttributes(x.Attributes().Where(a => a.Name != "Include").Concat(new[] { new XAttribute("Update", include) }));
				}
			}

			return true;
		}

		/// <summary>True if the item has anything beyond the default <c>SubType=Designer</c> that VS writes for config files.</summary>
		private static bool HasMeaningfulMetadata(XElement item)
		{
			return item.Attributes().Any(a => a.Name != "Include")
				|| item.Elements().Any(e => !(e.Name.LocalName == "SubType"
					&& string.Equals(e.Value.Trim(), "Designer", StringComparison.OrdinalIgnoreCase)));
		}

		private static bool IsInsideProjectFolder(Project project, string include)
		{
			var projectFolder = project.ProjectFolder.FullName.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
			return Path.GetFullPath(Path.Combine(projectFolder, include.UnescapeMSBuild())).StartsWith(projectFolder, StringComparison.OrdinalIgnoreCase);
		}

		private static bool IsWildcardMatchedFile(
			Project project,
			XElement compiledFile)
		{
			var filePath = compiledFile.Attribute("Include")?.Value;
			if (filePath == null)
			{
				return false;
			}

			if (filePath.Contains("*"))
			{
				return false;
			}

			var compiledFileAttributes = compiledFile.Attributes().Where(a => a.Name != "Include").ToList();

			// keep Link as an Include
			var linkElement = compiledFile.Elements().FirstOrDefault(a => a.Name.LocalName == "Link");
			if (linkElement != null)
			{
				compiledFileAttributes.Add(new XAttribute("Include", filePath));
				compiledFileAttributes.Add(new XAttribute("Link", linkElement.Value));
				linkElement.Remove();

				compiledFile.ReplaceAttributes(compiledFileAttributes);
			}

			var projectFolder = project.ProjectFolder.FullName;

			if (!Path.GetFullPath(Path.Combine(projectFolder, filePath)).StartsWith(projectFolder))
			{
				return false;
			}

			if (linkElement == null)
			{
				compiledFileAttributes.Add(new XAttribute("Update", filePath));
				compiledFile.ReplaceAttributes(compiledFileAttributes);
			}

			if (compiledFile.Attributes().Count() != 1)
			{
				return false;
			}

			if (compiledFile.Elements().Count() != 0)
			{
				switch (compiledFile.Name.LocalName)
				{
					case "Compile":
						return CompileChildrenVerification(compiledFile);
					case "EmbeddedResource":
						return EmbeddedResourceChildrenVerification(compiledFile);
				}
			}

			return true;
		}

		private static bool CompileChildrenVerification(XElement item)
		{
			// retain only if it is not <SubType>Code</SubType>
			if (!Extensions.ValidateChildren(item.Elements(), "SubType"))
			{
				return false;
			}

			var subType = item.Element(item.Name.Namespace + "SubType")?.Value;
			return subType == "Code";
		}

		private static bool EmbeddedResourceChildrenVerification(XElement item)
		{
			// The SDK adds no custom tool to .resx files, so Generator (ResXFileCodeGenerator,
			// PublicResXFileCodeGenerator, ...) and LastGenOutput are never defaults: any metadata must survive (#313).
			return !item.Elements().Any();
		}
	}
}
