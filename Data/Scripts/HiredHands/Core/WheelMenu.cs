using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// The command wheel (user, 2026-12-06): hold the wheel key (mouse button 5 by default), move the mouse towards an
	/// order and let go. It holds the squad orders, getting out of vehicles and standing the squad down, in place of
	/// remembering their keys or typing them.
	/// </summary>
	public static class WheelMenu
	{
		private static readonly List<WheelEntry> s_entries = new List<WheelEntry>
		{
			Order("Follow", SquadOrder.Follow),
			Order("Hold", SquadOrder.Hold),
			Order("Attack", SquadOrder.Attack),
			Order("Regroup", SquadOrder.Regroup),
			Order("Mine", SquadOrder.Mine),
			Order("Salvage", SquadOrder.Salvage),
			Order("Explore", SquadOrder.Explore),
			Order("Forage", SquadOrder.Forage),
			new WheelEntry { Label = "Disembark", Action = WheelAction.Disembark },
			new WheelEntry { Label = "Stand down", Action = WheelAction.StandDown },
		};

		/// <summary>The slices, clockwise from the top.</summary>
		public static IList<WheelEntry> Entries
		{
			get { return s_entries.AsReadOnly(); }
		}

		/// <summary>The request a slice other than an order sends (an order goes through the squad input, which aims
		/// it); null for an order.</summary>
		public static Request RequestFor(WheelEntry e)
		{
			if (e == null)
				return null;
			switch (e.Action)
			{
				case WheelAction.StandDown: return new Request { Kind = RequestKind.StandDown };
				case WheelAction.Disembark: return new Request { Kind = RequestKind.Disembark };
				default: return null;
			}
		}

		private static WheelEntry Order(string label, SquadOrder order)
		{
			return new WheelEntry { Label = label, Action = WheelAction.Order, Order = order };
		}
	}
}
