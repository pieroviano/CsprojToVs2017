using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Project2015To2017.Definition;

namespace Project2015To2017.Analysis.Diagnostics
{
	/// <summary>
	/// W012 (#94, #141): a source file that was not part of the original project would be picked up by the SDK
	/// compile glob. The conversion keeps the tree identical by adding a <c>Compile Remove</c> for it, this
	/// diagnostic lists those files so the user can delete them or include them on purpose.
	/// Files already covered by a wildcard <c>Compile Include</c> of the source project get no such item and are never reported.
	/// Only the literal <c>Compile Remove</c> items of the project (as converted in memory or as written) are examined;
	/// the conversion output itself is not changed.
	/// </summary>
	public sealed class W012ExcludedFilesDiagnostic : DiagnosticBase
	{
		public W012ExcludedFilesDiagnostic() : base(12)
		{
		}

		/// <inheritdoc />
		public override IReadOnlyList<IDiagnosticResult> Analyze(Project project)
		{
			var list = new List<IDiagnosticResult>();
			var folder = project.ProjectFolder;
			if (folder == null || project.ItemGroups == null)
			{
				return list;
			}

			var removes = project.ItemGroups
				.SelectMany(x => x.Elements())
				.Where(x => x.Name.LocalName == "Compile");

			foreach (var remove in removes)
			{
				var path = remove.Attribute("Remove")?.Value;
				if (string.IsNullOrEmpty(path) || path.IndexOfAny(new[] { '*', '?', ';', '$', '@' }) >= 0)
				{
					continue;
				}

				path = path.UnescapeMSBuild();
				if (!File.Exists(Path.Combine(folder.FullName, path)))
				{
					continue;
				}

				list.Add(
					CreateDiagnosticResult(project,
							$"File '{path}' was not included in the project before the conversion and is kept out of the build by <Compile Remove>; " +
							"otherwise the new default globbing would compile it. Delete the file or include it on purpose.",
							project.FilePath)
						.LoadLocationFromElement(remove));
			}

			return list;
		}
	}
}
