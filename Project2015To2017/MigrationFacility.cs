using System;
using Microsoft.Extensions.Logging;
using Project2015To2017.Analysis;
using Project2015To2017.Definition;
using Project2015To2017.Migrate2017;
using Project2015To2017.Reading;
using Project2015To2017.Transforms;
using Project2015To2017.Writing;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;

namespace Project2015To2017
{
	public class MigrationFacility
	{
		// ReSharper disable MemberCanBePrivate.Global
		/// <summary>
		/// Supported files to be considered for migration/analysis
		/// </summary>
		public ImmutableArray<(string path, string extension)> Files;
		/// <summary>
		/// Supported project/solution file extensions
		/// </summary>
		public ImmutableArray<string> Extensions;
		/// <summary>
		/// The ordered list of processors applied to each supported file until one returns true
		/// </summary>
		public readonly List<PatternProcessor> Processors;
		// ReSharper restore MemberCanBePrivate.Global

		public readonly ILogger Logger;

		private readonly PatternProcessor fileProcessor = (converter, pattern, callback, _) =>
		{
			if (!File.Exists(pattern)) return false;

			var file = new FileInfo(pattern);
			var extension = file.Extension.ToLowerInvariant();
			callback(file, extension);
			return true;
		};

		private readonly PatternProcessor directoryProcessor = (converter, pattern, callback, self) =>
		{
			if (!Directory.Exists(pattern)) return false;

			var dir = new DirectoryInfo(pattern);
			var cwdFiles = dir.GetFiles()
				.Where(x => self.Extensions.Contains(x.Extension.ToLowerInvariant()))
				.ToImmutableArray();
			if (cwdFiles.Length == 1)
			{
				var file = cwdFiles[0];
				var extension = file.Extension.ToLowerInvariant();
				callback(file, extension);
			}
			else
			{
				self.Logger.LogWarning(
					"Directory {Directory} contains {Count} matching files, specify which project or solution file to use.",
					dir, cwdFiles.Length);
				if (cwdFiles.Length <= 4)
				{
					foreach (var cwdFile in cwdFiles)
					{
						self.Logger.LogInformation(
							"File: {File}",
							cwdFile.FullName);
					}
				}
			}
			return true;
		};

		public MigrationFacility(ILogger logger, params PatternProcessor[] additionalProcessors)
		{
			Logger = logger;
			Extensions = ProjectConverter.ProjectFileMappings.Keys.Concat(new[] { ".sln", ".slnx" }).ToImmutableArray();
			Processors = new List<PatternProcessor>(2 + additionalProcessors.Length)
			{
				fileProcessor, directoryProcessor
			};
			Processors.AddRange(additionalProcessors);
		}

		public void DoProcessableFileSearch(bool force = false)
		{
			if (Files != null && Files.Length > 0 && !force)
			{
				Logger.LogTrace("Glob file list reevaluation skipped");
				return;
			}

			Logger.LogTrace("Glob file list reevaluation started");
			Files = Directory.EnumerateFiles(Directory.GetCurrentDirectory(), "*.*", SearchOption.AllDirectories)
				.Select(x => (path: x, extension: Path.GetExtension(x)?.ToLowerInvariant()))
				.Where(x => !string.IsNullOrEmpty(x.extension))
				.Where(x => Extensions.Contains(x.extension))
				.ToImmutableArray();
			Logger.LogTrace("Glob file list reevaluation finished: {Count} items", Files.Length);
		}

		public void DoAnalysis(IEnumerable<Project> projects, AnalysisOptions options = null)
		{
			Logger.LogTrace("Starting analysis...");
			var analyzer = new Analyzer<LoggerReporter, LoggerReporterOptions>(new LoggerReporter(Logger), options);

			foreach (var project in projects)
			{
				try
				{
					analyzer.Analyze(project);
				}
				catch (Exception e)
				{
					Logger.LogError(e, "Project {Item} analysis has thrown an exception, skipping...",
						project.ProjectName);
				}
			}
		}

		public (IReadOnlyCollection<Project> projects, IReadOnlyCollection<Solution> solutions) ParseProjects(
			IEnumerable<string> items,
			ITransformationSet transformationSet,
			ConversionOptions conversionOptions)
		{
			var converter = new ProjectConverter(Logger, transformationSet, conversionOptions);
			var convertedProjects = new List<Project>();
			var convertedSolutions = new List<Solution>();

			foreach (var pattern in items)
			{
				foreach (var patternProcessor in Processors)
				{
					if (patternProcessor?.Invoke(converter, pattern, ProcessSingleItem, this) ?? false)
						break;
				}
			}

			return (convertedProjects.Distinct(Project.ProjectNameFilePathComparer).ToArray(), convertedSolutions.Distinct(Solution.FilePathComparer).ToArray());

			void ProcessSingleItem(FileInfo file, string extension)
			{
				Logger.LogTrace("Processing {Item}", file);
				try
				{
					switch (extension)
					{
						case ".sln":
						{
							var solution = SolutionReader.Instance.Read(file, Logger);
							convertedSolutions.Add(solution);
							convertedProjects.AddRange(converter.ProcessSolutionFile(solution).Where(x => x != null));
							break;
						}
						case ".slnx":
						{
							var solution = SolutionReader.Instance.Read(file, Logger);
							convertedSolutions.Add(solution);
							convertedProjects.AddRange(converter.ProcessSolutionFile(solution).Where(x => x != null));
							break;
						}
						default:
							{
								var converted = converter.ProcessProjectFile(file, null);
								if (converted != null)
								{
									convertedProjects.Add(converted);
								}

								break;
							}
					}
				}
				catch (Exception e)
				{
					Logger.LogError(e, "Project {Item} parsing has thrown an exception, skipping...", file);
				}
			}
		}

		public void ExecuteEvaluate(
			IReadOnlyCollection<string> items,
			ConversionOptions conversionOptions = null,
			ITransformationSet transformationSet = null,
			AnalysisOptions analysisOptions = null)
		{
			if (transformationSet != null && analysisOptions == null)
			{
				Logger.LogWarning("You should pass AnalysisOptions if you pass ITransformationSet, falling back to using default diagnostic set");
			}

			if (transformationSet == null && analysisOptions == null)
			{
				Logger.LogDebug("Legacy signature usage, please specify all options instead");
				analysisOptions = new AnalysisOptions(Vs15DiagnosticSet.All);
			}

			if (transformationSet == null)
			{
				Logger.LogDebug("Using default VS2015 migration transformation set, please specify the one you need instead");
				transformationSet = Vs15TransformationSet.Instance;
			}

			conversionOptions = conversionOptions ?? new ConversionOptions();
			analysisOptions = analysisOptions ?? new AnalysisOptions();

			var (projects, solutions) = ParseProjects(items, transformationSet, conversionOptions);

			if (projects.Count == 0)
			{
				return;
			}

			var alreadyConverted = projects.Where(x => x.IsModernProject).ToImmutableArray();

			DoAnalysis(projects, analysisOptions);

			Logger.LogInformation("List of modern CPS projects:");
			foreach (var projectPath in alreadyConverted.Select(x => x.FilePath))
			{
				Logger.LogInformation("Project {ProjectPath} is already CPS-based", projectPath);
			}

			var projectPaths = solutions.SelectMany(x => x.UnsupportedProjectPaths).ToImmutableArray();
			if (projectPaths.Length <= 0) return;

			Logger.LogInformation("List of unsupported solution projects:");
			foreach (var projectPath in projectPaths)
			{
				Logger.LogWarning("Project {ProjectPath} not supported", projectPath);
			}
		}

		[Obsolete]
		public void ExecuteMigrate(
				IReadOnlyCollection<string> items,
				ConversionOptions conversionOptions,
				ProjectWriteOptions writeOptions)
		{
			ExecuteMigrate(items, Vs15TransformationSet.Instance, conversionOptions, writeOptions);
		}

		public void ExecuteMigrate(
			IReadOnlyCollection<string> items,
			ITransformationSet transformations,
			ConversionOptions conversionOptions = null,
			ProjectWriteOptions writeOptions = null,
			AnalysisOptions analysisOptions = null)
		{
			conversionOptions = conversionOptions ?? new ConversionOptions();
			writeOptions = writeOptions ?? new ProjectWriteOptions();

			var (projects, _) = ParseProjects(items, transformations, conversionOptions);

			if (projects.Count == 0)
			{
				return;
			}

			var writer = new ProjectWriter(Logger, writeOptions);
			foreach (var project in projects)
			{
				writer.TryWrite(project);
			}

			conversionOptions.ProjectCache?.Purge();

			(projects, _) = ParseProjects(items, BasicReadTransformationSet.Instance, conversionOptions);

			DoAnalysis(projects, analysisOptions);
		}

		/// <summary>
		/// Modernization (#189): applies <paramref name="transformations"/> (typically a modernization set such as
		/// <c>Vs15ModernizationTransformationSet</c>) to the projects that are already SDK-style and writes them.
		/// Legacy projects are skipped with a warning, they must be migrated first.
		/// </summary>
		public void ExecuteModernize(
			IReadOnlyCollection<string> items,
			ITransformationSet transformations,
			ConversionOptions conversionOptions = null,
			ProjectWriteOptions writeOptions = null,
			AnalysisOptions analysisOptions = null)
		{
			conversionOptions = conversionOptions ?? new ConversionOptions();
			writeOptions = writeOptions ?? new ProjectWriteOptions();

			var (projects, _) = ParseProjects(items, BasicReadTransformationSet.Instance, conversionOptions);

			if (projects.Count == 0)
			{
				return;
			}

			var ordered = transformations.CollectAndOrderTransformations(Logger, conversionOptions);
			var writer = new ProjectWriter(Logger, writeOptions);
			foreach (var project in projects)
			{
				var projectName = Path.GetFileNameWithoutExtension(project.FilePath.Name);
				if (!project.IsModernProject)
				{
					Logger.LogWarning("Project {ProjectName} is not SDK-style, skipping it: migrate it first", projectName);
					continue;
				}

				Logger.LogInformation("Modernizing {ProjectName}...", projectName);
				foreach (var transformation in ordered.WhereSuitable(project, conversionOptions))
				{
					try
					{
						transformation.Transform(project);
					}
					catch (Exception e)
					{
						Logger.LogError(e, "Transformation {Item} has thrown an exception, skipping...",
							transformation.GetType().Name);
					}
				}

				if (writer.TryWrite(project))
				{
					Logger.LogInformation("Project {ProjectName} has been modernized", projectName);
				}
			}

			conversionOptions.ProjectCache?.Purge();

			(projects, _) = ParseProjects(items, BasicReadTransformationSet.Instance, conversionOptions);

			DoAnalysis(projects, analysisOptions);
		}

		/// <summary>
		/// PackageReference-only migration (#284): moves packages.config to <c>PackageReference</c> items while keeping
		/// the legacy project format (no SDK conversion, see <see cref="PackagesOnlyMigrator"/>). <paramref name="items"/>
		/// are project, solution (.sln/.slnx), directory or glob patterns as for the other commands. SDK-style projects,
		/// projects without packages.config and unsupported files are skipped with a message naming the project.
		/// </summary>
		/// <returns>The number of project files rewritten.</returns>
		public int ExecutePackagesOnly(
			IReadOnlyCollection<string> items,
			ProjectWriteOptions writeOptions = null)
		{
			var converter = new ProjectConverter(Logger, BasicReadTransformationSet.Instance);
			var files = new List<FileInfo>();

			foreach (var pattern in items)
			{
				foreach (var patternProcessor in Processors)
				{
					if (patternProcessor?.Invoke(converter, pattern, CollectFile, this) ?? false)
						break;
				}
			}

			var migrator = new PackagesOnlyMigrator(Logger, writeOptions);
			var migrated = 0;
			foreach (var file in files.Distinct(FileInfoPathComparer.Instance))
			{
				if (migrator.TryMigrate(file))
				{
					migrated++;
				}
			}

			return migrated;

			void CollectFile(FileInfo file, string extension)
			{
				try
				{
					if (extension == ".sln" || extension == ".slnx")
					{
						var solution = SolutionReader.Instance.Read(file, Logger);
						foreach (var projectReference in solution.ProjectPaths ?? Array.Empty<ProjectReference>())
						{
							if (projectReference.ProjectFile != null &&
							    ProjectConverter.ProjectFileMappings.ContainsKey(projectReference.ProjectFile.Extension.ToLowerInvariant()))
							{
								files.Add(projectReference.ProjectFile);
							}
						}
					}
					else if (ProjectConverter.ProjectFileMappings.ContainsKey(extension))
					{
						files.Add(file);
					}
				}
				catch (Exception e)
				{
					Logger.LogError(e, "Item {Item} parsing has thrown an exception, skipping...", file);
				}
			}
		}

		private sealed class FileInfoPathComparer : IEqualityComparer<FileInfo>
		{
			public static readonly FileInfoPathComparer Instance = new FileInfoPathComparer();

			public bool Equals(FileInfo x, FileInfo y) =>
				string.Equals(x?.FullName, y?.FullName, StringComparison.OrdinalIgnoreCase);

			public int GetHashCode(FileInfo obj) =>
				StringComparer.OrdinalIgnoreCase.GetHashCode(obj.FullName);
		}

		public void ExecuteAnalyze(
			IReadOnlyCollection<string> items,
			ConversionOptions conversionOptions,
			AnalysisOptions analysisOptions = null)
		{
			var (projects, _) = ParseProjects(items, BasicReadTransformationSet.Instance, conversionOptions);

			if (projects.Count == 0)
			{
				return;
			}

			DoAnalysis(projects, analysisOptions);
		}
	}
}