using System;
using System.Collections.Generic;
using System.Text;

namespace Project2015To2017
{
	public static partial class Extensions
	{
		/// <summary>
		/// Decodes MSBuild escaping (<c>%XX</c>, two hex digits, e.g. <c>%28</c> for <c>(</c>) as found in item
		/// <c>Include</c>/<c>Update</c>/<c>Remove</c> values. A <c>%</c> that is not followed by two hex digits is kept
		/// literally. Consecutive escapes are decoded as UTF-8 bytes; an invalid sequence is kept as written.
		/// </summary>
		public static string UnescapeMSBuild(this string value)
		{
			if (string.IsNullOrEmpty(value) || value.IndexOf('%') < 0)
				return value;

			var result = new StringBuilder(value.Length);
			var i = 0;
			while (i < value.Length)
			{
				if (!TryReadEscape(value, i, out _))
				{
					result.Append(value[i]);
					i++;
					continue;
				}

				var start = i;
				var bytes = new List<byte>();
				while (TryReadEscape(value, i, out var b))
				{
					bytes.Add(b);
					i += 3;
				}

				try
				{
					result.Append(new UTF8Encoding(false, true).GetString(bytes.ToArray()));
				}
				catch (ArgumentException)
				{
					result.Append(value, start, i - start);
				}
			}

			return result.ToString();
		}

		/// <summary>
		/// Escapes the characters that MSBuild would otherwise interpret in an item specification built from a real
		/// file name: <c>%</c> (escape introducer) and <c>;</c> (item separator).
		/// </summary>
		public static string EscapeMSBuild(this string value)
		{
			return string.IsNullOrEmpty(value)
				? value
				: value.Replace("%", "%25").Replace(";", "%3B");
		}

		private static bool TryReadEscape(string value, int index, out byte result)
		{
			result = 0;
			if (index + 2 >= value.Length || value[index] != '%')
				return false;

			var high = HexValue(value[index + 1]);
			var low = HexValue(value[index + 2]);
			if (high < 0 || low < 0)
				return false;

			result = (byte)((high << 4) | low);
			return true;
		}

		private static int HexValue(char c)
		{
			if (c >= '0' && c <= '9') return c - '0';
			if (c >= 'a' && c <= 'f') return c - 'a' + 10;
			if (c >= 'A' && c <= 'F') return c - 'A' + 10;
			return -1;
		}
	}
}
