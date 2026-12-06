using System;
using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// The squad order keys, kept per player in the mod's local storage ("Keys.txt", one "Order=Ctrl+Alt+Key" line each;
	/// user plan: Ctrl+Alt+F/H/A/R by default). Key names are the game's MyKeys names (F, H, NumPad1, ...); the client
	/// maps them. A line that doesn't parse keeps that order's default.
	/// </summary>
	public sealed class KeyBindings
	{
		public const string FileName = "Keys.txt";

		public static readonly SquadOrder[] Orders =
		{
			SquadOrder.Follow, SquadOrder.Hold, SquadOrder.Attack, SquadOrder.Regroup, SquadOrder.Mine, SquadOrder.Salvage, SquadOrder.Explore, SquadOrder.Forage,
		};

		private readonly Dictionary<SquadOrder, KeyBinding> m_keys = new Dictionary<SquadOrder, KeyBinding>();

		public KeyBindings()
		{
			m_keys[SquadOrder.Follow] = new KeyBinding(true, true, false, "F");
			m_keys[SquadOrder.Hold] = new KeyBinding(true, true, false, "H");
			m_keys[SquadOrder.Attack] = new KeyBinding(true, true, false, "A");
			m_keys[SquadOrder.Regroup] = new KeyBinding(true, true, false, "R");

			// Field jobs (my call, 2026-11-28): M for mine, G for grind (salvage), E for explore.
			m_keys[SquadOrder.Mine] = new KeyBinding(true, true, false, "M");
			m_keys[SquadOrder.Salvage] = new KeyBinding(true, true, false, "G");
			m_keys[SquadOrder.Explore] = new KeyBinding(true, true, false, "E");

			// My call, 2026-12-05: B for bushes (F is follow).
			m_keys[SquadOrder.Forage] = new KeyBinding(true, true, false, "B");
		}

		/// <summary>Reads the file's lines over the defaults; <paramref name="problems"/> gets one line per bad entry.</summary>
		public static KeyBindings Parse(string text, List<string> problems)
		{
			var keys = new KeyBindings();
			if (string.IsNullOrEmpty(text))
				return keys;
			foreach (var raw in text.Split('\n'))
			{
				string line = raw.Trim();
				if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
					continue;
				int eq = line.IndexOf('=');
				SquadOrder order;
				KeyBinding k;
				if (eq < 0 || !TryOrder(line.Substring(0, eq).Trim(), out order) || !KeyBinding.TryParse(line.Substring(eq + 1), out k))
				{
					if (problems != null)
						problems.Add("Keys.txt: '" + line + "' isn't Order=Ctrl+Alt+Key; that order keeps its default.");
					continue;
				}

				keys.m_keys[order] = k;
			}

			return keys;
		}

		public KeyBinding Of(SquadOrder order)
		{
			KeyBinding k;
			return m_keys.TryGetValue(order, out k) ? k : null;
		}

		public string Write()
		{
			var sb = new StringBuilder();
			sb.Append("# Hired Hands squad order keys: Order=modifiers+key (Ctrl, Alt, Shift; key names as the game's MyKeys).\n");
			foreach (var order in Orders)
				sb.Append(order).Append('=').Append(Of(order)).Append('\n');
			return sb.ToString();
		}

		/// <summary>"Follow Ctrl+Alt+F, Hold Ctrl+Alt+H, ...".</summary>
		public string Describe()
		{
			var parts = new List<string>();
			foreach (var order in Orders)
				parts.Add(order + " " + Of(order));
			return string.Join(", ", parts);
		}

		private static bool TryOrder(string name, out SquadOrder order)
		{
			foreach (var o in Orders)
			{
				if (string.Equals(o.ToString(), name, StringComparison.OrdinalIgnoreCase))
				{
					order = o;
					return true;
				}
			}

			order = SquadOrder.None;
			return false;
		}
	}
}
