using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// The tool a tier carries (mod compatibility, 2026-12-09): the one Settings.xml names, so a modded tool works by
	/// naming it there. One that isn't loaded (its mod was removed) falls back to a loaded tool of the same kind at the
	/// tier's place by SpeedMultiplier: the first tier the slowest, the last the fastest.
	/// </summary>
	public static class ToolChoice
	{
		/// <summary>The tool for tier <paramref name="tier"/> of <paramref name="tiers"/>: <paramref name="wanted"/> when
		/// loaded, else the fallback of <paramref name="kind"/>. Null: no tool of that kind is loaded.</summary>
		public static string Pick(string wanted, string kind, int tier, int tiers, IEnumerable<ToolCandidate> loaded)
		{
			var same = new List<ToolCandidate>();
			foreach (var c in loaded)
			{
				if (c == null)
					continue;
				if (c.Subtype == wanted)
					return c.Subtype;
				if (c.Kind == kind)
					same.Add(c);
			}

			if (same.Count == 0)
				return null;
			same.Sort((x, y) =>
			{
				int bySpeed = x.Speed.CompareTo(y.Speed);
				return bySpeed != 0 ? bySpeed : string.CompareOrdinal(x.Subtype, y.Subtype);
			});
			int place = tiers <= 1 ? 0 : (int)Math.Round((double)Math.Max(0, Math.Min(tier, tiers - 1)) * (same.Count - 1) / (tiers - 1));
			return same[place].Subtype;
		}

		/// <summary>The kind of a vanilla tool by its subtype (WelderItem, AngleGrinder2Item, HandDrill4Item): the
		/// hand-item type the game gives it, for a default tool that isn't loaded (disabled by a mod). Empty for others.</summary>
		public static string VanillaKind(string subtype)
		{
			string s = subtype ?? string.Empty;
			if (s.StartsWith("Welder", StringComparison.Ordinal))
				return "Welder";
			if (s.StartsWith("AngleGrinder", StringComparison.Ordinal))
				return "AngleGrinder";
			if (s.StartsWith("HandDrill", StringComparison.Ordinal))
				return "HandDrill";
			return string.Empty;
		}

		/// <summary>The kind of a loaded tool; empty when it isn't loaded.</summary>
		public static string KindOf(string subtype, IEnumerable<ToolCandidate> loaded)
		{
			foreach (var c in loaded)
			{
				if (c != null && c.Subtype == subtype)
					return c.Kind;
			}

			return string.Empty;
		}
	}
}
