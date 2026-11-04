using System;
using Microsoft.DotNet.Cli.CommandLine;
using Project2015To2017.Analysis;
using Project2015To2017.Caching;
using Project2015To2017.Migrate2017;
using Project2015To2017.Migrate2017.Tool;
using Project2015To2017.Migrate2019.Library;
using Project2015To2017.Transforms;
using Serilog;
using Serilog.Events;
using static Microsoft.DotNet.Cli.CommandLine.Accept;
using static Microsoft.DotNet.Cli.CommandLine.Create;

namespace Project2015To2017.Migrate2019.Tool
{
	public static class Program
	{
		public static int Main(string[] args)
		{
			ProgramBase.CreateLogger();

			try
			{
				var result = Instance.Parse(args);
				return ProcessArgs(result);
			}
			catch (HelpException e)
			{
				Log.Information(e.Message);
				return 0;
			}
			catch (Exception e)
			{
				if (Log.IsEnabled(LogEventLevel.Debug))
					Log.Fatal(e, "Fatal exception occurred");
				else
					Log.Fatal(e.Message);
				if (e is CommandParsingException commandParsingException)
				{
					Log.Information(commandParsingException.HelpText);
				}

				return 1;
			}
			finally
			{
				Log.CloseAndFlush();
			}
		}

		private static int ProcessArgs(ParseResult result)
		{
			result.ShowHelpOrErrorIfAppropriate();

			var command = result.AppliedCommand();
			var globalOptions = result["dotnet-migrate-standard"];
			ProgramBase.ApplyVerbosity(result, globalOptions);

			Log.Verbose(result.Diagram());

			var items = command.Value<string[]>();

			var conversionOptions = new ConversionOptions
			{
				ProjectCache = new DefaultProjectCache(),
				ForceOnUnsupportedProjects = command.ValueOrDefault<bool>("force"),
				KeepAssemblyInfo = command.ValueOrDefault<bool>("keep-assembly-info")
			};

			switch (command.Name)
			{
				case "wizard":
				case "evaluate":
				case "migrate":
					var frameworks = command.ValueOrDefault<string[]>("target-frameworks");
					if (frameworks != null)
						conversionOptions.TargetFrameworks = frameworks;
					break;
			}

			var logic = new CommandLogic();
			switch (command.Name)
			{
				case "wizard":
					var diagnostics = new DiagnosticSet(Vs16DiagnosticSet.All);
					diagnostics.ExceptWith(DiagnosticSet.All);
					var sets = new WizardTransformationSets
					{
						MigrateSet = new ChainTransformationSet(
							new BasicSimplifyTransformationSet(Vs16TransformationSet.TargetVisualStudioVersion),
							Vs16TransformationSet.TrueInstance),
						ModernCleanUpSet = new BasicSimplifyTransformationSet(
							Vs16TransformationSet.TargetVisualStudioVersion),
						ModernizeSet = new ChainTransformationSet(
							new BasicSimplifyTransformationSet(Vs16TransformationSet.TargetVisualStudioVersion),
							Vs15ModernizationTransformationSet.TrueInstance,
							Vs16ModernizationTransformationSet.TrueInstance),
						Diagnostics = diagnostics
					};

					logic.ExecuteWizard(items, conversionOptions, sets);
					break;
				case "evaluate":
					logic.ExecuteEvaluate(items, conversionOptions, Vs16TransformationSet.Instance, new AnalysisOptions(Vs16DiagnosticSet.All));
					break;
				case "analyze":
					logic.ExecuteAnalyze(items, conversionOptions, new AnalysisOptions(Vs16DiagnosticSet.All));
					break;
				case "modernize":
					logic.ExecuteModernize(items, command.ValueOrDefault<bool>("no-backup"), conversionOptions,
						new ChainTransformationSet(
							new BasicSimplifyTransformationSet(Vs16TransformationSet.TargetVisualStudioVersion),
							Vs15ModernizationTransformationSet.TrueInstance,
							Vs16ModernizationTransformationSet.TrueInstance),
						new AnalysisOptions(Vs16DiagnosticSet.All));
					break;
				case "packages-only":
					logic.ExecutePackagesOnly(items, command.ValueOrDefault<bool>("no-backup"));
					break;
				case "migrate":
					conversionOptions.AppendTargetFrameworkToOutputPath = !command.ValueOrDefault<bool>("old-output-path");
					conversionOptions.RemovePackageDllReferences = command.ValueOrDefault<bool>("remove-package-dll-references");
					conversionOptions.KeepExplicitCompileItems = command.ValueOrDefault<bool>("keep-compile-items");

					conversionOptions.SkipSdkProjects = command.ValueOrDefault<bool>("skip-sdk-projects");
					var ignoredAttributes = command.ValueOrDefault<string[]>("ignore-assembly-attribute");
					if (ignoredAttributes != null)
						conversionOptions.IgnoredAssemblyAttributes = ignoredAttributes;

					var forceTransformations = command.ValueOrDefault<string[]>("force-transformations");
					if (forceTransformations != null)
						conversionOptions.ForceDefaultTransforms = forceTransformations;

					logic.ExecuteMigrate(items, command.ValueOrDefault<bool>("no-backup"), conversionOptions, Vs16TransformationSet.Instance);
					break;
			}

			return result.Execute().Code;
		}

		private static Command RootCommand() =>
			Command("dotnet-migrate-standard",
				".NET Project Migration Tool",
				NoArguments(),
				ProgramBase.Wizard(),
				ProgramBase.Evaluate(),
				ProgramBase.Migrate(),
				ProgramBase.Modernize(),
				ProgramBase.PackagesOnly(),
				ProgramBase.Analyze(),
				ProgramBase.HelpOption(),
				ProgramBase.VerbosityOption());

		private static readonly Parser Instance = new Parser(options: RootCommand());
	}
}