using Microsoft.DotNet.Cli.CommandLine;

namespace Project2015To2017.Migrate2017.Tool
{
	internal static partial class ProgramBase
	{
		internal static Command Evaluate() =>
			Create.Command("evaluate",
				"Examine the projects potential to be converted before actual migration",
				ItemsArgument,
				TargetFrameworksOption,
				HelpOption());

		internal static Command Migrate() =>
			Create.Command("migrate",
				"Migrate projects to modern Visual Studio CPS format (non-interactive)",
				ItemsArgument,
				Create.Option("-n|--no-backup",
					"Skip moving project.json, global.json, and *.xproj to a `Backup` directory after successful migration."),
				ForceOption,
				KeepAssemblyInfoOption,
				TargetFrameworksOption,
				Create.Option("-o|--old-output-path",
					"Preserve legacy behavior by not creating a subfolder with the target framework in the output path."),
				Create.Option("-kc|--keep-compile-items",
					"Keep every explicit Compile item as written and set EnableDefaultCompileItems=false instead of relying on the SDK compile globs. Opt-in."),
				Create.Option("-ss|--skip-sdk-projects",
					"Skip projects that are already SDK-style (logged as information) instead of processing them again. Opt-in."),
				Create.Option("-ia|--ignore-assembly-attribute",
					"Drop an assembly attribute (e.g. AssemblyTitle, with or without the Attribute suffix) instead of moving it to the project file; " +
					"the SDK default then applies when GenerateAssemblyInfo is on (e.g. AssemblyTitle defaults to the project name). " +
					"Specify multiple times for multiple attributes. Opt-in.",
					Accept.OneOrMoreArguments()
						.With("Assembly attribute names to drop", "names")),
				Create.Option("-rp|--remove-package-dll-references",
					"Remove assembly references whose HintPath is inside a packages/<Id>.<Version>/ folder when that package is referenced by the project, " +
					"even outside the configured NuGet packages folder. Opt-in: can break projects whose assembly the package does not provide."),
				Create.Option(
					"-ft|--force-transformations",
					"Force execution of transformations despite project conversion state by their specified names. " +
					"Specify multiple times for multiple enforced transformations.",
					Accept.OneOrMoreArguments()
						.With("Transformation names to enforce execution", "names")),
				HelpOption());

		internal static Command Modernize() =>
			Create.Command("modernize",
				"Apply opinionated, possibly behavior-changing clean-ups to projects that are already SDK-style (migrate legacy projects first)",
				ItemsArgument,
				Create.Option("-n|--no-backup",
					"Skip creating a `Backup` directory with the original files before modifying them."),
				HelpOption());

		internal static Command PackagesOnly() =>
			Create.Command("packages-only",
				"Move packages.config to PackageReference items while keeping the legacy project format (no SDK-style conversion); " +
				"SDK-style projects and projects without packages.config are skipped",
				ItemsArgument,
				Create.Option("-n|--no-backup",
					"Skip creating a `Backup` directory with the original project file and packages.config before modifying them."),
				HelpOption());

		internal static Command Analyze() =>
			Create.Command("analyze",
				"Do the analysis run and output diagnostics",
				ItemsArgument,
				HelpOption());

		internal static Command Wizard() =>
			Create.Command("wizard",
				"Launch interactive migration wizard (recommended)",
				ItemsArgument,
				ForceOption,
				KeepAssemblyInfoOption,
				TargetFrameworksOption,
				HelpOption());
	}
}