using System;

namespace HiredHands.Core
{
	/// <summary>
	/// The game's two rules that remove bots far from players, and the redeploy range that must stay inside them.
	/// <list type="bullet">
	/// <item>Distant bots (MyEnvironmentBotSpawningSystem.RemoveDistantBots): every 120 s of play, any bot more than
	/// 400 m from every player who controls something, anywhere; every bot when nobody is.</item>
	/// <item>Fauna cleanup (MySpaceFaunaComponent): near a planet with fauna, any bot more than 1 km from all such
	/// players, only while there is one.</item>
	/// </list>
	/// The server plugin can move both (its BotRemovalRangeMeters; fauna stays 600 m further out) and reports its
	/// range in the handshake. Without the plugin the game's 400 m applies.
	/// </summary>
	public static class BotRemoval
	{
		/// <summary>The game's distant-bot range (MyEnvironmentBotSpawningSystem.BOT_DESPAWN_DISTANCE).</summary>
		public const int GameRangeMeters = 400;

		/// <summary>Fauna cleanup reaches this much further than the distant-bot range (the game's 1 km = 400 + 600).</summary>
		public const int FaunaExtraMeters = 600;

		public const int MinRangeMeters = 100;
		public const int MaxRangeMeters = 20000;

		/// <summary>The 100 m squad leash plus 50 m, so a player at the edge can't make crew appear and vanish in a loop.</summary>
		public const int RedeployMarginMeters = 150;

		public static int Clamp(int rangeMeters)
		{
			return Math.Max(MinRangeMeters, Math.Min(MaxRangeMeters, rangeMeters));
		}

		public static int FaunaRange(int rangeMeters)
		{
			return Clamp(rangeMeters) + FaunaExtraMeters;
		}

		/// <summary>The largest redeploy range that keeps redeployed crew inside the removal range.</summary>
		public static int RedeployCap(int removalRangeMeters)
		{
			return Math.Max(Settings.MinRedeployRangeMeters, Clamp(removalRangeMeters) - RedeployMarginMeters);
		}

		/// <summary>The redeploy range in effect: the setting, capped by the removal range.</summary>
		public static int EffectiveRedeployRange(int settingMeters, int removalRangeMeters)
		{
			return Math.Min(settingMeters, RedeployCap(removalRangeMeters));
		}
	}
}
