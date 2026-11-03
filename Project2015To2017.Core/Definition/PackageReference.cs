using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Project2015To2017.Definition
{
	public sealed class PackageReference : IReference
	{
		public string Id { get; set; }
		public string Version { get; set; }
		public bool IsDevelopmentDependency { get; set; }

		/// <summary>
		/// Every item metadata of the original <c>PackageReference</c>, other than <c>Include</c> and <c>Version</c>,
		/// whether it was written as an attribute or as a child element (<c>PrivateAssets</c>, <c>IncludeAssets</c>,
		/// <c>GeneratePathProperty</c>, <c>Condition</c>, unknown ones, ...). Names keep their original casing.
		/// The writer emits them as attributes.
		/// </summary>
		public IList<KeyValuePair<string, string>> Metadata { get; } = new List<KeyValuePair<string, string>>();

		public XElement DefinitionElement { get; set; }

		/// <summary>
		/// Gets the value of a metadata, ignoring name casing, or null when absent.
		/// </summary>
		public string GetMetadata(string name)
		{
			foreach (var pair in Metadata)
			{
				if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
				{
					return pair.Value;
				}
			}

			return null;
		}

		/// <summary>
		/// Whether the <c>PrivateAssets</c> metadata contains <c>all</c>.
		/// </summary>
		internal static bool PrivateAssetsContainAll(string privateAssets)
		{
			return privateAssets != null &&
				privateAssets.Split(';').Any(x => string.Equals(x.Trim(), "all", StringComparison.OrdinalIgnoreCase));
		}
	}
}
