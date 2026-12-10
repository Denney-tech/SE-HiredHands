using System;

namespace HiredHands.Core
{
	/// <summary>Builds what the server plugin is told about a crew member from its record and the settings.</summary>
	public static class CrewAssignment
	{
		/// <param name="activity">What the routine says to do now (<see cref="Routine"/>); empty is Duty.</param>
		public static Assignment From(CrewRecord r, Settings settings, string activity)
		{
			return From(r, settings, activity, 0);
		}

		/// <param name="activity">What the routine says to do now (<see cref="Routine"/>); empty is Duty.</param>
		/// <param name="squadGridId">For a squad or escort member, the grid its leader (or VIP) is on (0 for none): its
		/// work grid for repairs and supplies away from its post.</param>
		public static Assignment From(CrewRecord r, Settings settings, string activity, long squadGridId)
		{
			return From(r, settings, activity, squadGridId, 0);
		}

		/// <param name="haulGridId">For a squad member on a field job, the leader's vehicle, whose cargo takes the haul
		/// (0: the nearest faction cargo in the area). A posted miner hauls to its own grid.</param>
		public static Assignment From(CrewRecord r, Settings settings, string activity, long squadGridId, long haulGridId)
		{
			var tier = settings.Tier(r.Role, r.Tier);
			int work = settings.Wages ? Morale.WorkPercent(r.Morale) : 100;
			var job = r.InSquad ? FieldRules.Job(r.Role, r.Order) : r.Role == CrewRole.Miner ? FieldJob.PostedMine : FieldJob.None;
			bool atPost = !r.InGroup || r.IsEscortVehicle;
			bool atHelm = r.Role == CrewRole.Pilot && atPost && (r.Flying || r.IsEscortVehicle);
			return new Assignment
			{
				IdentityId = r.IdentityId,
				CrewId = r.Id,
				Role = r.Role,
				Tier = r.Tier,
				GridId = atPost ? r.GridId : squadGridId,
				Activity = atHelm ? Routine.Duty : activity ?? string.Empty,
				LeaderIdentityId = r.LeaderIdentityId,
				Order = r.Order,
				HoldX = r.HoldX,
				HoldY = r.HoldY,
				HoldZ = r.HoldZ,
				TargetEntityId = r.TargetEntityId,
				ResumeOrder = r.ResumeOrder,
				PostId = atPost ? r.PostId : 0,
				BedId = atPost ? r.BedId : 0,
				VipIdentityId = r.VipIdentityId,
				EscortRank = r.EscortRank,
				Patrol = r.Patrol,
				PatrolIndex = r.PatrolIndex,
				PatrolCount = r.PatrolCount,
				AtHelm = atHelm,
				Ore = r.Role != CrewRole.Miner ? string.Empty : job == FieldJob.Mine ? r.FieldOre ?? string.Empty : r.Ore ?? string.Empty,
				WorkRadius = FieldRules.AreaMeters(job, r.Role, settings.MinerAreaMeters, tier.ForageMeters),
				HaulGridId = job == FieldJob.PostedMine ? r.GridId : r.InSquad ? haulGridId : 0,
				FieldTool = tier.FieldTool,
				Tool = tier.Tool,
				Carry = tier.Carry,
				MaxSpeed = tier.MaxSpeed,
				InjuredPercent = settings.InjuredThresholdPercent,
				Survival = settings.Survival ?? new SurvivalSettings(),
				Kit = settings.Kit ?? new KitSettings(),
				Vitals = r.Vitals ?? string.Empty,
				Meal = r.Role == CrewRole.Chef ? r.Meal ?? string.Empty : string.Empty,
				MealsPerCrew = settings.MealsPerCrew,
				CookSpeedPercent = Percent(tier.CookSpeedPercent, work),
				Plans = tier.Plans,
				Crop = r.Role == CrewRole.Farmer ? r.Crop ?? string.Empty : string.Empty,
				Plots = tier.Plots,
				GrowthPercent = Percent(tier.GrowthPercent, work),
				BonusYield = tier.BonusYield,
				ForageMultiplier = r.Role == CrewRole.Farmer ? Math.Max(1, tier.ForageMultiplier) : 1,
				Authority = Procurement.Orders(r.Role, tier.Plans) ? r.Authority ?? string.Empty : string.Empty,
				Wants = r.Role == CrewRole.Broker ? r.Wants ?? string.Empty : string.Empty,
				Sells = r.Role == CrewRole.Broker ? r.Sells ?? string.Empty : string.Empty,
				HagglePercent = Percent(tier.HagglePercent, work),
				ContractBonusPercent = tier.ContractBonusPercent,
				StationsCompared = tier.StationsCompared,
				DeliveryFeePercent = settings.DeliveryFeePercent,
				DeliveryFeePerKm = settings.DeliveryFeePerKm,
				DeliveryBaseSeconds = settings.DeliveryBaseSeconds,
				DeliveryKmPerMinute = settings.DeliveryKmPerMinute,
				Wages = settings.Wages,
				Balance = settings.Wages ? r.Balance : 0,
				Upgrade = settings.Wages ? Upgrade(r, settings) : string.Empty,
				Treats = Morale.JoinTreats(settings.Treats),
				KitchenBlocks = settings.KitchenBlocks == null ? string.Empty : string.Join(",", settings.KitchenBlocks),
			};
		}

		/// <summary>The next tier's gear still to buy, once halfway to its experience (<see cref="Promotion"/>).</summary>
		public static string Upgrade(CrewRecord r, Settings settings)
		{
			if (r.Tier + 1 >= settings.TierCount(r.Role) || !Promotion.SavesForGear(r.Experience, settings.ExperienceFor(r.Role, r.Tier + 1)))
				return string.Empty;
			var next = Promotion.NextGear(settings.Tier(r.Role, r.Tier), settings.Tier(r.Role, r.Tier + 1));
			return string.Join(";", Promotion.Missing(next, r.Gear).ToArray());
		}

		/// <summary>A work value moved by morale (<see cref="Morale.WorkPercent"/>; user, 2026-12-07: up to 10% either way).</summary>
		private static int Percent(int value, int work)
		{
			return work == 100 ? value : (int)Math.Round(value * work / 100.0);
		}
	}
}
