using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Reading;
using Project2015To2017.Transforms;

namespace Project2015To2017.Writing
{
	/// <summary>
	/// Migrates <c>packages.config</c> to <c>PackageReference</c> items while keeping the legacy (non SDK-style)
	/// project format (#284). It edits the project <see cref="XDocument"/> directly instead of going through the
	/// transformation pipeline and <see cref="ProjectWriter"/>, which always produce SDK-style output.
	/// <para>
	/// For a legacy project that has a <c>packages.config</c>: adds the <c>PackageReference</c> items (only the
	/// missing ones), removes the <c>Reference</c>/<c>Analyzer</c> items and <c>Import</c> elements pointing into the
	/// package folders, the matching <c>Error</c> lines of <c>EnsureNuGetPackageBuildImports</c> (and the target when
	/// nothing else is left), the <c>packages.config</c> item, and finally deletes <c>packages.config</c>.
	/// Everything else (<c>Sdk</c>, <c>ToolsVersion</c>, properties, <c>Compile</c> items, ...) is left untouched, as are
	/// the encoding and line endings of the file.
	/// </para>
	/// </summary>
	public sealed class PackagesOnlyMigrator
	{
		private const string EnsureImportsTarget = "EnsureNuGetPackageBuildImports";

		private readonly ILogger logger;
		private readonly ProjectWriteOptions options;

		static PackagesOnlyMigrator() => EncodingSupport.EnsureRegistered();

		public PackagesOnlyMigrator(ILogger logger = null, ProjectWriteOptions options = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
			this.options = options ?? new ProjectWriteOptions();
		}

		/// <summary>
		/// Migrates one project file. Returns true when the project file was rewritten, false when it was skipped
		/// (SDK-style, no packages.config, nothing to add or remove) or could not be written.
		/// </summary>
		public bool TryMigrate(FileInfo projectFile)
		{
			try
			{
				return Migrate(projectFile);
			}
			catch (Exception e)
			{
				logger.LogError(e, "Project {ProjectName} could not be migrated to PackageReference, skipping...", projectFile?.Name);
				return false;
			}
		}

		private bool Migrate(FileInfo projectFile)
		{
			var projectName = projectFile.Name;
			if (!projectFile.Exists)
			{
				logger.LogError("File {File} could not be found.", projectFile.FullName);
				return false;
			}

			var bytes = File.ReadAllBytes(projectFile.FullName);
			XDocument document;
			using (var stream = new MemoryStream(bytes))
			{
				document = XDocument.Load(stream, LoadOptions.PreserveWhitespace);
			}

			var root = document.Root;
			if (root == null || root.Name.LocalName != "Project")
			{
				logger.LogWarning("Project {ProjectName}: this is not a MSBuild (Visual Studio) project file, skipping it", projectName);
				return false;
			}

			if (root.Name.Namespace != Project.XmlLegacyNamespace)
			{
				logger.LogInformation("Project {ProjectName} is SDK-style, skipping it: it has no legacy format to keep and uses PackageReference already", projectName);
				return false;
			}

			var packagesConfig = new FileInfo(Path.Combine(projectFile.DirectoryName, "packages.config"));
			if (!packagesConfig.Exists)
			{
				logger.LogInformation("Project {ProjectName} has no packages.config, skipping it", projectName);
				return false;
			}

			var ns = root.Name.Namespace;
			var packages = new ProjectReader(logger).ExtractReferencesFromPackagesConfig(packagesConfig)
				.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
				.Select(x => x.First())
				.ToList();

			var versionless = packages.Where(x => string.IsNullOrWhiteSpace(x.Version)).ToList();
			foreach (var package in versionless)
			{
				logger.LogWarning("Project {ProjectName}: package {PackageId} has no version in packages.config, it is left as is", projectName, package.Id);
			}

			packages = packages.Except(versionless).ToList();

			var existing = new HashSet<string>(
				root.Elements(ns + "ItemGroup").Elements(ns + "PackageReference")
					.Select(x => x.Attribute("Include")?.Value)
					.Where(x => !string.IsNullOrEmpty(x)),
				StringComparer.OrdinalIgnoreCase);

			if (existing.Count > 0)
			{
				logger.LogInformation("Project {ProjectName} already has {Count} PackageReference item(s), adding only the missing ones", projectName, existing.Count);
			}

			var ids = packages.Select(x => x.Id).ToArray();
			var toAdd = packages.Where(x => !existing.Contains(x.Id)).ToList();
			var changed = false;

			if (toAdd.Count > 0)
			{
				AddPackageReferences(root, ns, toAdd);
				changed = true;
			}

			foreach (var package in packages.Where(x => existing.Contains(x.Id)))
			{
				logger.LogInformation("Project {ProjectName}: PackageReference to {PackageId} exists already, not adding it again", projectName, package.Id);
			}

			changed |= RemoveItems(root, ns, "Reference", e => e.Element(ns + "HintPath")?.Value, ids, projectName);
			changed |= RemoveItems(root, ns, "Analyzer", e => e.Attribute("Include")?.Value, ids, projectName);
			changed |= RemoveImports(root, ns, ids, projectName);
			changed |= CleanEnsureImportsTarget(root, ns, ids, projectName);
			changed |= RemovePackagesConfigItems(root, ns, projectName);

			if (!changed)
			{
				logger.LogInformation("Project {ProjectName} has nothing to migrate", projectName);
				return false;
			}

			if (options.MakeBackups && !DoBackups(projectFile, packagesConfig))
			{
				logger.LogError("Couldn't do backup, so not applying any changes (project {Project})", projectName);
				return false;
			}

			options.CheckoutOperation(projectFile);
			if (projectFile.IsReadOnly)
			{
				logger.LogWarning("Project '{ProjectName}': {File} is readonly, please make the file writable first (checkout from source control?).", projectName, projectFile);
				return false;
			}

			Save(projectFile, bytes, document);
			options.DeleteFileOperation(packagesConfig);
			logger.LogInformation("Project {ProjectName}: {Count} package(s) migrated from packages.config to PackageReference, packages.config removed", projectName, toAdd.Count);
			return true;
		}

		private static void AddPackageReferences(XElement root, XNamespace ns, IReadOnlyCollection<PackageReference> toAdd)
		{
			var itemGroup = new XElement(ns + "ItemGroup");
			var indent = DetectIndent(root);
			// The parser normalizes line breaks to \n; the original ones are restored on save
			var newLine = "\n";

			foreach (var package in toAdd)
			{
				var reference = new XElement(ns + "PackageReference",
					new XAttribute("Include", package.Id),
					new XAttribute("Version", package.Version));

				if (package.IsDevelopmentDependency)
				{
					reference.Add(newLine + indent + indent + indent, new XElement(ns + "PrivateAssets", "all"), newLine + indent + indent);
				}

				itemGroup.Add(new XText(newLine + indent + indent), reference);
			}

			itemGroup.Add(new XText(newLine + indent));

			// Right after the last ItemGroup (or before the first Import/Target when there is none): that is where VS puts them.
			var anchor = root.Elements(ns + "ItemGroup").LastOrDefault();
			if (anchor != null)
			{
				anchor.AddAfterSelf(new XText(newLine + indent), itemGroup);
			}
			else
			{
				var before = root.Elements().FirstOrDefault(x => x.Name == ns + "Import" || x.Name == ns + "Target");
				if (before != null)
				{
					before.AddBeforeSelf(itemGroup, new XText(newLine + indent));
				}
				else
				{
					root.Add(new XText(indent), itemGroup, new XText(newLine));
				}
			}
		}

		private bool RemoveItems(XElement root, XNamespace ns, string itemName, Func<XElement, string> pathOf,
			string[] packageIds, string projectName)
		{
			var removed = false;
			foreach (var element in root.Elements(ns + "ItemGroup").Elements(ns + itemName).ToList())
			{
				var path = pathOf(element);
				if (!PackageFolderMatcher.PointsIntoPackageFolder(path, packageIds))
				{
					continue;
				}

				logger.LogInformation("Project {ProjectName}: removing {Item} {Include} (provided by a PackageReference)",
					projectName, itemName, element.Attribute("Include")?.Value);
				RemoveElement(element);
				removed = true;
			}

			return removed;
		}

		private bool RemoveImports(XElement root, XNamespace ns, string[] packageIds, string projectName)
		{
			var removed = false;
			var imports = root.Elements(ns + "Import")
				.Concat(root.Elements(ns + "ImportGroup").Elements(ns + "Import"))
				.ToList();
			foreach (var import in imports)
			{
				if (!PackageFolderMatcher.PointsIntoPackageFolder(import.Attribute("Project")?.Value, packageIds))
				{
					continue;
				}

				logger.LogInformation("Project {ProjectName}: removing Import {Import} (provided by a PackageReference)",
					projectName, import.Attribute("Project")?.Value);
				RemoveElement(import);
				removed = true;
			}

			return removed;
		}

		private bool CleanEnsureImportsTarget(XElement root, XNamespace ns, string[] packageIds, string projectName)
		{
			var removed = false;
			foreach (var target in root.Elements(ns + "Target")
				         .Where(x => string.Equals(x.Attribute("Name")?.Value, EnsureImportsTarget, StringComparison.OrdinalIgnoreCase))
				         .ToList())
			{
				foreach (var error in target.Elements(ns + "Error").ToList())
				{
					if (!PackageFolderMatcher.PointsIntoPackageFolder(error.Attribute("Condition")?.Value, packageIds) &&
					    !PackageFolderMatcher.PointsIntoPackageFolder(error.Attribute("Text")?.Value, packageIds))
					{
						continue;
					}

					RemoveElement(error);
					removed = true;
				}

				// Nothing but the (now useless) ErrorText property is left
				if (target.Elements().All(x => x.Name == ns + "PropertyGroup"))
				{
					logger.LogInformation("Project {ProjectName}: removing the empty target {Target}", projectName, EnsureImportsTarget);
					RemoveElement(target);
					removed = true;
				}
			}

			return removed;
		}

		private bool RemovePackagesConfigItems(XElement root, XNamespace ns, string projectName)
		{
			var removed = false;
			foreach (var item in root.Elements(ns + "ItemGroup").Elements()
				         .Where(x => (x.Name == ns + "None" || x.Name == ns + "Content") &&
				                     string.Equals(x.Attribute("Include")?.Value, "packages.config", StringComparison.OrdinalIgnoreCase))
				         .ToList())
			{
				logger.LogInformation("Project {ProjectName}: removing the packages.config item", projectName);
				RemoveElement(item);
				removed = true;
			}

			return removed;
		}

		/// <summary>
		/// Removes the element with the whitespace line that precedes it, and its ItemGroup / Target parent when that
		/// leaves it without any content.
		/// </summary>
		private static void RemoveElement(XElement element)
		{
			var parent = element.Parent;
			if (element.PreviousNode is XText text && string.IsNullOrWhiteSpace(text.Value))
			{
				text.Remove();
			}

			element.Remove();

			if (parent != null && parent.Parent != null && parent.Name.LocalName == "ItemGroup" &&
			    parent.Nodes().All(x => x is XText t && string.IsNullOrWhiteSpace(t.Value)))
			{
				RemoveElement(parent);
			}
		}

		private bool DoBackups(FileInfo projectFile, FileInfo packagesConfig)
		{
			var backupFolder = ProjectWriter.CreateBackupFolder(projectFile, logger);
			if (backupFolder == null)
			{
				return false;
			}

			logger.LogInformation("Backing up to {BackupFolder}", backupFolder.FullName);
			projectFile.CopyTo(Path.Combine(backupFolder.FullName, $"{projectFile.Name}.old"));
			packagesConfig.CopyTo(Path.Combine(backupFolder.FullName, $"{packagesConfig.Name}.old"));
			return true;
		}

		private static string DetectIndent(XElement root)
		{
			var firstGroup = root.Elements().FirstOrDefault();
			if (firstGroup?.PreviousNode is XText text)
			{
				var value = text.Value;
				var lastBreak = value.LastIndexOf('\n');
				var indent = value.Substring(lastBreak + 1);
				if (indent.Length > 0 && indent.All(c => c == ' ' || c == '\t'))
				{
					return indent;
				}
			}

			return "  ";
		}

		/// <summary>Writes the document back with the original encoding, BOM, XML declaration and line endings.</summary>
		private static void Save(FileInfo projectFile, byte[] originalBytes, XDocument document)
		{
			var encoding = DetectEncoding(originalBytes, document, out var hasBom);
			var originalText = encoding.GetString(originalBytes, hasBom ? encoding.GetPreamble().Length : 0,
				originalBytes.Length - (hasBom ? encoding.GetPreamble().Length : 0));
			var newLine = originalText.Contains("\r\n") ? "\r\n" : "\n";

			var settings = new XmlWriterSettings
			{
				Indent = false,
				OmitXmlDeclaration = document.Declaration == null,
				NewLineHandling = NewLineHandling.Replace,
				NewLineChars = newLine,
				Encoding = encoding
			};

			var builder = new StringBuilder();
			using (var stringWriter = new EncodedStringWriter(builder, encoding))
			{
				using (var xmlWriter = XmlWriter.Create(stringWriter, settings))
				{
					document.Save(xmlWriter);
				}
			}

			if (originalText.EndsWith("\n", StringComparison.Ordinal))
			{
				builder.Append(newLine);
			}

			var body = encoding.GetBytes(builder.ToString());
			var preamble = hasBom ? encoding.GetPreamble() : Array.Empty<byte>();
			var result = new byte[preamble.Length + body.Length];
			Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
			Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
			File.WriteAllBytes(projectFile.FullName, result);
		}

		private static Encoding DetectEncoding(byte[] bytes, XDocument document, out bool hasBom)
		{
			hasBom = true;
			if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
			{
				return new UTF8Encoding(true);
			}

			if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
			{
				return new UnicodeEncoding(false, true);
			}

			if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
			{
				return new UnicodeEncoding(true, true);
			}

			hasBom = false;
			var declared = document.Declaration?.Encoding;
			if (string.IsNullOrWhiteSpace(declared))
			{
				return new UTF8Encoding(false);
			}

			var encoding = Encoding.GetEncoding(declared);
			return encoding.CodePage == 65001 ? new UTF8Encoding(false) : encoding;
		}

		private sealed class EncodedStringWriter : StringWriter
		{
			public EncodedStringWriter(StringBuilder builder, Encoding encoding) : base(builder)
			{
				Encoding = encoding;
			}

			public override Encoding Encoding { get; }
		}
	}
}
