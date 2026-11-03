using System.Text;

namespace Project2015To2017
{
	/// <summary>
	/// Makes legacy code pages (Windows-1252, ...) available on .NET Core / .NET 5+, where only the Unicode
	/// encodings are built in. Legacy project and solution files commonly declare
	/// <c>encoding="Windows-1252"</c> in their XML declaration, which fails to parse otherwise.
	/// </summary>
	internal static class EncodingSupport
	{
		private static readonly object Sync = new object();
		private static bool registered;

		/// <summary>Registers the code pages provider once per process; safe to call repeatedly.</summary>
		internal static void EnsureRegistered()
		{
			if (registered)
				return;

			lock (Sync)
			{
				if (registered)
					return;

				Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
				registered = true;
			}
		}
	}
}
