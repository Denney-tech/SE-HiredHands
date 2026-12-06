namespace HiredHands.Core
{
	/// <summary>
	/// Names and switches for crew radio lines. The lines themselves are data (<see cref="RadioLineFile"/>): this mod's
	/// own Data/HiredHands/RadioLines.xml holds one set per role (user, 2026-11-26), gendered sets (user, 2026-11-27), and
	/// any mod or the world can add more (<see cref="RadioCatalog"/>).
	/// </summary>
	public static class RadioLines
	{
		/// <summary>Where the server looks in every loaded mod.</summary>
		public const string ModFilePath = "Data/HiredHands/RadioLines.xml";

		/// <summary>Where the server looks in the world's storage folder (next to Settings.xml).</summary>
		public const string WorldFile = "RadioLines.xml";

		/// <summary>The same report from the same crew member goes out at most once a minute.</summary>
		public const int WorkCooldownSeconds = 60;

		public const string Greeted = "greeted";

		public const string Banter = "banter";

		/// <summary>Whether this world's settings let crew say this kind of line.</summary>
		public static bool IsOn(Settings settings, RadioKind kind)
		{
			switch (kind)
			{
				case RadioKind.Greeting:
					return settings.ChatGreetings;
				case RadioKind.Banter:
					return settings.ChatBanter;
				case RadioKind.WorkReport:
					return settings.ChatWorkReports;
				default:
					return false;
			}
		}
	}
}
