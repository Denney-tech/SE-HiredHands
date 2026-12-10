using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// Messages a scenario sends the mod's server through <c>SendModMessage</c> on <see cref="Channel"/>, accepted only
	/// when Settings.xml has <c>ScenarioHooks</c> on. Mod messages never leave the process, so no client can send
	/// them. They reach the same code as a hire and a player's request: "hire" adds a crew member as a paid contract
	/// would, "request" handles a <see cref="Request"/> as if that identity's player had sent it, "newday" starts the next
	/// routine day at once (the payday; Phase 15), "tier-bot" makes one tier spawn from another bot definition (another
	/// mod's, for the mod compatibility scenarios).
	/// </summary>
	public static class TestHooks
	{
		public const long Channel = 2876109;

		public const string HireTag = "hire";

		public const string RequestTag = "request";

		public const string NewDayTag = "newday";

		public const string TierBotTag = "tier-bot";

		public static string Hire(long hirerIdentity, CrewRole role, int tier, string name)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(HireTag).Add(hirerIdentity).Add((int)role).Add(tier).Add(name);
			return sb.ToString();
		}

		public static string AsPlayer(long identityId, Request q)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(RequestTag).Add(identityId).Add(MessageCodec.EncodeRequest(q));
			return sb.ToString();
		}

		public static string NewDay()
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(NewDayTag).Add(0).Add(0);
			return sb.ToString();
		}

		/// <summary>The role's tier <paramref name="tier"/> spawns from bot definition HumanoidBot/<paramref name="botSubtype"/>
		/// from now on (the running settings only; the file is untouched).</summary>
		public static string TierBot(CrewRole role, int tier, string botSubtype)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(TierBotTag).Add((int)role).Add(tier).Add(botSubtype);
			return sb.ToString();
		}

		/// <summary>The fields of a hook message, or null when it isn't one.</summary>
		public static string[] Parse(object payload)
		{
			var text = payload as string;
			if (text == null)
				return null;
			var rows = TextCodec.Parse(text);
			if (rows.Count == 0 || rows[0].Length < 3)
				return null;
			return rows[0][0] == HireTag || rows[0][0] == RequestTag || rows[0][0] == NewDayTag || rows[0][0] == TierBotTag ? rows[0] : null;
		}
	}
}
