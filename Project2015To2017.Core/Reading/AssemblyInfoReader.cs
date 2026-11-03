using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;

namespace Project2015To2017.Reading
{
	public sealed class AssemblyInfoReader
	{
		private readonly ILogger logger;

		static AssemblyInfoReader() => EncodingSupport.EnsureRegistered();

		public AssemblyInfoReader(ILogger logger)
		{
			this.logger = logger;
		}

		public AssemblyAttributes Read(Project project)
		{
			var projectPath = project.ProjectFolder.FullName;

			var (compileItems, wildcardCompileItems) = project.ItemGroups
				.SelectMany(x => x.Descendants(project.XmlNamespace + "Compile"))
				.Attributes("Include")
				.Select(x => x.Value.ToString().UnescapeMSBuild())
				.Split(x => !x.Contains("*"));

			var allFiles = compileItems
				.Select(x =>
					{
						var filePath = Path.IsPathRooted(x) ? x : Path.GetFullPath(Path.Combine(projectPath, x));
						return new FileInfo(Extensions.MaybeAdjustFilePath(filePath, projectPath));
					}
				);

			if (project.IsModernProject || wildcardCompileItems.Count > 0)
				allFiles = allFiles.Concat(project.FindAllWildcardFiles(project.CodeFileExtension));

			// A modern project (or one with wildcard Compile items) has both its explicit Compile
			// includes and a recursive on-disk scan folded into allFiles, so the same physical
			// AssemblyInfo file can appear more than once. Deduplicate by absolute path (paths are
			// case-insensitive on Windows) to avoid a spurious "multiple files found" warning that
			// otherwise lists the same file twice.
			var assemblyInfoAllFiles = allFiles
				.Where(x => IsAssemblyInfoFile(x, project.CodeFileExtension))
				.GroupBy(x => x.FullName, StringComparer.OrdinalIgnoreCase)
				.Select(g => g.First())
				.ToList();

			if (assemblyInfoAllFiles.Count == 0)
			{
				// for modern projects an assembly info is not required.
				if (!project.IsModernProject)
				{
					this.logger.LogWarning("Project {Project}: could not read assembly information, no such file found", project.GetDisplayName());
				}

				return null;
			}

			var rootDirectory = project.TryFindBestRootDirectory();
			var (assemblyInfoFiles, assemblyInfoMissingFiles) = assemblyInfoAllFiles.Split(x => x.Exists);

			foreach (var assemblyInfoMissingFile in assemblyInfoMissingFiles)
			{
				this.logger.LogWarning(
					"Project {Project}: assembly information file '{File}' not found",
					project.GetDisplayName(),
					rootDirectory.GetRelativePathTo(assemblyInfoMissingFile));

				if (assemblyInfoAllFiles.Count == 1)
					return null;
			}

			if (assemblyInfoAllFiles.Count > 1)
			{
				// A project can legitimately have several (e.g. a linked, shared GlobalAssemblyInfo.cs next to its own
				// AssemblyInfo.cs). Their attributes can not be moved into this project's properties: the linked file is
				// shared with other projects and the SDK-generated attributes would duplicate the ones it declares.
				// So every file is left untouched (AssemblyAttributes stays null: none of them is rewritten or deleted)
				// and the transformation turns GenerateAssemblyInfo off.
				var fileList = string.Join(", ", assemblyInfoAllFiles.Select(x => rootDirectory.GetRelativePathTo(x)));
				var duplicates = FindAttributesDeclaredInSeveralFiles(assemblyInfoFiles);
				if (duplicates.Count > 0)
				{
					this.logger.LogWarning(
						"Project {Project}: multiple assembly information files found ({Files}); the attributes {Attributes} are declared in more than one of them. " +
						"The files are left unchanged and GenerateAssemblyInfo is disabled.",
						project.GetDisplayName(), fileList, string.Join(", ", duplicates));
				}
				else
				{
					this.logger.LogInformation(
						"Project {Project}: multiple assembly information files found ({Files}); the files are left unchanged and GenerateAssemblyInfo is disabled.",
						project.GetDisplayName(), fileList);
				}

				project.HasMultipleAssemblyInfoFiles = true;
				return null;
			}

			var assemblyInfoFile = assemblyInfoFiles[0];
			var assemblyInfoFileName = assemblyInfoFile.FullName;

			this.logger.LogDebug($"Reading assembly information from {assemblyInfoFileName}.");

			var text = File.ReadAllText(assemblyInfoFileName);

			var tree = CSharpSyntaxTree.ParseText(text);

			var root = (CompilationUnitSyntax)tree.GetRoot();

			var assemblyAttributes = new AssemblyAttributes
			{
				File = assemblyInfoFile,
				FileContents = root
			};

			return assemblyAttributes;
		}

		/// <summary>
		/// Names of the assembly-level attributes (without the "Attribute" suffix) declared in more than one of the files.
		/// </summary>
		private static IReadOnlyList<string> FindAttributesDeclaredInSeveralFiles(IEnumerable<FileInfo> files)
		{
			var perFile = new List<HashSet<string>>();
			foreach (var file in files)
			{
				try
				{
					var root = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(File.ReadAllText(file.FullName)).GetRoot();
					perFile.Add(new HashSet<string>(
						root.AttributeLists.SelectMany(x => x.Attributes).Select(x => NormalizeAttributeName(x.Name.ToString())),
						StringComparer.Ordinal));
				}
				catch (IOException)
				{
					// unreadable file: nothing to compare
				}
			}

			return perFile
				.SelectMany(x => x)
				.GroupBy(x => x)
				.Where(x => x.Count() > 1)
				.Select(x => x.Key)
				.OrderBy(x => x, StringComparer.Ordinal)
				.ToList();
		}

		private static string NormalizeAttributeName(string name)
		{
			var lastDot = name.LastIndexOf('.');
			if (lastDot >= 0)
				name = name.Substring(lastDot + 1);
			return name.EndsWith("Attribute", StringComparison.Ordinal) ? name.Substring(0, name.Length - "Attribute".Length) : name;
		}

		private static bool IsAssemblyInfoFile(FileInfo x, string extension)
		{
			var nameLower = x.Name.ToLower();
			if (nameLower == "assemblyinfo." + extension)
				return true;
			return nameLower.EndsWith("." + extension) && nameLower.Contains("assemblyinfo");
		}
	}
}