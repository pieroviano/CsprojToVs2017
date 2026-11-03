using System.Collections.Generic;

namespace Project2015To2017.Reading
{
	/// <summary>
	///
	/// </summary>
	internal static partial class ConditionEvaluator
	{
		private static readonly Dictionary<string, ConditionEvaluationStateImpl> Cache = new Dictionary<string, ConditionEvaluationStateImpl>();

		private static readonly object CacheLock = new object();

		// Conversions can run concurrently (e.g. parallel tests, servers), so access to the shared cache is serialized.
		private static bool TryGetCachedOrCreateState(string condition, out ConditionEvaluationStateImpl state)
		{
			lock (CacheLock)
			{
				if (Cache.TryGetValue(condition, out state))
				{
					return true;
				}

				state = new ConditionEvaluationStateImpl(condition);

				Cache.Add(condition, state);

				return false;
			}
		}
	}
}