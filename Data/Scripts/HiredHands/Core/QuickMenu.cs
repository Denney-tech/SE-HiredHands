using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>An entry of the quick menu a player gets by pressing Use on a crew member.</summary>
	public enum QuickAction
	{
		FollowMe = 0,
		WaitHere = 1,
		TakeIntoSquad = 2,
		StandDown = 3,
		OpenScreen = 4,
	}

	/// <summary>
	/// The quick menu (user, 2026-12-06): Use on a crew member shows a small menu at it. A member of the player's
	/// squad offers Follow me, Wait here and Stand down; another crew member Take into my squad when the server allows
	/// it. Every crew member offers the full crew screen. Each entry sends a request the crew screen or chat already
	/// sends, so the server checks it as it does those.
	/// </summary>
	public static class QuickMenu
	{
		/// <summary>How far away Use reaches a character (the game's <c>IMyUseObject.InteractiveDistance</c> for one),
		/// with room for the two ends' positions differing a little.</summary>
		public const double ReachMeters = 6;

		public static List<QuickAction> Entries(CrewContact c)
		{
			var list = new List<QuickAction>();
			if (c == null || string.IsNullOrEmpty(c.CrewId))
				return list;
			if (c.InMySquad)
			{
				list.Add(QuickAction.FollowMe);
				list.Add(QuickAction.WaitHere);
				list.Add(QuickAction.StandDown);
			}
			else if (c.CanJoin)
			{
				list.Add(QuickAction.TakeIntoSquad);
			}

			list.Add(QuickAction.OpenScreen);
			return list;
		}

		public static string Label(QuickAction a)
		{
			switch (a)
			{
				case QuickAction.FollowMe: return "Follow me";
				case QuickAction.WaitHere: return "Wait here";
				case QuickAction.TakeIntoSquad: return "Take into my squad";
				case QuickAction.StandDown: return "Stand down";
				default: return "Open crew screen";
			}
		}

		/// <summary>The request an entry sends. Follow me and Wait here are squad orders, as by key; Open crew screen
		/// asks for the roster in the context of the crew member's post (the client opens the screen too).</summary>
		public static Request RequestFor(QuickAction a, CrewContact c)
		{
			switch (a)
			{
				case QuickAction.FollowMe: return new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Follow };
				case QuickAction.WaitHere: return new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Hold };
				case QuickAction.TakeIntoSquad: return new Request { Kind = RequestKind.JoinSquad, CrewId = c.CrewId };
				case QuickAction.StandDown: return new Request { Kind = RequestKind.StandDown, CrewId = c.CrewId };
				default: return new Request { Kind = RequestKind.RosterQuery, BlockId = c.PostId };
			}
		}
	}
}
