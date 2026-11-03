using System;

namespace Project2015To2017
{
	/// <summary>
	/// Result of <see cref="UnsupportedProjectTypes.DetectEntityFramework"/>.
	/// </summary>
	public sealed class EntityFrameworkDetection
	{
		internal static readonly EntityFrameworkDetection None = new EntityFrameworkDetection(false, null, null);

		internal EntityFrameworkDetection(bool blocking, Version version, string evidence)
		{
			this.Blocking = blocking;
			this.Version = version;
			this.Evidence = evidence;
		}

		/// <summary>Whether Entity Framework was found at all.</summary>
		public bool Detected => this.Evidence != null;

		/// <summary>
		/// Whether the conversion is not supported: EF older than 6.3 (or of unknown version) and EDMX models.
		/// EF 6.3+ works with SDK-style projects.
		/// </summary>
		public bool Blocking { get; }

		/// <summary>The EF version, when it could be determined.</summary>
		public Version Version { get; }

		/// <summary>What was detected, for messages; null when nothing was detected.</summary>
		public string Evidence { get; }
	}
}
