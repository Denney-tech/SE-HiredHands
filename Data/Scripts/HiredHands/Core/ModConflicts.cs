namespace HiredHands.Core
{
	/// <summary>Mods crew aren't supported under (mod compatibility, user 2026-12-09: warn, don't support).</summary>
	public static class ModConflicts
	{
		/// <summary>Daily Needs Survival Kit: it keeps needs per Steam id, so every bot shares one record (id 0) that
		/// resets constantly, and its fatigue toggles helmets and can kill outright.</summary>
		public const ulong DailyNeeds = 1608841667;

		public const string DailyNeedsWarning = "Hired Hands: Daily Needs Survival Kit is loaded. It keeps needs per Steam id, so all bots share one record, and its fatigue toggles helmets and can kill outright. Crew aren't supported under it.";
	}
}
