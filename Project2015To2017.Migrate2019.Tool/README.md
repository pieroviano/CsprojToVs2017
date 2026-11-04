# Net4x.Project2015To2017.Migrate2019.Tool

.NET global tool that converts legacy (VS2015-era) MSBuild project files to the modern SDK-style
format used by Visual Studio 2019 and later. Part of
[CsprojToVs2017](https://github.com/hvanbakel/CsprojToVs2017).

## Installation

```
dotnet tool install --global Net4x.Project2015To2017.Migrate2019.Tool
```

Requires the .NET 8 runtime. The tool is invoked as `dotnet migrate-standard`.

To migrate to VS2017 conventions instead, install `Net4x.Project2015To2017.Migrate2017.Tool`, which
provides `dotnet migrate-2017` with a few small behavioural differences for older Visual Studio
versions.

## Quick start

```
dotnet migrate-standard wizard "D:\Path\To\My\TestProject.csproj"
dotnet migrate-standard wizard "D:\Path\To\My\TestProject.sln"
dotnet migrate-standard wizard .\MyProjectDirectory
dotnet migrate-standard wizard **\*
```

The wizard is interactive and walks you through the conversion, offering to create backups before
every critical stage.

Paths are optional. With no arguments the tool searches the current directory; if there is exactly
one convertible project or solution it uses it, otherwise it tells you why it cannot decide safely.

## What it fixes

[VS2017 and later handle several things differently](http://www.natemcmaster.com/blog/2017/03/09/vs2015-to-vs2017-upgrade/).
The tool:

1. Replaces per-file `Compile` entries with wildcard includes
2. Rewrites project references in the succinct modern form
3. Converts `packages.config` to `PackageReference`
4. Folds `AssemblyInfo.cs` attributes into the project file
5. Moves the NuGet package definition into the project file
6. Selects the right project SDK — `Microsoft.NET.Sdk.WindowsDesktop` for WPF/WinForms,
   `MSBuild.Sdk.Extras` for Xamarin and UAP

## Commands

| Command | Description |
|---------|-------------|
| `wizard` | Interactive conversion wizard (recommended — it runs the others in the right order) |
| `migrate` | Non-interactive migration, for scripts and advanced users |
| `modernize` | Non-interactive opt-in clean-ups of projects that are already SDK-style (`portable` debug type, default output path, COM defaults, `SolutionDir`, PCL profiles to .NET Standard, system assemblies to NuGet packages, assembly `Guid` when COM-invisible). Legacy projects are skipped: migrate them first. Honours `-n\|--no-backup`; may change behaviour, review the diff |
| `evaluate` | Report what migration would do, without changing anything |
| `analyze` | Run diagnostics against the project files, no conversion |

## Options

| Option | Applies to | Description |
|--------|-----------|-------------|
| `-t\|--target-frameworks <frameworks>` | `migrate`, `evaluate`, `wizard` | Override the target frameworks in the output project file. The wizard also asks for them interactively (blank keeps the option value or each project's own); they apply to the migration step only, not to modernization or clean-up of SDK-style projects, and when given the wizard no longer asks about projects whose framework cannot be determined |
| `-ft\|--force-transformations <names>` | `migrate` | Force specific transformations to run regardless of project conversion state |
| `-f\|--force` | `migrate`, `evaluate`, `wizard` | Convert project types otherwise considered unsupported (e.g. Entity Framework, ASP.NET) |
| `-a\|--keep-assembly-info` | `migrate`, `evaluate`, `wizard` | Keep `AssemblyInfo.cs` instead of folding attributes into the project file |
| `-o\|--old-output-path` | `migrate` | Do not append the target framework to the output path |
| `-kc|--keep-compile-items` | `migrate` | Opt-in: keep every explicit `Compile` item as written and set `EnableDefaultCompileItems=false` instead of relying on the SDK compile globs |
| `-ss\|--skip-sdk-projects` | `migrate` | Opt-in: skip projects that are already SDK-style (logged as information naming the project); by default they are processed again (clean-up, simplification) |
| `-ia\|--ignore-assembly-attribute <names>` | `migrate` | Opt-in: drop an assembly attribute (e.g. `AssemblyTitle`; with or without `Attribute`, case-insensitive) instead of moving it to the project file; not written anywhere, so the SDK default applies when `GenerateAssemblyInfo` is on (e.g. `AssemblyTitle` defaults to the project name). Unknown names warn. Ignored with `-a` |
| `-rp\|--remove-package-dll-references` | `migrate` | Opt-in: remove `Reference` items hinting into `packages/<Id>.<Version>/` of a package the project references, even outside the configured packages folder |
| `-n\|--no-backup` | `migrate`, `modernize` | Skip creating the `Backup` directory (useful when the solution is under source control) |
| `-v\|--verbosity <LEVEL>` | all | `q[uiet]`, `m[inimal]`, `n[ormal]`, `d[etailed]`, `diag[nostic]` |
| `-h\|--help` | all | Show help for the command |

Not every option applies to every command — check `dotnet migrate-standard <command> --help`.

Repeat an option to pass multiple values:

```
dotnet migrate-standard migrate -t net40 -t net45
```

## Migrating from your own code

For programmatic control, use `Net4x.Project2015To2017.Migrate2019.Library` and
`Net4x.Project2015To2017.Base` directly rather than shelling out to this tool.

## Related packages

* `Net4x.Project2015To2017.Migrate2017.Tool` — `dotnet migrate-2017`, the VS2017 equivalent
* `Net4x.Project2015To2017.Migrate2019.Library` — the VS2019 transformation and diagnostic sets
* `Net4x.Project2015To2017.Base` — `MigrationFacility`, the high-level orchestration entry point
* `Net4x.Project2015To2017.Core` — project model, readers, writer, transformation and analysis engine
* `Net4x.Project2015To2017.Mcp.Server` — the same operations exposed to AI agents over MCP

## License

MIT. Copyright Hans van Bakel. See [LICENSE](https://github.com/hvanbakel/CsprojToVs2017/blob/master/LICENSE).
