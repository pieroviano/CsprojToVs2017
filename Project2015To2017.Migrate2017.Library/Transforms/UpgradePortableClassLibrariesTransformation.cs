using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	/// <summary>
	/// Modernization (#197): maps Portable Class Library profiles to the .NET Standard version Microsoft documents for
	/// them (https://learn.microsoft.com/dotnet/standard/net-standard#comparison-to-portable-class-libraries), both as
	/// <c>portable-...</c> target frameworks and as a <c>TargetFrameworkProfile</c> property. A profile without a documented
	/// equivalent is left unchanged with a warning. The <c>Microsoft.Portable.*.targets</c> import is removed only when no
	/// PCL target is left. The result may not compile when the code uses APIs outside the .NET Standard version.
	/// </summary>
	public sealed class UpgradePortableClassLibrariesTransformation : IModernOnlyProjectTransformation
	{
		/// <summary>PCL profile name, with the platforms it covers (NuGet short names) and the .NET Standard version.</summary>
		private static readonly (string profile, string platforms, string standard)[] Profiles =
		{
			("Profile7", "net45+win8", "1.1"),
			("Profile31", "win81+wp81", "1.0"),
			("Profile32", "win81+wpa81", "1.2"),
			("Profile44", "net451+win81", "1.2"),
			("Profile49", "net45+wp8", "1.0"),
			("Profile78", "net45+win8+wp8", "1.0"),
			("Profile84", "wp81+wpa81", "1.0"),
			("Profile111", "net45+win8+wpa81", "1.1"),
			("Profile151", "net451+win81+wpa81", "1.2"),
			("Profile157", "win81+wpa81+wp81", "1.0"),
			("Profile259", "net45+win8+wpa81+wp8", "1.0"),
		};

		private static readonly Regex PortableTfm = new Regex(@"^portable[0-9.]*-(?<platforms>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		private static readonly Regex ProfileName = new Regex(@"^Profile\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		private readonly ILogger logger;

		public UpgradePortableClassLibrariesTransformation(ILogger logger = null)
		{
			this.logger = logger ?? NoopLogger.Instance;
		}

		public void Transform(Project definition)
		{
			var name = definition.GetDisplayName();
			var profileProperties = definition.PropertyGroups
				.ElementsAnyNamespace("TargetFrameworkProfile")
				.Where(x => ProfileName.IsMatch(x.Value.Trim()))
				.ToList();

			var targets = new List<string>();
			var pclLeft = false;
			var changed = false;

			foreach (var tfm in definition.TargetFrameworks)
			{
				var match = PortableTfm.Match(tfm);
				if (!match.Success)
				{
					targets.Add(tfm);
					continue;
				}

				var key = Normalize(match.Groups["platforms"].Value);
				var found = Profiles.FirstOrDefault(x => Normalize(x.platforms) == key);
				if (found.profile == null)
				{
					logger.LogWarning(
						"Project '{ProjectName}': PCL target '{Target}' has no documented .NET Standard equivalent and is left unchanged",
						name, tfm);
					targets.Add(tfm);
					pclLeft = true;
					continue;
				}

				LogMapped(name, tfm, found.profile, found.standard);
				targets.Add("netstandard" + found.standard);
				changed = true;
			}

			if (profileProperties.Count > 0 && !pclLeft)
			{
				var profile = profileProperties.Last().Value.Trim();
				var found = Profiles.FirstOrDefault(x => string.Equals(x.profile, profile, StringComparison.OrdinalIgnoreCase));
				if (found.profile == null)
				{
					logger.LogWarning(
						"Project '{ProjectName}': PCL {Profile} has no documented .NET Standard equivalent and is left unchanged",
						name, profile);
					pclLeft = true;
				}
				else
				{
					LogMapped(name, string.Join(";", definition.TargetFrameworks), profile, found.standard);
					targets = new List<string> { "netstandard" + found.standard };
					changed = true;
					var obsolete = profileProperties
						.Concat(definition.PropertyGroups
							.ElementsAnyNamespace("TargetFrameworkIdentifier")
							.Where(x => string.Equals(x.Value.Trim(), ".NETPortable", StringComparison.OrdinalIgnoreCase)))
						.ToList();
					foreach (var element in obsolete)
					{
						element.Remove();
					}
				}
			}

			if (changed)
			{
				definition.TargetFrameworks.Clear();
				foreach (var target in targets.Distinct(StringComparer.OrdinalIgnoreCase))
				{
					definition.TargetFrameworks.Add(target);
				}
			}

			if (changed && !pclLeft && !definition.TargetFrameworks.Any(x => PortableTfm.IsMatch(x)))
			{
				// the PCL targets are only needed while a PCL target is left
				definition.Imports = (definition.Imports ?? new List<XElement>())
					.Where(x =>
					{
						var path = x.Attribute("Project")?.Value ?? string.Empty;
						return !(path.IndexOf("Microsoft.Portable.", StringComparison.OrdinalIgnoreCase) >= 0
						         && path.EndsWith(".targets", StringComparison.OrdinalIgnoreCase));
					})
					.ToList();
			}
		}

		private void LogMapped(string projectName, string from, string profile, string standard) =>
			logger.LogWarning(
				"Project '{ProjectName}': PCL '{Target}' ({Profile}) mapped to netstandard{Standard}. The source code may not compile against .NET Standard {Standard}: review it",
				projectName, from, profile, standard, standard);

		private static string Normalize(string platforms) =>
			string.Join("+", platforms.ToLowerInvariant().Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal));
	}
}
