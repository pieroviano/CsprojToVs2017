using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Project2015To2017.Transforms;

namespace Project2015To2017
{
	public sealed class ConversionOptions
	{
		/// <summary>
		/// Project cache, if any. When null no caching is used.
		/// </summary>
		public Caching.IProjectCache ProjectCache { get; set; }
		/// <summary>
		/// Whether to keep the AssemblyInfo.cs file, or to
		/// move the attributes into the project file
		/// </summary>
		public bool KeepAssemblyInfo { get; set; }
		/// <summary>
		/// Change the target framework to a specific framework, or to
		/// multi target frameworks
		/// </summary>
		public IReadOnlyList<string> TargetFrameworks { get; set; }
		/// <summary>
		/// Append the target framework to the output path
		/// </summary>
		public bool AppendTargetFrameworkToOutputPath { get; set; } = true;
		/// <summary>
		/// A collection of transforms executed before the execution of default ones
		/// </summary>
		[Obsolete("Use ITransformationSet as transformation collection, inherit transformations from ITransformationWithTargetMoment to set Early execution moment.")]
		public IReadOnlyList<ITransformation> PreDefaultTransforms { get; set; } = ImmutableArray<ITransformation>.Empty;
		/// <summary>
		/// A collection of transforms executed after the execution of default ones
		/// </summary>
		[Obsolete("Use ITransformationSet as transformation collection, inherit transformations from ITransformationWithTargetMoment to set Late execution moment.")]
		public IReadOnlyList<ITransformation> PostDefaultTransforms { get; set; } = ImmutableArray<ITransformation>.Empty;
		/// <summary>
		/// A collection of transform class names executed despite being intended for different project system,
		/// like forcing <see cref="ILegacyOnlyProjectTransformation"/> run on already converted project.
		/// </summary>
		public IReadOnlyList<string> ForceDefaultTransforms { get; set; } = ImmutableArray<string>.Empty;
		/// <summary>
		/// Action that will be executed when project reader cannot unambiguously determine target frameworks
		/// for the currently processing project.
		/// </summary>
		public UnknownTargetFrameworkCallback UnknownTargetFrameworkCallback { get; set; }

		/// <summary>
		/// Force conversion ignoring any checks we might do that prevent a conversion.
		/// </summary>
		[Obsolete("Use ForceOnUnsupportedProjects instead", true)]
		public bool Force
		{
			get => ForceOnUnsupportedProjects;
			set => ForceOnUnsupportedProjects = value;
		}

		/// <summary>
		/// Force conversion of projects otherwise considered of an unsupported type.
		/// </summary>
		public bool ForceOnUnsupportedProjects { get; set; }

		/// <summary>
		/// Opt-in. Remove assembly references whose HintPath is inside a "packages\Id.Version\" folder
		/// when that package Id is a known package of the project (packages.config or PackageReference),
		/// even if that folder is not the configured or guessed NuGet packages folder.
		/// Can break projects whose referenced assembly is not provided by the package. Default false.
		/// </summary>
		public bool RemovePackageDllReferences { get; set; }

		/// <summary>
		/// Opt-in (#270). Keep every explicit <c>Compile</c> item of the source project as written and set
		/// <c>EnableDefaultCompileItems=false</c> in the converted project, instead of replacing them with the SDK
		/// compile glob (only <c>Compile</c> is switched off, so EmbeddedResource/None globs and the removal of
		/// default .resx items keep working). Default false.
		/// </summary>
		public bool KeepExplicitCompileItems { get; set; }

		/// <summary>
		/// Opt-in (#231). Names of assembly attributes (e.g. <c>AssemblyTitle</c>, with or without the
		/// <c>Attribute</c> suffix, case-insensitive) that are dropped instead of being moved into the project file.
		/// A dropped attribute is neither written to the project nor left in the AssemblyInfo file, so the SDK's own
		/// default applies when <c>GenerateAssemblyInfo</c> is on (for example <c>AssemblyTitle</c> defaults to the project name).
		/// Unknown names are logged as warnings. Has no effect together with <see cref="KeepAssemblyInfo"/>. Default empty.
		/// </summary>
		public IReadOnlyList<string> IgnoredAssemblyAttributes { get; set; } = ImmutableArray<string>.Empty;

		/// <summary>
		/// Opt-in (#224). Skip projects that are already SDK-style (logged as information naming the project) instead of
		/// processing them again; processing them again is the default because it cleans up and re-simplifies them.
		/// Default false.
		/// </summary>
		public bool SkipSdkProjects { get; set; }
	}
}
