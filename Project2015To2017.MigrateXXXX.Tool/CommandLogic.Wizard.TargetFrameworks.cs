using System;
using System.Collections.Generic;
using System.Linq;
using Serilog;

namespace Project2015To2017.Migrate2017.Tool
{
	public partial class CommandLogic
	{
		/// <summary>
		/// Reads one line of free text for a wizard question; null or blank means "no answer".
		/// Replaceable so that the wizard can be driven without a console.
		/// </summary>
		public static Func<string, string> AskText = DefaultAskText;

		private static string DefaultAskText(string question)
		{
			Console.Out.Flush();
			Console.Write(question + " ");
			Console.Out.Flush();
			return Console.ReadLine();
		}

		/// <summary>Splits a comma/space/semicolon separated list of target frameworks; blank gives an empty list.</summary>
		public static IReadOnlyList<string> ParseTargetFrameworkAnswer(string answer) =>
			(answer ?? string.Empty)
			.Split(new[] {',', ' ', ';'}, StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => x.Length > 0)
			.ToArray();

		/// <summary>
		/// Wizard question (#275): whether to replace the target frameworks of the migrated projects.
		/// A blank answer keeps <paramref name="current"/>, which is the value of the target-frameworks option, if any.
		/// </summary>
		private static IReadOnlyList<string> WizardAskTargetFrameworks(IReadOnlyList<string> current)
		{
			var hasCurrent = current != null && current.Count > 0;
			Log.Information(hasCurrent
				? "Projects will be migrated to the target frameworks {Current}."
				: "Projects will be migrated to the target frameworks detected in each project.", hasCurrent ? string.Join(";", current) : null);
			var answer = ParseTargetFrameworkAnswer(AskText(
				"Enter the target frameworks to use instead (comma or space separated, e.g. net48 netstandard2.1), or leave blank to keep the current ones:"));
			return answer.Count > 0 ? answer : current;
		}
	}
}
