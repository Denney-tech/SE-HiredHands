using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Definitions;
using Sandbox.Game.Components;
using Sandbox.Game.Entities;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.Utils;
using MyInventoryItem = VRage.Game.ModAPI.Ingame.MyInventoryItem;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// A crew body's needs as the mod sees them without the plugin (Phase 11, user 2026-11-28: crew are like players
	/// with or without it): its levels from the stat component, suit and definition, the items it carries, and using
	/// one the player's way (the inventory's own consume call, which applies the effects and refuses while one works).
	/// </summary>
	internal static class CrewBody
	{
		private static readonly MyStringHash HealthStat = MyStringHash.GetOrCompute("Health");

		private static readonly MyStringHash FoodStat = MyStringHash.GetOrCompute("Food");

		private static readonly MyStringHash RadiationStat = MyStringHash.GetOrCompute("Radiation");

		private static readonly MyStringHash ImmunityStat = MyStringHash.GetOrCompute("RadiationImmunity");

		private static readonly MyStringHash EnergyStat = MyStringHash.GetOrCompute("BatteryCharge");

		private static readonly MyDefinitionId OxygenId = new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), "Oxygen");

		private static readonly MyDefinitionId HydrogenId = new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), "Hydrogen");

		private static readonly MyDefinitionId OxygenBottle = new MyDefinitionId(typeof(MyObjectBuilder_OxygenContainerObject), "OxygenBottle");

		private static readonly MyDefinitionId HydrogenBottle = new MyDefinitionId(typeof(MyObjectBuilder_GasContainerObject), "HydrogenBottle");

		public static SurvivalWorld World()
		{
			var s = MyAPIGateway.Session.SessionSettings;
			return new SurvivalWorld { Oxygen = s.EnableOxygen, Jetpack = s.EnableJetpack, FoodRate = s.FoodConsumptionRate, Radiation = s.EnableRadiation };
		}

		/// <summary>What the body's own definition gives it (another mod's character keeps its own needs).</summary>
		public static SuitTraits Traits(IMyCharacter c)
		{
			var d = c.Definition as MyCharacterDefinition;
			var stats = Stats(c);
			MyEntityStat stat;
			var fuel = d != null && d.Jetpack != null && d.Jetpack.ThrustProperties != null ? d.Jetpack.ThrustProperties.FuelConverter : null;
			return new SuitTraits
			{
				UsesOxygen = d != null && d.OxygenConsumption > 0 && HasTank(d, OxygenId),
				HydrogenJetpack = fuel != null && (MyDefinitionId)fuel.FuelId == HydrogenId && HasTank(d, HydrogenId),
				HasFood = stats != null && stats.TryGetStat(FoodStat, out stat),
				HasRadiation = stats != null && stats.TryGetStat(RadiationStat, out stat),
				UnlimitedEnergy = d == null || d.UnlimitedSuitEnergy,
			};
		}

		/// <summary>The body's levels as shares; <see cref="Vitals.None"/> for what it lacks.</summary>
		public static Vitals Read(IMyCharacter c)
		{
			var suit = Traits(c);
			return new Vitals
			{
				Health = Share(c, HealthStat),
				Energy = suit.UnlimitedEnergy ? Vitals.None : c.SuitEnergyLevel,
				Oxygen = suit.UsesOxygen ? c.GetSuitGasFillLevel(OxygenId) : Vitals.None,
				Hydrogen = suit.HydrogenJetpack ? c.GetSuitGasFillLevel(HydrogenId) : Vitals.None,
				Food = Share(c, FoodStat),
				Radiation = Share(c, RadiationStat),
				Immunity = Share(c, ImmunityStat),
			};
		}

		/// <summary>Gives a new body the stat levels its record kept. Energy and gas need the plugin: the mod can't set
		/// them, so a body spawned without it starts with the suit's own.</summary>
		public static void Apply(IMyCharacter c, Vitals v)
		{
			if (c == null || v == null || v.IsEmpty)
				return;
			SetShare(c, HealthStat, v.Health >= 0 ? Math.Max(v.Health, 0.01) : v.Health);
			SetShare(c, FoodStat, v.Food);
			SetShare(c, RadiationStat, v.Radiation);
			SetShare(c, ImmunityStat, v.Immunity);
		}

		/// <summary>Free recovery: health regenerating in breathable air up to past the threshold (the game's own
		/// regeneration effect is on now and reaches it).</summary>
		public static bool Regenerates(IMyCharacter c, double healthThreshold)
		{
			var stats = Stats(c);
			MySpaceStatEffect script;
			MyEntityStat health;
			if (stats == null || !stats.TryGetScript(out script) || script.GetAutoHealingEffect() == null || !stats.TryGetStat(HealthStat, out health) || health.MaxValue <= 0)
				return false;
			return MySpaceStatEffect.MAX_REGEN_HEALTH_RATIO * 100f / health.MaxValue >= healthThreshold;
		}

		/// <summary>Whether a consumable's effect still works on the body (the regeneration of breathable air aside):
		/// the game refuses a new item until it ends.</summary>
		public static bool EffectWorking(IMyCharacter c)
		{
			var stats = Stats(c);
			if (stats == null)
				return true;
			List<MyEntityStatRegenEffect> ignored = null;
			MySpaceStatEffect script;
			if (stats.TryGetScript(out script) && script.GetAutoHealingEffect() != null)
				ignored = new List<MyEntityStatRegenEffect> { script.GetAutoHealingEffect() };
			return stats.HasAnyComsumableEffect(ignored);
		}

		/// <summary>The consumables the body carries, one entry per kind.</summary>
		public static List<ItemEffect> Carried(IMyCharacter c)
		{
			var list = new List<ItemEffect>();
			var inventory = c.GetInventory();
			if (inventory == null)
				return list;
			var seen = new HashSet<MyDefinitionId>();
			foreach (var item in Items(inventory))
			{
				MyDefinitionId id = item.Type;
				if (id.TypeId == typeof(MyObjectBuilder_ConsumableItem) && seen.Add(id))
					list.Add(EffectOf(id));
			}

			return list;
		}

		/// <summary>Uses one of an item the player's way. True when the game took it (it refuses while an effect works,
		/// the suit battery's included, which only the count shows here).</summary>
		public static bool Use(IMyCharacter c, ItemEffect item)
		{
			MyDefinitionId id;
			if (item == null || !MyDefinitionId.TryParse(item.Id, out id) || EffectWorking(c))
				return false;
			var inventory = c.GetInventory() as Sandbox.Game.MyInventory;
			if (inventory == null)
				return false;
			var before = inventory.GetItemAmount(id);
			if (before <= 0)
				return false;
			inventory.ConsumeItem(id, 1, c.EntityId);
			return inventory.GetItemAmount(id) < before;
		}

		/// <summary>The item's display name.</summary>
		public static string NameOf(ItemEffect item)
		{
			MyDefinitionId id;
			if (item == null || !MyDefinitionId.TryParse(item.Id, out id))
				return string.Empty;
			var d = MyDefinitionManager.Static.GetPhysicalItemDefinition(id);
			return d != null ? d.DisplayNameText : id.SubtypeName;
		}

		/// <summary>What an item does in all, as shares, from its definition (modded food counts).</summary>
		public static ItemEffect EffectOf(MyDefinitionId id)
		{
			var e = new ItemEffect { Id = id.ToString() };
			var c = MyDefinitionManager.Static.GetPhysicalItemDefinition(id) as MyConsumableItemDefinition;
			if (c == null || c.Stats == null)
				return e;
			foreach (var s in c.Stats)
			{
				double total = s.Value * Math.Max(1, s.Time);
				var name = MyStringHash.GetOrCompute(s.Name);
				if (name == HealthStat)
					e.Health += total;
				else if (name == FoodStat)
					e.Food += total;
				else if (name == RadiationStat)
					e.Radiation += total;
				else if (name == ImmunityStat)
					e.Immunity += total;
				else if (name == EnergyStat)
					e.Energy += total;
			}

			return e;
		}

		/// <summary>Whether an item is one of a kit's kind: a meal is any food that doesn't hurt, the kits go by what
		/// they do, bottles by their gas.</summary>
		public static bool IsKitItem(KitItem kind, MyDefinitionId id)
		{
			if (kind == KitItem.OxygenBottle)
				return id == OxygenBottle;
			if (kind == KitItem.HydrogenBottle)
				return id == HydrogenBottle;
			if (id.TypeId != typeof(MyObjectBuilder_ConsumableItem))
				return false;
			var e = EffectOf(id);
			switch (kind)
			{
				case KitItem.Meal: return e.IsFood && !e.Hurts;
				case KitItem.Medkit: return !e.IsFood && e.Health > 0;
				case KitItem.Powerkit: return !e.IsFood && e.Energy > 0;
				default: return !e.IsFood && e.Radiation < 0;
			}
		}

		/// <summary>How many of a kit's kind an inventory holds (a bottle counts once whatever its fill).</summary>
		public static int KitCount(IMyInventory inventory, KitItem kind)
		{
			int n = 0;
			foreach (var item in Items(inventory))
			{
				if (IsKitItem(kind, item.Type))
					n += (int)item.Amount;
			}

			return n;
		}

		/// <summary>The radio detail for a share ("23%").</summary>
		public static string Percent(double share)
		{
			return share < 0 ? string.Empty : ((int)Math.Round(share * 100)) + "%";
		}

		/// <summary>An inventory's items, in its own order (the order the transfer calls index).</summary>
		public static List<MyInventoryItem> Items(IMyInventory inventory)
		{
			var items = new List<MyInventoryItem>();
			inventory.GetItems(items);
			return items;
		}

		private static MyCharacterStatComponent Stats(IMyCharacter c)
		{
			return c != null && c.Components != null ? c.Components.Get<MyCharacterStatComponent>() : null;
		}

		private static bool HasTank(MyCharacterDefinition d, MyDefinitionId gas)
		{
			if (d.SuitResourceStorage == null)
				return false;
			foreach (var s in d.SuitResourceStorage)
			{
				if ((MyDefinitionId)s.Id == gas)
					return true;
			}

			return false;
		}

		private static double Share(IMyCharacter c, MyStringHash stat)
		{
			var stats = Stats(c);
			MyEntityStat s;
			return stats != null && stats.TryGetStat(stat, out s) && s.MaxValue > 0 ? s.Value / s.MaxValue : Vitals.None;
		}

		private static void SetShare(IMyCharacter c, MyStringHash stat, double share)
		{
			var stats = Stats(c);
			MyEntityStat s;
			if (share >= 0 && stats != null && stats.TryGetStat(stat, out s) && s.MaxValue > 0)
				s.Value = (float)(share * s.MaxValue);
		}
	}
}
