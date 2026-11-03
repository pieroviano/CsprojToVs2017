using System;
using System.Collections.Immutable;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	/// <summary>
	/// Modernization (#189): drops the <c>&lt;SolutionDir&gt;</c> property that old Visual Studio / NuGet restore
	/// left in project files (defined only when <c>$(SolutionDir)</c> is empty or undefined). It is kept, with an
	/// information message, when anything else in the project still refers to <c>$(SolutionDir)</c>, because building
	/// the project on its own would then resolve that reference differently.
	/// </summary>
	public sealed class UpgradeSolutionDirTransformation : IModernOnlyProjectTransformation
	{
		private const string Reference = "$(SolutionDir)";

		private readonly ILogger logger;

		public UpgradeSolutionDirTransformation(ILogger logger = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
		}

		public void Transform(Project definition)
		{
			var properties = definition.PropertyGroups
				.ElementsAnyNamespace("SolutionDir")
				.ToImmutableArray();

			if (properties.Length == 0)
			{
				return;
			}

			var propertySet = properties.ToImmutableHashSet();
			var otherUsers = definition.ProjectDocument.Root
				.DescendantsAndSelf()
				.Where(e => !propertySet.Contains(e) && IsUsing(e))
				.ToImmutableArray();

			if (otherUsers.Length > 0)
			{
				logger.LogInformation(
					"Project '{ProjectName}': keeping the SolutionDir property because {Count} other element(s) refer to $(SolutionDir), first one: {Element}",
					definition.GetDisplayName(), otherUsers.Length, otherUsers[0].Name.LocalName);
				return;
			}

			foreach (var property in properties)
			{
				property.Remove();
			}
		}

		private static bool IsUsing(XElement element) =>
			element.Attributes().Any(a => a.Value.IndexOf(Reference, StringComparison.OrdinalIgnoreCase) >= 0)
			|| element.Nodes().OfType<XText>().Any(t => t.Value.IndexOf(Reference, StringComparison.OrdinalIgnoreCase) >= 0);
	}
}
