using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Picks the role and tier of a new hiring offer: a role by its OfferWeight among the enabled ones (roles that need
	/// the server plugin only while it runs), then a tier by its OfferWeight within the role.
	/// </summary>
	public static class OfferPicker
	{
		/// <summary>False when nothing may be offered. <paramref name="roll1"/> and <paramref name="roll2"/> are in [0,1).</summary>
		public static bool TryPick(Settings settings, bool pluginReady, double roll1, double roll2, out CrewRole role, out int tier)
		{
			role = CrewRole.Security;
			tier = 0;
			var roles = new List<CrewRole>();
			var weights = new List<int>();
			for (int i = 0; i < CrewRoles.Count; i++)
			{
				var r = (CrewRole)i;
				var rs = settings.Role(r);
				if (!rs.Enabled || rs.OfferWeight <= 0 || (CrewRoles.NeedsPlugin(r) && !pluginReady) || TotalWeight(rs.Tiers) <= 0)
					continue;
				roles.Add(r);
				weights.Add(rs.OfferWeight);
			}

			int pick = Pick(weights, roll1);
			if (pick < 0)
				return false;
			role = roles[pick];
			var tierWeights = new List<int>();
			foreach (var t in settings.Role(role).Tiers)
				tierWeights.Add(Math.Max(0, t.OfferWeight));
			tier = Pick(tierWeights, roll2);
			return tier >= 0;
		}

		private static int TotalWeight(List<TierSettings> tiers)
		{
			int total = 0;
			foreach (var t in tiers)
				total += Math.Max(0, t.OfferWeight);
			return total;
		}

		/// <summary>The index whose share of the total weight <paramref name="roll"/> falls in; -1 when all are 0.</summary>
		private static int Pick(List<int> weights, double roll)
		{
			long total = 0;
			foreach (int w in weights)
				total += w;
			if (total <= 0)
				return -1;
			double at = Math.Max(0, Math.Min(0.999999999, roll)) * total;
			long sum = 0;
			for (int i = 0; i < weights.Count; i++)
			{
				sum += weights[i];
				if (at < sum)
					return i;
			}

			return weights.Count - 1;
		}
	}
}
