using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	/// <summary>
	/// Adds the NuGet packages a legacy test project needs to run as an SDK-style project, never duplicating a
	/// package already referenced (any casing, any version), and drops the legacy MSTest assembly reference
	/// that the MSTest packages replace. Coded UI test projects have no SDK-style equivalent: they are left
	/// untouched, with a warning.
	/// </summary>
	public sealed class TestProjectPackageReferenceTransformation : ILegacyOnlyProjectTransformation
	{
		private const string TestSdk = "Microsoft.NET.Test.Sdk";
		private const string MsTestAdapter = "MSTest.TestAdapter";
		private const string MsTestFramework = "MSTest.TestFramework";
		private const string MsTestMetaPackage = "MSTest";
		private const string LegacyMsTestAssembly = "Microsoft.VisualStudio.QualityTools.UnitTestFramework";
		private const string CodedUiAssemblyPrefix = "Microsoft.VisualStudio.TestTools.UITest";

		private readonly ILogger logger;

		public TestProjectPackageReferenceTransformation(ILogger logger = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
		}

		public void Transform(Project definition)
		{
			if (definition.Type != ApplicationType.TestProject)
			{
				return;
			}

			if (IsCodedUiProject(definition))
			{
				logger.LogWarning(
					"Project {Project} is a Coded UI test project, which has no SDK-style equivalent: no test packages are added and its Microsoft.VisualStudio.TestTools.UITest* references are kept. It will probably not build after conversion.",
					definition.GetDisplayName());
				return;
			}

			var existingPackageReferences = definition.PackageReferences ?? Array.Empty<PackageReference>();

			bool Has(string id) => existingPackageReferences.Any(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));

			var hasTestSdk = Has(TestSdk);
			var hasMsTest = Has(MsTestMetaPackage) || Has(MsTestFramework);
			var hasOtherFramework = existingPackageReferences.Any(x =>
				x.Id != null && (x.Id.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) ||
								 x.Id.StartsWith("nunit", StringComparison.OrdinalIgnoreCase)));

			var testReferences = new List<PackageReference>();
			if (!hasTestSdk)
			{
				testReferences.Add(new PackageReference {Id = TestSdk, Version = "16.0.1"});

				// MSTest is only added to a project that does not already use another test framework
				if (!hasOtherFramework)
				{
					if (!Has(MsTestMetaPackage) && !Has(MsTestAdapter))
					{
						testReferences.Add(new PackageReference {Id = MsTestAdapter, Version = "1.4.0"});
					}

					if (!hasMsTest)
					{
						testReferences.Add(new PackageReference {Id = MsTestFramework, Version = "1.4.0"});
						hasMsTest = true;
					}
				}
			}

			if (testReferences.Count > 0)
			{
				var versions = definition.TargetFrameworks?
					.Select(f => int.TryParse(f.Replace("net", string.Empty), out int result) ? result : default(int?))
					.Where(x => x.HasValue)
					.Select(v => v < 100 ? v * 10 : v);

				if (versions != null)
				{
					if (versions.Any(v => v < 450))
					{
						logger.LogWarning("Project {Project}: target framework net40 is not compatible with the MSTest NuGet packages. Please consider updating the target framework of your test project(s)", definition.GetDisplayName());
					}
				}

				definition.PackageReferences = existingPackageReferences
					.Concat(testReferences)
					.ToArray();

				foreach (var reference in testReferences)
				{
					logger.LogInformation($"Adding NuGet reference to {reference.Id}, version {reference.Version}.");
				}
			}

			if (hasMsTest)
			{
				RemoveLegacyMsTestReferences(definition);
			}
		}

		private static bool IsCodedUiProject(Project definition)
		{
			return definition.PropertyGroups != null &&
				   definition.PropertyGroups.ElementsAnyNamespace("TestProjectType")
					   .Any(x => string.Equals(x.Value.Trim(), "CodedUITest", StringComparison.OrdinalIgnoreCase)) ||
				   definition.AssemblyReferences != null &&
				   definition.AssemblyReferences.Any(x => AssemblyName(x).StartsWith(CodedUiAssemblyPrefix, StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>
		/// The MSTest packages replace the GAC/Visual Studio installed assembly, whatever shape its reference has
		/// (full name or bare name, with or without a HintPath).
		/// </summary>
		private void RemoveLegacyMsTestReferences(Project definition)
		{
			if (definition.AssemblyReferences == null)
			{
				return;
			}

			var (kept, removed) = definition.AssemblyReferences
				.Split(x => !string.Equals(AssemblyName(x), LegacyMsTestAssembly, StringComparison.OrdinalIgnoreCase));

			foreach (var reference in removed)
			{
				reference.DefinitionElement?.Remove();
				logger.LogInformation("Removing the legacy reference to {Assembly}, replaced by the MSTest NuGet packages.", reference.Include);
			}

			definition.AssemblyReferences = kept;
		}

		private static string AssemblyName(AssemblyReference reference)
		{
			var include = reference.Include ?? string.Empty;
			var comma = include.IndexOf(',');
			return (comma < 0 ? include : include.Substring(0, comma)).Trim();
		}
	}
}
