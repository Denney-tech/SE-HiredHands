using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Which kit an item is, from its definition (mod compatibility, 2026-12-09), so modded kits count wherever the
	/// vanilla ones do: a consumable by its main benefit, a bottle by the gas it stores. Food stays a meal unless another
	/// benefit is <see cref="Dominance"/> times its food: Clang Cola (health 5%, food 3%) is a drink, Aloe's tablets
	/// (radiation -112%, food 15%) are a radiation kit.
	/// </summary>
	public static class KitKinds
	{
		/// <summary>How many times its food another benefit must be before a food counts as a kit.</summary>
		public const double Dominance = 3;

		public const string Oxygen = "Oxygen";

		public const string Hydrogen = "Hydrogen";

		/// <summary>The kit a consumable is; null for one that does no good (raw meat, expired slop).</summary>
		public static KitItem? Of(ItemEffect e)
		{
			if (e == null)
				return null;
			double health = Math.Max(e.Health, 0);
			double energy = Math.Max(e.Energy, 0);
			double radiation = Math.Max(-e.Radiation, 0) + Math.Max(e.Immunity, 0);
			KitItem kit = KitItem.Medkit;
			double best = health;
			if (energy > best)
			{
				kit = KitItem.Powerkit;
				best = energy;
			}

			if (radiation > best)
			{
				kit = KitItem.RadiationKit;
				best = radiation;
			}

			if (e.Feeds > 0 && best < Dominance * e.Feeds)
				return KitItem.Meal;
			return best > 0 ? kit : (KitItem?)null;
		}

		/// <summary>Whether a kit is a bottle.</summary>
		public static bool IsBottle(KitItem kind)
		{
			return kind == KitItem.OxygenBottle || kind == KitItem.HydrogenBottle;
		}

		/// <summary>The gas a bottle kit holds: oxygen, or the suit's jetpack fuel (hydrogen unless a mod's suit burns
		/// another gas). Null for the other kits.</summary>
		public static string Gas(KitItem kind, string fuelGas)
		{
			if (kind == KitItem.OxygenBottle)
				return Oxygen;
			if (kind == KitItem.HydrogenBottle)
				return string.IsNullOrEmpty(fuelGas) ? Hydrogen : fuelGas;
			return null;
		}

		/// <summary>Whether a loaded item is of a kit's kind (a meal must not hurt).</summary>
		public static bool Is(KitItem kind, KitCandidate c, string fuelGas)
		{
			if (c == null)
				return false;
			if (IsBottle(kind))
				return c.Gas != null && c.Gas == Gas(kind, fuelGas);
			if (c.Effect == null || Of(c.Effect) != kind)
				return false;
			return kind != KitItem.Meal || !c.Effect.Hurts;
		}

		/// <summary>
		/// The item to stock, buy or order for a kit (not meals, which <see cref="Consumables.Meal"/> picks): the vanilla
		/// item when loaded, so nothing changes in an unmodded world; else the one that does most per litre. Null: none
		/// loaded.
		/// </summary>
		public static string Pick(KitItem kind, IEnumerable<KitCandidate> loaded, string fuelGas)
		{
			var ranked = Ranked(kind, loaded, fuelGas);
			return ranked.Count == 0 ? null : ranked[0];
		}

		/// <summary>Every loaded item of a kit's kind, best first (<see cref="Pick"/>'s order): to buy or order
		/// whichever a station has.</summary>
		public static List<string> Ranked(KitItem kind, IEnumerable<KitCandidate> loaded, string fuelGas)
		{
			var items = new List<KitCandidate>();
			foreach (var c in loaded)
			{
				if (Is(kind, c, fuelGas))
					items.Add(c);
			}

			items.Sort((x, y) =>
			{
				if (x.Vanilla != y.Vanilla)
					return x.Vanilla ? -1 : 1;
				int byValue = Value(kind, y).CompareTo(Value(kind, x));
				return byValue != 0 ? byValue : string.CompareOrdinal(x.Id, y.Id);
			});
			var ids = new List<string>();
			foreach (var c in items)
				ids.Add(c.Id);
			return ids;
		}

		/// <summary>What an item does for its kit's need per litre (a bottle: its capacity per litre).</summary>
		private static double Value(KitItem kind, KitCandidate c)
		{
			double worth = IsBottle(kind) ? c.Capacity : Consumables.Gain(c.Effect, Provisions.For(kind));
			return worth / Math.Max(c.Volume, 0.001);
		}
	}
}
