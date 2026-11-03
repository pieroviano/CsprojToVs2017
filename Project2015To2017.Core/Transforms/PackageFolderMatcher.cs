using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Project2015To2017.Transforms
{
	/// <summary>
	/// Recognises paths that point into a <c>packages\&lt;Id&gt;.&lt;Version&gt;\</c> folder (the layout of
	/// <c>packages.config</c> restores), wherever that folder is.
	/// </summary>
	public static class PackageFolderMatcher
	{
		private static readonly Regex PackagesFolder = new Regex(
			@"(?:^|[/\\)'""])packages[/\\](?<folder>[^/\\]+)[/\\]",
			RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		private static readonly Regex VersionLike = new Regex(
			@"^\d+(\.\d+)*(-[0-9A-Za-z.\-]+)?(\+[0-9A-Za-z.\-]+)?$",
			RegexOptions.CultureInvariant);

		/// <summary>
		/// Whether <paramref name="path"/> (or an MSBuild expression containing paths, such as an
		/// <c>Exists('...')</c> condition) contains a <c>packages\&lt;Id&gt;.&lt;Version&gt;\</c> segment for one of the
		/// <paramref name="packageIds"/> (case-insensitive id, the version must look like a version).
		/// </summary>
		public static bool PointsIntoPackageFolder(string path, IReadOnlyCollection<string> packageIds)
		{
			if (string.IsNullOrWhiteSpace(path) || packageIds == null || packageIds.Count == 0)
			{
				return false;
			}

			return PackagesFolder.Matches(path)
				.Cast<Match>()
				.Select(m => m.Groups["folder"].Value)
				.Any(folder => packageIds.Any(id =>
					folder.Length > id.Length + 1 &&
					folder.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase) &&
					VersionLike.IsMatch(folder.Substring(id.Length + 1))));
		}
	}
}
