using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// Projections crew may weld (user, 2026-11-26). Engineers never weld a projection on their own: a player orders it
	/// with the projector's "Crew: weld projection" checkbox. An order lasts until the projection is finished, removed,
	/// or replaced by another blueprint, so a printer that reloads its blueprint is never welded again silently.
	/// Engineers may prompt for an unordered projection, once per projector per blueprint (<see cref="ShouldPrompt"/>).
	/// </summary>
	public sealed class WeldOrders
	{
		public const string Finished = "finished";
		public const string Removed = "removed";
		public const string Changed = "changed";

		private const string OrderTag = "weld-order";
		private const string PromptedTag = "weld-prompted";

		private readonly Dictionary<long, WeldOrder> m_orders = new Dictionary<long, WeldOrder>();

		/// <summary>The blueprint each projector was last prompted for.</summary>
		private readonly Dictionary<long, string> m_prompted = new Dictionary<long, string>();

		public int Count
		{
			get { return m_orders.Count; }
		}

		public IEnumerable<WeldOrder> All
		{
			get { return m_orders.Values; }
		}

		/// <summary>What identifies a loaded blueprint: its grid's name and block count.</summary>
		public static string Blueprint(string gridName, int totalBlocks)
		{
			return (gridName ?? string.Empty) + " (" + totalBlocks + " blocks)";
		}

		/// <summary>Why the order ends now (<see cref="Finished"/>, <see cref="Removed"/>, <see cref="Changed"/>), or null
		/// while it holds.</summary>
		/// <param name="projecting">Whether the projector exists, works and projects a blueprint.</param>
		/// <param name="remainingBlocks">Projected blocks not yet placed.</param>
		public static string EndReason(WeldOrder order, bool projecting, int remainingBlocks, string blueprint)
		{
			if (!projecting)
				return Removed;
			if (blueprint != order.Blueprint)
				return Changed;
			return remainingBlocks <= 0 ? Finished : null;
		}

		/// <summary>The radio line's text when an order ends, or null.</summary>
		public static string EndText(string reason, string projectorName, string blueprint)
		{
			switch (reason)
			{
				case Finished:
					return "Every block of " + blueprint + " on " + projectorName + " is in place. We'll finish welding what's left.";
				case Removed:
					// Also how a finished projection ends: the projector removes it unless it keeps projections.
					return projectorName + " is no longer projecting " + blueprint + ", so we've stopped building it.";
				case Changed:
					return projectorName + " has a new blueprint. Tick \"Crew: weld projection\" again if you want us to build it.";
				default:
					return null;
			}
		}

		/// <summary>The radio line that offers to build an unordered projection.</summary>
		public static string PromptText(string projectorName, string blueprint)
		{
			return projectorName + " is projecting " + blueprint + ". Tick \"Crew: weld projection\" in its terminal if you want us to build it.";
		}

		/// <summary>The "projection-available" event's detail: projector id, blueprint and projector name.</summary>
		public static string PromptDetail(long projectorId, string blueprint, string projectorName)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(projectorId).Add(blueprint).Add(projectorName);
			return sb.ToString();
		}

		public static bool TryParsePromptDetail(string detail, out long projectorId, out string blueprint, out string projectorName)
		{
			var rows = TextCodec.Parse(detail);
			projectorId = rows.Count == 1 ? TextCodec.ReadLong(rows[0], 0) : 0;
			blueprint = rows.Count == 1 ? TextCodec.Field(rows[0], 1) : string.Empty;
			projectorName = rows.Count == 1 ? TextCodec.Field(rows[0], 2) : string.Empty;
			return projectorId != 0;
		}

		public WeldOrder Get(long projectorId)
		{
			WeldOrder order;
			return m_orders.TryGetValue(projectorId, out order) ? order : null;
		}

		public bool IsOrdered(long projectorId)
		{
			return m_orders.ContainsKey(projectorId);
		}

		public void Set(WeldOrder order)
		{
			m_orders[order.ProjectorId] = order;
			m_prompted[order.ProjectorId] = order.Blueprint; // ordered: no prompt for this blueprint afterwards
		}

		public bool Remove(long projectorId)
		{
			return m_orders.Remove(projectorId);
		}

		/// <summary>True once per projector per blueprint, and never while it is ordered.</summary>
		public bool ShouldPrompt(long projectorId, string blueprint)
		{
			if (projectorId == 0 || m_orders.ContainsKey(projectorId))
				return false;
			string last;
			if (m_prompted.TryGetValue(projectorId, out last) && last == blueprint)
				return false;
			m_prompted[projectorId] = blueprint;
			return true;
		}

		/// <summary>Forgets a projector that no longer exists.</summary>
		public void Forget(long projectorId)
		{
			m_orders.Remove(projectorId);
			m_prompted.Remove(projectorId);
		}

		public string WriteAll()
		{
			var sb = new StringBuilder();
			foreach (var o in m_orders.Values)
				TextCodec.Line(sb).Add(OrderTag).Add(o.ProjectorId).Add(o.OrderedBy).Add(o.Blueprint).End();
			foreach (var kv in m_prompted)
				TextCodec.Line(sb).Add(PromptedTag).Add(kv.Key).Add(kv.Value).End();
			return sb.ToString();
		}

		/// <summary>Reads what <see cref="WriteAll"/> wrote, ignoring other lines.</summary>
		public void ReadAll(string text)
		{
			m_orders.Clear();
			m_prompted.Clear();
			foreach (var row in TextCodec.Parse(text))
			{
				long id = TextCodec.ReadLong(row, 1);
				if (id == 0)
					continue;
				switch (TextCodec.Field(row, 0))
				{
					case OrderTag:
						m_orders[id] = new WeldOrder { ProjectorId = id, OrderedBy = TextCodec.ReadLong(row, 2), Blueprint = TextCodec.Field(row, 3) };
						break;
					case PromptedTag:
						m_prompted[id] = TextCodec.Field(row, 2);
						break;
				}
			}
		}
	}
}
