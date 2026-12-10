using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Crew needs without the server plugin (user, 2026-11-28: crew are like players with or without it). The vanilla
	/// combat tree can't walk anyone to a refill block or a shelter, so the mod does what can be done on the spot: it
	/// eats the meal that fits and uses kits by the same rules as the plugin (<see cref="SurvivalRules"/>,
	/// <see cref="Consumables"/>), says when a need runs low, packs the kit at spawn from its grid's stores, and keeps
	/// the levels on the record through standby.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>A crew member that lost health in the last 10 s counts as fighting (kits before meals).</summary>
		private const int HurtTicks = 600;

		private readonly Dictionary<string, HashSet<Need>> m_careSaidLow = new Dictionary<string, HashSet<Need>>();

		private readonly Dictionary<string, Vitals> m_careLast = new Dictionary<string, Vitals>();

		private readonly Dictionary<string, int> m_careHurtUntil = new Dictionary<string, int>();

		/// <summary>The item of a kit's kind to take next: the meal eaten whole at the food threshold, else the one that
		/// does most for its need (any bottle).</summary>
		private static bool PickKitItem(List<IMyInventory> stores, KitItem kind, string fuelGas, double foodThreshold, HashSet<MyDefinitionId> tried, out MyDefinitionId pick)
		{
			var effects = new List<ItemEffect>();
			var ids = new Dictionary<string, MyDefinitionId>();
			foreach (var s in stores)
			{
				foreach (var item in CrewBody.Items(s))
				{
					MyDefinitionId id = item.Type;
					if (tried.Contains(id) || ids.ContainsKey(id.ToString()) || !CrewBody.IsKitItem(kind, id, fuelGas))
						continue;
					ids[id.ToString()] = id;
					effects.Add(CrewBody.EffectOf(id));
				}
			}

			pick = default(MyDefinitionId);
			if (effects.Count == 0)
				return false;
			ItemEffect best = null;
			if (kind == KitItem.Meal)
				best = Consumables.Meal(effects, foodThreshold, 1, 0, false, true) ?? Consumables.Meal(effects, 0, 1, 0, false, false);
			else if (!KitKinds.IsBottle(kind))
				best = Consumables.Kit(effects, Provisions.For(kind));
			pick = ids[(best ?? effects[0]).Id];
			return true;
		}

		/// <summary>Moves up to <paramref name="count"/> of an item from the stores into the body's inventory, as many
		/// as fit. Returns how many moved.</summary>
		private static int Take(List<IMyInventory> stores, IMyInventory body, MyDefinitionId id, int count)
		{
			int moved = 0;
			foreach (var s in stores)
			{
				var items = CrewBody.Items(s);
				for (int i = items.Count - 1; i >= 0 && moved < count; i--)
				{
					if ((MyDefinitionId)items[i].Type != id)
						continue;
					int n = System.Math.Min(count - moved, (int)items[i].Amount);
					while (n > 0 && !body.CanItemsBeAdded(n, id))
						n--;
					if (n <= 0)
						return moved;
					if (s.TransferItemTo(body, i, null, true, n, false))
						moved += n;
				}
			}

			return moved;
		}

		private static bool OwnedByFaction(IMyTerminalBlock block, long factionId)
		{
			if (block.OwnerId == 0)
				return false;
			var f = MyAPIGateway.Session.Factions.TryGetPlayerFaction(block.OwnerId);
			return f != null && f.FactionId == factionId;
		}

		/// <summary>Once a second, without the plugin: each deployed body's needs.</summary>
		private void CareTick()
		{
			bool keep = m_tick % (SurvivalRules.ReportSeconds * 60) == 0;
			foreach (var r in m_roster.All)
			{
				if (r.State != CrewState.Deployed || r.CharacterId == 0)
					continue;
				var ch = MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter;
				if (ch == null || ch.IsDead || ch.MarkedForClose)
					continue;
				var v = CrewBody.Read(ch);
				if (keep)
					KeepVitals(r, v.Encode());
				CareFor(r, ch, v);
			}
		}

		private void CareFor(CrewRecord r, IMyCharacter ch, Vitals v)
		{
			Vitals last;
			bool radiationFalling = false;
			if (m_careLast.TryGetValue(r.Id, out last))
			{
				if (last.Health >= 0 && v.Health < last.Health - 0.001)
					m_careHurtUntil[r.Id] = m_tick + HurtTicks;
				radiationFalling = v.Radiation >= 0 && last.Radiation >= 0 && v.Radiation < last.Radiation - 0.0005;
			}

			m_careLast[r.Id] = v;
			int hurt;
			bool fighting = m_careHurtUntil.TryGetValue(r.Id, out hurt) && m_tick < hurt;

			var world = CrewBody.World();
			var suit = CrewBody.Traits(ch);
			var levels = new Dictionary<Need, NeedLevel>();
			HashSet<Need> said;
			if (!m_careSaidLow.TryGetValue(r.Id, out said))
				m_careSaidLow[r.Id] = said = new HashSet<Need>();
			foreach (var n in SurvivalRules.All)
			{
				var level = SurvivalRules.Applies(n, world, suit)
					? SurvivalRules.Level(n, v.Get(n), SurvivalRules.Threshold(n, m_settings.Survival, m_settings.InjuredThresholdPercent), 0)
					: NeedLevel.Ok;
				levels[n] = level;
				if (level == NeedLevel.Ok)
				{
					said.Remove(n);
					continue;
				}

				string low = SurvivalRules.LowEvent(n);
				if (!string.IsNullOrEmpty(low) && said.Add(n))
				{
					var report = new PluginMessage { IdentityId = r.IdentityId, EventName = low, Detail = CrewBody.Percent(v.Get(n)) };
					OnWageEvent(report); // hunger costs morale, as when the plugin reports it
					SayReport(report);
				}
			}

			if (CrewBody.EffectWorking(ch))
				return; // the game takes one item at a time
			while (true)
			{
				var worst = SurvivalRules.Worst(levels);
				if (worst == null)
					return;
				var need = worst.Value;
				if (SeeToOnTheSpot(ch, v, need, levels[need], fighting, radiationFalling))
					return;
				levels.Remove(need);
			}
		}

		/// <summary>The need's steps that work on the spot: free recovery (nothing to do), a meal, a kit. True when the
		/// need is seen to.</summary>
		private bool SeeToOnTheSpot(IMyCharacter ch, Vitals v, Need need, NeedLevel level, bool fighting, bool radiationFalling)
		{
			double healthThreshold = SurvivalRules.Threshold(Need.Health, m_settings.Survival, m_settings.InjuredThresholdPercent);
			bool free = need == Need.Radiation ? radiationFalling : need == Need.Health && CrewBody.Regenerates(ch, healthThreshold);
			foreach (var step in SurvivalRules.Steps(need, level, fighting, free))
			{
				ItemEffect item = null;
				if (step == CareStep.Recovering)
					return true;
				if (step == CareStep.Eat)
				{
					var carried = CrewBody.Carried(ch);
					double food = v.Food < 0 ? 0 : v.Food;
					if (need == Need.Food)
						item = Consumables.Meal(carried, food, v.Health, healthThreshold, level == NeedLevel.Critical, false);
					else if (need == Need.Health && v.Food >= 0)
						item = Consumables.HealingMeal(carried, food);
					else if (need == Need.Radiation && v.Food >= 0)
						item = Consumables.RadiationMeal(carried, food);
				}
				else if (step == CareStep.Kit)
				{
					item = Consumables.Kit(CrewBody.Carried(ch), need);
				}

				if (item != null && CrewBody.Use(ch, item))
				{
					Log.Info(ch.DisplayName + " used " + CrewBody.NameOf(item) + " for " + need + ".");
					return true;
				}
			}

			return false;
		}

		/// <summary>Without the plugin, a new body starts with the levels its record kept (the plugin does this itself)
		/// and packs its kit from the stores on the grid it spawned on.</summary>
		private void PrepareBody(CrewRecord r, IMyCharacter ch, IMyCubeBlock spawnedAt)
		{
			m_careLast.Remove(r.Id);
			m_careHurtUntil.Remove(r.Id);
			m_careSaidLow.Remove(r.Id);
			if (PluginReady)
				return;
			CrewBody.Apply(ch, Vitals.Decode(r.Vitals));
			if (spawnedAt != null)
				PackKit(r, ch, spawnedAt.CubeGrid);
		}

		/// <summary>Tops the personal kit up from faction-owned cargo on the grid, as the crew member leaves its post
		/// (only what is missing and fits; meals by the rules the crew eats by).</summary>
		private void PackKit(CrewRecord r, IMyCharacter ch, IMyCubeGrid grid)
		{
			var body = ch.GetInventory() as IMyInventory;
			if (body == null || grid == null)
				return;
			var stores = new List<IMyInventory>();
			var blocks = new List<IMySlimBlock>();
			grid.GetBlocks(blocks, b => b.FatBlock is IMyCargoContainer);
			foreach (var b in blocks)
			{
				var block = b.FatBlock as IMyTerminalBlock;
				if (block == null || !block.IsFunctional || !OwnedByFaction(block, r.FactionId))
					continue;
				var inventory = block.GetInventory(0) as IMyInventory;
				if (inventory != null)
					stores.Add(inventory);
			}

			if (stores.Count == 0)
				return;
			var world = CrewBody.World();
			var suit = CrewBody.Traits(ch);
			double foodThreshold = SurvivalRules.Threshold(Need.Food, m_settings.Survival, m_settings.InjuredThresholdPercent);
			foreach (var kind in Provisions.All)
			{
				int wanted = Provisions.Wanted(kind, m_settings.Kit, r.Role, SurvivalRules.Applies(Provisions.For(kind), world, suit));
				int missing = wanted - CrewBody.KitCount(body, kind, suit.FuelGas);
				var tried = new HashSet<MyDefinitionId>();
				while (missing > 0)
				{
					MyDefinitionId pick;
					if (!PickKitItem(stores, kind, suit.FuelGas, foodThreshold, tried, out pick))
						break;
					tried.Add(pick);
					missing -= Take(stores, body, pick, missing);
				}
			}
		}
	}
}
