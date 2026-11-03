using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Linq;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	/// <summary>
	/// Modernization (#168): drops <c>[assembly: Guid(...)]</c> from the assembly info file. That GUID only identifies the
	/// type library of an assembly exposed to COM, so it is dropped only when the same file declares
	/// <c>[assembly: ComVisible(false)]</c> explicitly (an absent <c>ComVisible</c> means visible by default) and nothing
	/// else in the project exposes types to COM (<c>ComVisible(true)</c> in code, <c>RegisterForComInterop</c>).
	/// </summary>
	public sealed class UpgradeDropAssemblyGuidTransformation : IModernOnlyProjectTransformation
	{
		private static readonly Regex ComVisibleTrue = new Regex(@"ComVisible(Attribute)?\s*\(\s*(value\s*:\s*)?true\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		private readonly ILogger logger;

		public UpgradeDropAssemblyGuidTransformation(ILogger logger = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
		}

		public void Transform(Project definition)
		{
			var attributes = definition.AssemblyAttributes;
			if (attributes?.File == null)
			{
				return;
			}

			string guid, comVisible;
			try
			{
				guid = attributes.GetAttribute(typeof(GuidAttribute));
				comVisible = attributes.GetAttribute(typeof(ComVisibleAttribute));
			}
			catch (InvalidOperationException)
			{
				return; // the same attribute declared twice in one list: not something to touch
			}

			if (guid == null)
			{
				return;
			}

			if (!string.Equals(comVisible, "false", StringComparison.OrdinalIgnoreCase))
			{
				logger.LogDebug("Project '{ProjectName}': keeping the assembly Guid, ComVisible is not explicitly false", definition.GetDisplayName());
				return;
			}

			var registers = definition.PropertyGroups
				.ElementsAnyNamespace("RegisterForComInterop")
				.Any(x => string.Equals(x.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
			if (registers || ExposesTypesToCom(definition))
			{
				logger.LogInformation("Project '{ProjectName}': keeping the assembly Guid, the project exposes types to COM", definition.GetDisplayName());
				return;
			}

			attributes.SetAttribute(typeof(GuidAttribute), null);
			logger.LogInformation("Project '{ProjectName}': dropped the assembly Guid attribute, it only identifies a type library and ComVisible is false", definition.GetDisplayName());
		}

		private static bool ExposesTypesToCom(Project definition)
		{
			foreach (var file in definition.FindAllWildcardFiles(definition.CodeFileExtension ?? "cs"))
			{
				try
				{
					if (ComVisibleTrue.IsMatch(File.ReadAllText(file.FullName)))
					{
						return true;
					}
				}
				catch (IOException)
				{
					return true; // unreadable: do not risk dropping the Guid
				}
			}

			return false;
		}
	}
}
