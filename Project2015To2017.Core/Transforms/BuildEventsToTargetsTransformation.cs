using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Project2015To2017.Definition;

namespace Project2015To2017.Transforms
{
	/// <summary>
	/// Moves the legacy <c>PreBuildEvent</c> / <c>PostBuildEvent</c> properties out of the property groups
	/// and into SDK-style <c>Target</c> elements that run an <c>Exec</c> task. Macros such as
	/// <c>$(ProjectDir)</c> are not defined while the properties are evaluated before the SDK targets, so
	/// the property form silently breaks in SDK-style projects.
	/// Empty events are dropped, the original property is always removed (so the event exists exactly once),
	/// and conditions of the property or of its group are carried over to the target.
	/// </summary>
	public sealed class BuildEventsToTargetsTransformation
		: ITransformationWithTargetMoment, ILegacyOnlyProjectTransformation
	{
		private static readonly (string property, string targetName, string hookAttribute, string hookTarget)[] Events =
		{
			("PreBuildEvent", "PreBuild", "BeforeTargets", "PreBuildEvent"),
			("PostBuildEvent", "PostBuild", "AfterTargets", "PostBuildEvent"),
		};

		public void Transform(Project project)
		{
			var newTargets = new List<XElement>();
			var usedNames = new HashSet<string>(
				(project.Targets ?? new XElement[0]).Select(x => x.Attribute("Name")?.Value).Where(x => x != null));

			foreach (var (property, targetName, hookAttribute, hookTarget) in Events)
			{
				var found = project.PropertyGroups
					.SelectMany(group => group.Elements().Where(e => e.Name.LocalName == property))
					.Select(e => (element: e, condition: CombinedCondition(e), command: e.Value.Trim()))
					.ToList();

				if (found.Count == 0)
				{
					continue;
				}

				foreach (var item in found)
				{
					item.element.Remove();
				}

				// MSBuild semantics: the last evaluated assignment wins, so an unconditional event is
				// overridden by every conditional one that follows it, and replaces every one before it.
				var lastUnconditional = found.FindLastIndex(x => x.condition == null);
				var conditional = found
					.Skip(lastUnconditional + 1)
					.Where(x => x.condition != null)
					.GroupBy(x => x.condition)
					.Select(g => g.Last())
					.ToList();

				var emitted = new List<(string condition, string command)>();
				if (lastUnconditional >= 0 && found[lastUnconditional].command.Length > 0)
				{
					var condition = conditional.Count == 0
						? null
						: string.Join(" and ", conditional.Select(x => $"!({x.condition})"));
					emitted.Add((condition, found[lastUnconditional].command));
				}

				emitted.AddRange(conditional.Where(x => x.command.Length > 0).Select(x => (x.condition, x.command)));

				foreach (var (condition, command) in emitted)
				{
					var name = targetName;
					for (var suffix = 2; !usedNames.Add(name); suffix++)
					{
						name = targetName + suffix;
					}

					var target = new XElement(project.XmlNamespace + "Target",
						new XAttribute("Name", name),
						new XAttribute(hookAttribute, hookTarget));
					if (condition != null)
					{
						target.SetAttributeValue("Condition", condition);
					}

					target.Add(new XElement(project.XmlNamespace + "Exec", new XAttribute("Command", command)));
					newTargets.Add(target);
				}
			}

			// The events are now part of the project as targets; a second pass has nothing left to move.
			project.BuildEvents = new XElement[0];

			if (newTargets.Count > 0)
			{
				project.Targets = (project.Targets ?? new XElement[0]).Concat(newTargets).ToArray();
			}
		}

		private static string CombinedCondition(XElement property)
		{
			var conditions = new List<string>();
			for (var element = property; element != null; element = element.Parent)
			{
				var condition = element.Attribute("Condition")?.Value.Trim();
				if (!string.IsNullOrEmpty(condition))
				{
					conditions.Add(condition);
				}
			}

			conditions.Reverse();
			switch (conditions.Count)
			{
				case 0:
					return null;
				case 1:
					return conditions[0];
				default:
					return string.Join(" and ", conditions.Select(x => $"({x})"));
			}
		}

		public TargetTransformationExecutionMoment ExecutionMoment =>
			TargetTransformationExecutionMoment.Late;
	}
}
