using System;
using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>A hiring contract the mod posted at an NPC station and has not seen taken yet.</summary>
	public class Offer
	{
		public const string Tag = "O";

		public long ContractId;
		public long StationId;
		public string StationName = string.Empty;
		public string Name = string.Empty;
		public int Price;
		public CrewRole Role;

		/// <summary>Index into the role's tiers in Settings.xml, and the tier's name when offered (the text keeps it
		/// if the settings change).</summary>
		public int Tier;
		public string TierName = string.Empty;

		/// <summary>The share of the price the fee was set at when posted (<see cref="Payroll.FeePercent"/>; 100 without
		/// wages, and for offers saved before Phase 15): an open offer posted under another rule is replaced.</summary>
		public int FeePercent = 100;

		public static string WriteAll(IEnumerable<Offer> offers)
		{
			var sb = new StringBuilder();
			foreach (var o in offers)
			{
				TextCodec.Line(sb).Add(Tag).Add(o.ContractId).Add(o.StationId).Add(o.StationName).Add(o.Name).Add(o.Price)
					.Add((int)o.Role).Add(o.Tier).Add(o.TierName).Add(o.FeePercent).End();
			}

			return sb.ToString();
		}

		public static List<Offer> ReadAll(string text)
		{
			var list = new List<Offer>();
			foreach (var row in TextCodec.Parse(text))
			{
				if (row[0] != Tag)
					continue;
				var o = new Offer
				{
					ContractId = TextCodec.ReadLong(row, 1),
					StationId = TextCodec.ReadLong(row, 2),
					StationName = TextCodec.Field(row, 3),
					Name = TextCodec.Field(row, 4),
					Price = TextCodec.ReadInt(row, 5),
					Role = CrewRoles.FromInt(TextCodec.ReadInt(row, 6)),
					Tier = Math.Max(0, TextCodec.ReadInt(row, 7)),
					TierName = TextCodec.Field(row, 8),
					FeePercent = row.Length > 9 ? TextCodec.ReadInt(row, 9) : 100,
				};
				if (o.ContractId != 0)
					list.Add(o);
			}

			return list;
		}

		/// <summary>The contract's title: the name, tier and role, as "Vera Holt, Veteran Mercenary".</summary>
		public string Title()
		{
			return Name + ", " + (string.IsNullOrEmpty(TierName) ? string.Empty : TierName + " ") + CrewRoles.DisplayName(Role);
		}

		public string Description()
		{
			return Title() + " offers their services: " + CrewRoles.Duty(Role) + ".\n" +
				   "Fee: " + Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) +
				   " SC, held as collateral when you accept and charged when the contract completes a moment later.\n" +
				   "They join your faction at once. Assign them with the Crew button on a medical room or survival kit.";
		}
	}
}
