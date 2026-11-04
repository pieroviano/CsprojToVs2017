[![NuGet Version](https://img.shields.io/nuget/v/Net4x.Project2015To2017.Base.svg?label=Nupkg%20Version)](https://www.nuget.org/packages/Net4x.Project2015To2017.Base)
[![NuGet Downloads](https://img.shields.io/nuget/dt/Net4x.Project2015To2017.Base.svg?label=Nupkg%20Downloads)](https://www.nuget.org/packages/Net4x.Project2015To2017.Base)
[![VS15 Global Tool NuGet Version](https://img.shields.io/nuget/v/Net4x.Project2015To2017.Migrate2017.Tool.svg?label=Global%20Tool%20Version)](https://www.nuget.org/packages/Net4x.Project2015To2017.Migrate2017.Tool)
[![VS15 Global Tool NuGet Downloads](https://img.shields.io/nuget/dt/Net4x.Project2015To2017.Migrate2017.Tool.svg?label=Global%20Tool%20Downloads)](https://www.nuget.org/packages/Net4x.Project2015To2017.Migrate2017.Tool)
[![VS16 Global Tool NuGet Version](https://img.shields.io/nuget/v/Net4x.Project2015To2017.Migrate2019.Tool.svg?label=Global%20Tool%20Version)](https://www.nuget.org/packages/Net4x.Project2015To2017.Migrate2019.Tool)
[![VS16 Global Tool NuGet Downloads](https://img.shields.io/nuget/dt/Net4x.Project2015To2017.Migrate2019.Tool.svg?label=Global%20Tool%20Downloads)](https://www.nuget.org/packages/Net4x.Project2015To2017.Migrate2019.Tool)

# Convert your old project files to the new 2017/2019 format
With the introduction of Visual Studio 2017, Microsoft added some optimizations to how a project file can be set up. However, no tooling was made available that performed this conversion as it was not necessary to do since Visual Studio 2017 would work with the old format too.

This project converts an existing csproj to the new format, shortening the project file and using all the nice new features that are part of modern Visual Studio versions.

**Alternative:** Microsoft's [.NET Upgrade Assistant](https://learn.microsoft.com/dotnet/core/porting/upgrade-assistant-overview) and `try-convert` are other options for moving to SDK-style projects (#286). Unlike this tool they were not evaluated here; this tool keeps the target framework by default (e.g. `net461` stays `net461`; see `target-frameworks` to change it). See also the [FAQ](#faq).

## What does it fix?
There are a number of things [that VS2017+ handles differently](http://www.natemcmaster.com/blog/2017/03/09/vs2015-to-vs2017-upgrade/) that are performed by this tool:
1. Include files using a wildcard as opposed to specifying every single file
2. A more succinct way of defining project references
3. A more succinct way of handling NuGet package references
4. Moving some of the attributes that used to be defined in AssemblyInfo.cs into the project file
   When a project has several assembly info files (e.g. a linked, shared `GlobalAssemblyInfo.cs` plus its own `AssemblyInfo.cs`), they are left untouched and `GenerateAssemblyInfo` is set to `false`; the shared file is never rewritten or deleted
5. Defining the NuGet package definition as part of the project file
6. Turning `PreBuildEvent` / `PostBuildEvent` properties into `Exec` targets (`$(ProjectDir)`-style macros do not expand in the property form); empty events are dropped

## Quick Start
Assuming you have the .NET 8 runtime installed you can run this on the command line:
```
dotnet tool install --global Net4x.Project2015To2017.Migrate2019.Tool
```

This will install the tool for you to use it anywhere you would like. You can then call the tool as shown in the examples below.

```
dotnet migrate-standard wizard "D:\Path\To\My\TestProject.csproj"
```

Or

```
dotnet migrate-standard wizard "D:\Path\To\My\TestProject.sln"
```

Or

```
dotnet migrate-standard wizard "D:\Path\To\My\TestProject.slnx"
```

Or

```
dotnet migrate-standard wizard .\MyProjectDirectory
```

Or even

```
dotnet migrate-standard wizard **\*
```

This will start the interactive wizard, which will guide you through the conversion process.
You will have an option to create backups before all critical conversion stages.

`.slnx` files are read as the real format: `<Project Path="...">` under `<Solution>` or nested `<Folder>`; `Type` (GUID or friendly name such as `C#`, `Classic VB`) is optional and, when absent, the project type comes from the file extension; `DisplayName` and `Id` are honoured; both slash styles work. `.vcxproj`, `.sqlproj` and other non-C#/VB/F# entries are skipped with a warning naming the extension or `Type`; shared projects (`.shproj`) get their own message. The `.slnx` itself is never rewritten.

**Note:** There is no need to specify paths if there is only one convertible object (project or solution) in your current working directory.
The tool will discover them automatically, or inform you in case it can't make definite (and safest) decision.

**Note:** in case you need to migrate to VS2017, not VS2019, install `Net4x.Project2015To2017.Migrate2017.Tool` instead.
It will provide `dotnet migrate-2017` command with a few tiny behavioral differences to support older VS versions.

## Commands
* `wizard` will run interactive conversion wizard as shown above
* `migrate` will run non-interactive migration (useful for scripts or advanced users)
* `modernize` (#189) runs the opt-in modernization set on projects that are already SDK-style, with backups unless `no-backup`: `portable` debug type, default output path, `ComVisible` property, `SolutionDir` property (kept if still used), PCL profiles to the documented .NET Standard version (#197; unsupported profiles are left with a warning, and the code may not compile afterwards), `[assembly: Guid]` when `[assembly: ComVisible(false)]` is explicit and no type is exposed to COM (#168), system assemblies to NuGet packages. Legacy projects are skipped with a warning: migrate them first. "Drop built-in NuGet packages" from #189 is declined: the maintainer concluded in the issue that it cannot be implemented (the built-in versions are not knowable and most system packages forward to GAC assemblies)
* `packages-only` (#284) moves `packages.config` to `PackageReference` items and keeps the legacy project format (no `Sdk` attribute, `ToolsVersion`, properties and `Compile` items untouched, encoding and line endings preserved). It adds the missing `PackageReference` items (`developmentDependency` becomes `<PrivateAssets>all</PrivateAssets>`), removes the `Reference` items whose `HintPath` is inside `packages/<Id>.<Version>/` of a package of packages.config (other references stay), the matching `Analyzer` items, `Import`s and `EnsureNuGetPackageBuildImports` errors (and that target once empty), the `packages.config` item, then deletes packages.config. Backups unless `no-backup`. SDK-style projects and projects without packages.config are skipped with a message naming the project. Not covered: `install.ps1`/content-folder behaviours of old packages are not run by PackageReference; transitive slimming as Visual Studio does it is out of scope (every package of packages.config becomes a direct `PackageReference`). Needs Visual Studio 2017+ MSBuild to build (not `dotnet build`); not exposed on the MCP server
* `evaluate` will run evaluation of projects found given the path specified
* `analyze` will run analyzers to signal issues in the project files without performing actual conversion

Most likely the only command you would use is the `wizard`, since it will execute all others in a way to achieve best user experience.

## Flags
* `target-frameworks` will override the target framework on the outputted project file. Also accepted by `wizard` (#275), which in addition asks for target frameworks interactively (blank keeps the option value or each project's own); when given, projects whose framework cannot be determined are no longer reported or asked about. It applies to the migration step only, not to modernization
* `force-transformations` allows specifying individual transforms to be run on the projects
* `force` ignores checks like project type being supported and will attempt a conversion regardless. This includes the Entity Framework check: projects with EF older than 6.3 (or an EF reference of unknown version) or EDMX models are refused unless forced; EF 6.3+ converts with a warning, and a "Migrations" folder alone is not treated as Entity Framework
* `keep-assembly-info` instructs the migrate logic to keep the assembly info file
* `old-output-path` will set `AppendTargetFrameworkToOutputPath` in converted project file
* `remove-package-dll-references` (opt-in, `migrate` only, not in the wizard) removes `<Reference>` items whose `HintPath` is inside `packages/<Id>.<Version>/` when package `<Id>` is referenced by the project (packages.config or PackageReference), even outside the configured NuGet packages folder. Can break projects whose assembly the package does not provide.
* `keep-compile-items` (opt-in, `migrate` only, not in the wizard) keeps every explicit `<Compile>` item of the old project as written and sets `EnableDefaultCompileItems` to `false`, instead of replacing them with the SDK compile glob (#270). `EmbeddedResource`/`None` globs stay on.
* `skip-sdk-projects` (opt-in, `migrate` only) skips projects that are already SDK-style and logs an information naming each one (#224). By default they are processed again on purpose, to clean up and re-simplify them. Applies to project and solution input.
* `ignore-assembly-attribute` (opt-in, `migrate` only, repeatable) drops the named assembly attribute (e.g. `AssemblyTitle`, with or without `Attribute`, case-insensitive) instead of moving it to the project file (#231). It is not left in AssemblyInfo either, so the SDK default applies when `GenerateAssemblyInfo` is on, for example `AssemblyTitle` defaults to the project name. Unknown names are logged as warnings. Linked/shared AssemblyInfo files are never touched.
* `no-backup` do not create a backup folder (e.g. when your solution is under source control)

Not all flags are supported by all commands, verify help output of the command to learn which options apply to the particular command.

In case you need to specify multiple values for option, specify it multiple times:

```
dotnet migrate-standard migrate -t net40 -t net45
```

## Use as a NuGet library from your own code

For additional control of the project migration process, you can use the NuGet packages directly from your code.

Add the `Net4x.Project2015To2017.Migrate2019.Library` package (it brings the `Net4x.Project2015To2017.Core` and `Net4x.Project2015To2017.Migrate2017.Library` packages) and `Net4x.Project2015To2017.Base` (the `MigrationFacility`) to your project e.g.
```
dotnet add package Net4x.Project2015To2017.Base
dotnet add package Net4x.Project2015To2017.Migrate2019.Library
```

Then, to apply the default project migration:

```c#
using Project2015To2017;
using Project2015To2017.Analysis;
using Project2015To2017.Migrate2017;
using Project2015To2017.Migrate2019.Library;
using Project2015To2017.Writing;

// We use Serilog, but you can use any logging provider
using Serilog;
using Serilog.Extensions.Logging;

namespace Acme.ProjectMigration
{
    class Program
    {
        static void Main(string[] args)
        {
            var logger = new LoggerConfiguration()
                        .Enrich.FromLogContext()
                        .MinimumLevel.Debug()
                        .WriteTo.Console()
                        .CreateLogger();

            var genericLogger = new SerilogLoggerProvider(logger)
                                .CreateLogger(nameof(Serilog));

            var facility = new MigrationFacility(genericLogger);

            facility.ExecuteMigrate(
                new[] { @"C:\full-path-to-solution-or-project-file.sln" },
                Vs16TransformationSet.Instance, // the default set of project file transformations

                // The rest are optional, will use sane defaults if not specified

                new ConversionOptions(), // control over things like target framework and AssemblyInfo treatment
                new ProjectWriteOptions(), // control over backup creation and custom source control logic
                new AnalysisOptions() // control over diagnostics which will be run after migration
            );
        }
    }
}
```

To provide a custom set of project transforms, provide these to the `ExecuteMigrate` function call:

```c#
var customTransforms = new BasicTransformationSet(
    // Note that these should implement ITransformationWithTargetMoment
    // in order to make sure that they run before or after
    // the majority of standard transforms.

    // You can also implement ITransformationWithDependencies to ensure
    // that your transformation always runs after some other
    // standard or user-specified transformations.

    new MyCustomPreTransform1(),
    new MyCustomPreTransform2(),
    new MyCustomPostTransform1(),
    new MyCustomPostTransform2()
);

// Mix transformations from Vs16TransformationSet and from customTransforms.
// The correct order will be resolved by the library based on
// dependency graph topological ordering within each execution moment
// (early, normal, late).
var resultTransforms = new ChainTransformationSet(
    Vs16TransformationSet.Instance,
    customTransforms
);

facility.ExecuteMigrate(
    new[] { @"C:\full-path-to-solution-or-project-file.sln" },
    resultTransforms
);
```

## Diagnostics

`evaluate`, `analyze` and the check after `migrate` report these codes. Each message ends with a link to this section.

| Code | Meaning |
|------|---------|
| `W001` / `W002` | Unsupported project type / project file from the solution is missing |
| `W010` / `W011` | Configurations or platforms not listed in `$(Configurations)`/`$(Platforms)` / unsupported condition expression |
| `W012` | A source file that was not in the original project is kept out of the build by a `<Compile Remove>` the conversion added (the new default glob would compile it): delete it or include it on purpose. Files covered by a wildcard `Compile Include` of the old project are never reported |
| `W013` | A nuspec dependency has a version range such as `[2.1, 3)`; it becomes the `PackageReference` version and the NuGet UI overwrites it on update, so re-check the range after updates |
| `W020`-`W021` | `Microsoft.CSharp` / `System.*` NuGet packages that are redundant on modern projects |
| `W030`-`W034` | Modernization tips: debug types, MSBuild SDK version, old `LangVersion`, PCL profiles, reference aliases |


## FAQ

| Question | Answer |
|----------|--------|
| Which NuGet packages exist? (#269, #256) | All ship under the `Net4x.` prefix: `Net4x.Project2015To2017.Base` (`MigrationFacility`), `.Core`, `.Migrate2017.Library`, `.Migrate2019.Library`, and the tools `.Migrate2017.Tool` / `.Migrate2019.Tool`. `Migrate2019.Library` depends on `Core` and `Migrate2017.Library`; `Base` depends on `Core` and bundles the `Migrate2017.Library` assembly. The `Mcp.Server` project is not packed by the regular build (`GeneratePackageOnBuild` is false) and is not on nuget.org. The old unprefixed ids (`Project2015To2017.*`) are the upstream project's. The `net461` tool builds ship a `.exe.config` with binding redirects (`AutoGenerateBindingRedirects` in `Directory.Build.props`, the workaround for #256), so the `net461` zip does not need manual redirects |
| Can a VS2019 project be converted back to the VS2017 format? (#287) | No. The tool only converts legacy projects to SDK-style; there is no backward conversion. `migrate-2017` / `migrate-standard` only choose the conventions of the output |
| Why is my ASP.NET project reported as unsupported? (#274) | Projects whose `ProjectTypeGuids` contain ASP.NET 5 or ASP.NET MVC 1-5 are refused, and the message names the detected type. `--force` overrides that check (the project is then converted with no guarantee that it builds or runs). Projects in a `.sln` whose solution project type is not C#, VB or F# (e.g. an ASP.NET 5 `.xproj` entry) are skipped with a warning and `--force` does not apply to them. Adding support for these project types is declined |
| Is there a workaround for ASP.NET MVC projects? (#274) | Reported by users in the issue, not verified here: remove `ProjectTypeGuids` from the csproj, migrate it, then replace the `Sdk` attribute with [MSBuild.SDK.SystemWeb](https://github.com/CZEMacLeod/MSBuild.SDK.SystemWeb) as described in its README |
