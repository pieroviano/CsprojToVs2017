using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Project2015To2017.Definition;
using Project2015To2017.Transforms;

namespace Project2015To2017.Migrate2017.Transforms
{
	/// <summary>
	/// Drops the output path when it is the default one, and turns a <c>DocumentationFile</c> that points to
	/// the default location and file name (<c>bin\$(Configuration)\&lt;AssemblyName&gt;.xml</c>) into
	/// <c>GenerateDocumentationFile=true</c>. A documentation file with a custom directory or file name is kept as is.
	/// </summary>
	public sealed class UpgradeUseDefaultOutputPathTransformation : ITransformation
	{
		private static readonly string[] DefaultDocumentationDirectories =
		{
			@"bin/$(Configuration)/",
			@"bin/$(Configuration)/$(TargetFramework)/",
		};

		public void Transform(Project definition)
		{
			var assemblyName = definition.Property("AssemblyName", tryConditional: true)?.Value.Trim();
			if (string.IsNullOrEmpty(assemblyName))
			{
				assemblyName = definition.ProjectName;
			}

			if (string.IsNullOrEmpty(assemblyName) && definition.FilePath != null)
			{
				assemblyName = Path.GetFileNameWithoutExtension(definition.FilePath.Name);
			}

			foreach (var documentationFile in definition.PropertyGroups
				.ElementsAnyNamespace("DocumentationFile")
				.Where(x => IsDefaultDocumentationFile(x.Value, assemblyName))
				.ToImmutableArray())
			{
				var group = documentationFile.Parent;
				var alreadyGenerating = group.Elements()
					.Any(x => x.Name.LocalName == "GenerateDocumentationFile");
				if (alreadyGenerating)
				{
					documentationFile.Remove();
					continue;
				}

				var generate = new XElement(documentationFile.Name.Namespace + "GenerateDocumentationFile", "true");
				var condition = documentationFile.Attribute("Condition");
				if (condition != null)
				{
					generate.SetAttributeValue("Condition", condition.Value);
				}

				documentationFile.ReplaceWith(generate);
			}

			var removeQueue = definition.PropertyGroups
				.ElementsAnyNamespace("OutputPath")
				.Where(x => IsDefaultLegacyOutputPath(x.Value))
				.ToImmutableArray();

			foreach (var element in removeQueue)
			{
				element.Remove();
			}

			bool IsDefaultLegacyOutputPath(string x) =>
				string.Equals(
					x.Replace('\\', '/'),
					@"bin/$(Configuration)/", StringComparison.OrdinalIgnoreCase);
		}

		private static bool IsDefaultDocumentationFile(string value, string assemblyName)
		{
			var path = value.Trim().Replace('\\', '/');
			var separator = path.LastIndexOf('/');
			if (separator < 0)
			{
				return false;
			}

			var directory = path.Substring(0, separator + 1);
			var fileName = path.Substring(separator + 1);

			if (!DefaultDocumentationDirectories.Contains(directory, StringComparer.OrdinalIgnoreCase))
			{
				return false;
			}

			if (!fileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			var name = fileName.Substring(0, fileName.Length - ".xml".Length);
			return string.Equals(name, "$(AssemblyName)", StringComparison.OrdinalIgnoreCase)
				   || string.Equals(name, "$(TargetName)", StringComparison.OrdinalIgnoreCase)
				   || (!string.IsNullOrEmpty(assemblyName)
					   && string.Equals(name, assemblyName, StringComparison.OrdinalIgnoreCase));
		}
	}
}
