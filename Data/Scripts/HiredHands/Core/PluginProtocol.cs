using System;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// The text protocol between the mod and the Hired Hands server plugin. Both run in the server process and talk
	/// through <c>MyAPIGateway.Utilities.SendModMessage</c>, which calls every handler of a channel, the sender's own
	/// too; so each direction has its own channel. Messages are single <see cref="TextCodec"/> lines.
	/// </summary>
	public static class PluginProtocol
	{
		/// <summary>Bump when a message's fields change meaning; append new fields without bumping.</summary>
		public const int Version = 1;

		public const long ToPluginChannel = 2876101;
		public const long ToModChannel = 2876102;

		/// <summary>The event an engineer sends about a projection it could weld if ordered
		/// (<see cref="WeldOrders.PromptDetail"/>).</summary>
		public const string ProjectionAvailableEvent = "projection-available";

		/// <summary>The plugin's escort watch: a VIP's threat changed (Phase 8; detail: its entity id, 0 for none), sent from an
		/// escort member so the mod's vehicles rush it too.</summary>
		public const string EscortThreatEvent = "escort-threat";

		private const string HelloTag = "hello";
		private const string AckTag = "ack";
		private const string AssignTag = "assign";
		private const string ForgetTag = "forget";
		private const string EventTag = "event";
		private const string WeldOrderTag = "weld-order";
		private const string CrewIdentityTag = "crew-identity";
		private const string SupplyRequestTag = "supply-request";
		private const string VitalsRequestTag = "vitals-request";
		private const string VitalsTag = "vitals";
		private const string DealAnswerTag = "deal-answer";
		private const string AirRequestTag = "air-request";
		private const string AirTag = "air";
		private const string SpawnModelTag = "spawn-model";

		public static string Hello()
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(HelloTag).Add(Version);
			return sb.ToString();
		}

		/// <param name="botRemovalRangeMeters">The plugin's distant-bot range (<see cref="BotRemoval"/>); appended field.</param>
		/// <param name="picksModels">Whether the plugin answers <see cref="SpawnModel"/> (its model patch is in);
		/// appended field, so an older plugin reads as false.</param>
		public static string Ack(string pluginVersion, int botRemovalRangeMeters, bool picksModels)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(AckTag).Add(Version).Add(pluginVersion).Add(botRemovalRangeMeters).Add(picksModels);
			return sb.ToString();
		}

		/// <summary>The next bot the game samples a model for from bot definition <paramref name="botSubtype"/> wears
		/// <paramref name="model"/> (a character definition name); an empty model clears the pick. Sent just before the
		/// spawn call and cleared after it, so it covers that one spawn (another mod's definition, whose model list the
		/// mod can't change).</summary>
		public static string SpawnModel(string botSubtype, string model)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(SpawnModelTag).Add(botSubtype ?? string.Empty).Add(model ?? string.Empty);
			return sb.ToString();
		}

		public static string Assign(Assignment a)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(AssignTag).Add(a.IdentityId).Add(a.CrewId).Add((int)a.Role).Add(a.Tier).Add(a.GridId)
				.Add(a.Activity).Add(a.LeaderIdentityId).Add((int)a.Order).Add(a.HoldX).Add(a.HoldY).Add(a.HoldZ)
				.Add(a.TargetEntityId).Add(a.PostId).Add(a.BedId).Add((int)a.ResumeOrder)
				.Add(a.Tool).Add(a.Carry).Add(a.MaxSpeed).Add(a.InjuredPercent)
				.Add(a.VipIdentityId).Add((int)a.EscortRank).Add((int)a.Patrol).Add(a.PatrolIndex).Add(a.PatrolCount)
				.Add(a.AtHelm)
				.Add(a.Ore).Add(a.WorkRadius).Add(a.HaulGridId).Add(a.FieldTool)
				.Add(a.Survival.EnergyPercent).Add(a.Survival.OxygenPercent).Add(a.Survival.HydrogenPercent).Add(a.Survival.FoodPercent)
				.Add(a.Survival.RadiationPercent)
				.Add(a.Kit.Meals).Add(a.Kit.Medkits).Add(a.Kit.OxygenBottles).Add(a.Kit.HydrogenBottles).Add(a.Kit.Powerkits)
				.Add(a.Kit.RadiationKits).Add(a.Kit.Extras)
				.Add(a.Vitals)
				.Add(a.Meal).Add(a.MealsPerCrew).Add(a.CookSpeedPercent).Add(a.Plans)
				.Add(a.Crop).Add(a.Plots).Add(a.GrowthPercent).Add(a.BonusYield)
				.Add(a.ForageMultiplier)
				.Add(a.Authority).Add(a.Wants).Add(a.Sells).Add(a.HagglePercent).Add(a.ContractBonusPercent).Add(a.StationsCompared)
				.Add(a.DeliveryFeePercent).Add(a.DeliveryFeePerKm).Add(a.DeliveryBaseSeconds).Add(a.DeliveryKmPerMinute)
				.Add(a.Wages).Add(a.Balance).Add(a.Upgrade).Add(a.Settled)
				.Add(a.Survival.AirPercent)
				.Add(a.Treats).Add(a.KitchenBlocks)
				.Add(a.Survival.ModNeeds).Add(a.Survival.ThirstPercent).Add(a.Survival.RestPercent).Add(a.Survival.DietPercent);
			return sb.ToString();
		}

		public static string Forget(long identityId)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(ForgetTag).Add(identityId);
			return sb.ToString();
		}

		/// <summary>Crew may (or may no longer) weld this projector's projection.</summary>
		public static string WeldOrder(long projectorId, bool ordered)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(WeldOrderTag).Add(projectorId).Add(ordered);
			return sb.ToString();
		}

		/// <summary>An identity Hired Hands used for crew (<see cref="CrewIdentities"/>), for the ownership pass.</summary>
		public static string CrewIdentity(long identityId)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(CrewIdentityTag).Add(identityId);
			return sb.ToString();
		}

		/// <summary>A player asked their faction's quartermasters for supplies (<c>/hh supply</c>).</summary>
		public static string SupplyRequest(long identityId)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(SupplyRequestTag).Add(identityId);
			return sb.ToString();
		}

		/// <summary>The mod asks for a crew member's levels before it removes the body (the answer comes back at once:
		/// both run in the server process).</summary>
		public static string VitalsRequest(long identityId)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(VitalsRequestTag).Add(identityId);
			return sb.ToString();
		}

		/// <summary>The leader's answer to the deal broker <paramref name="identityId"/> proposed (<c>/hh deal</c>).</summary>
		public static string DealAnswer(long identityId, bool yes, long proposal = 0)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(DealAnswerTag).Add(identityId).Add(yes).Add(proposal);
			return sb.ToString();
		}

		/// <summary>The mod asks how much air there is to breathe at a point, sitting in <paramref name="seatId"/> if not
		/// 0 (the answer comes back during the call).</summary>
		public static string AirRequest(long request, double x, double y, double z, long seatId)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(AirRequestTag).Add(request).Add(x).Add(y).Add(z).Add(seatId);
			return sb.ToString();
		}

		/// <summary>The plugin's answer to <see cref="AirRequest"/>: a share, 0 to 1.</summary>
		public static string AirReport(long request, double air)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(AirTag).Add(request).Add(air);
			return sb.ToString();
		}

		/// <summary>A crew member's levels, for its record.</summary>
		public static string VitalsReport(long identityId, Vitals v)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(VitalsTag).Add(identityId).Add(v == null ? string.Empty : v.Encode());
			return sb.ToString();
		}

		public static string Event(long identityId, string eventName, string detail)
		{
			return Event(identityId, eventName, detail, string.Empty);
		}

		/// <summary>An event about someone: <paramref name="listener"/> is that player's gender (the greeting's
		/// "Sir" / "Ma'am"), appended so older mods still read the rest.</summary>
		public static string Event(long identityId, string eventName, string detail, string listener)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(EventTag).Add(identityId).Add(eventName).Add(detail).Add(listener ?? string.Empty);
			return sb.ToString();
		}

		/// <summary>Decodes one message. Anything that isn't a well-formed string message comes back as Unknown.</summary>
		public static PluginMessage Parse(object payload)
		{
			var result = new PluginMessage();
			var text = payload as string;
			if (string.IsNullOrEmpty(text))
				return result;
			var rows = TextCodec.Parse(text);
			if (rows.Count != 1)
				return result;
			var row = rows[0];
			switch (TextCodec.Field(row, 0))
			{
				case HelloTag:
					result.Kind = PluginMessageKind.Hello;
					result.ProtocolVersion = TextCodec.ReadInt(row, 1);
					break;
				case AckTag:
					result.Kind = PluginMessageKind.Ack;
					result.ProtocolVersion = TextCodec.ReadInt(row, 1);
					result.PluginVersion = TextCodec.Field(row, 2);
					result.BotRemovalRangeMeters = TextCodec.ReadInt(row, 3);
					result.PicksModels = TextCodec.ReadBool(row, 4);
					break;
				case SpawnModelTag:
					result.BotSubtype = TextCodec.Field(row, 1);
					if (string.IsNullOrEmpty(result.BotSubtype))
						return result;
					result.Kind = PluginMessageKind.SpawnModel;
					result.Model = TextCodec.Field(row, 2);
					break;
				case AssignTag:
					var a = new Assignment
					{
						IdentityId = TextCodec.ReadLong(row, 1),
						CrewId = TextCodec.Field(row, 2),
						Role = ReadRole(row, 3),
						Tier = TextCodec.ReadInt(row, 4),
						GridId = TextCodec.ReadLong(row, 5),
						Activity = TextCodec.Field(row, 6),
						LeaderIdentityId = TextCodec.ReadLong(row, 7),
						Order = ReadOrder(row, 8),
						HoldX = TextCodec.ReadDouble(row, 9),
						HoldY = TextCodec.ReadDouble(row, 10),
						HoldZ = TextCodec.ReadDouble(row, 11),
						TargetEntityId = TextCodec.ReadLong(row, 12),
						PostId = TextCodec.ReadLong(row, 13),
						BedId = TextCodec.ReadLong(row, 14),
						ResumeOrder = ReadOrder(row, 15),
						Tool = TextCodec.Field(row, 16),
						Carry = TextCodec.ReadInt(row, 17),
						MaxSpeed = TextCodec.ReadInt(row, 18),
						InjuredPercent = TextCodec.ReadInt(row, 19),
						VipIdentityId = TextCodec.ReadLong(row, 20),
						EscortRank = EscortRules.ReadRank(TextCodec.ReadInt(row, 21)),
						Patrol = EscortRules.ReadPatrol(TextCodec.ReadInt(row, 22)),
						PatrolIndex = TextCodec.ReadInt(row, 23),
						PatrolCount = TextCodec.ReadInt(row, 24),
						AtHelm = TextCodec.ReadBool(row, 25),
						Ore = TextCodec.Field(row, 26),
						WorkRadius = TextCodec.ReadInt(row, 27),
						HaulGridId = TextCodec.ReadLong(row, 28),
						FieldTool = TextCodec.Field(row, 29),
						Survival = ReadSurvival(row, 30),
						Kit = ReadKit(row, 35),
						Vitals = TextCodec.Field(row, 42),
						Meal = TextCodec.Field(row, 43),
						MealsPerCrew = TextCodec.ReadInt(row, 44),
						CookSpeedPercent = TextCodec.ReadInt(row, 45),
						Plans = TextCodec.ReadBool(row, 46),
						Crop = TextCodec.Field(row, 47),
						Plots = TextCodec.ReadInt(row, 48),
						GrowthPercent = TextCodec.ReadInt(row, 49),
						BonusYield = TextCodec.ReadInt(row, 50),
						ForageMultiplier = Math.Max(1, TextCodec.ReadInt(row, 51)),
						Authority = TextCodec.Field(row, 52),
						Wants = TextCodec.Field(row, 53),
						Sells = TextCodec.Field(row, 54),
						HagglePercent = TextCodec.ReadInt(row, 55),
						ContractBonusPercent = TextCodec.ReadInt(row, 56),
						StationsCompared = TextCodec.ReadInt(row, 57),
						DeliveryFeePercent = TextCodec.ReadInt(row, 58),
						DeliveryFeePerKm = TextCodec.ReadInt(row, 59),
						DeliveryBaseSeconds = TextCodec.ReadInt(row, 60),
						DeliveryKmPerMinute = Math.Max(1, TextCodec.ReadInt(row, 61)),
						Wages = TextCodec.ReadBool(row, 62),
						Balance = TextCodec.ReadLong(row, 63),
						Upgrade = TextCodec.Field(row, 64),
						Settled = TextCodec.ReadLong(row, 65),
					};
					if (row.Length > 66)
					{
						a.Survival.AirPercent = TextCodec.ReadInt(row, 66);
						a.Survival.Validate(null);
					}

					a.Treats = TextCodec.Field(row, 67);
					a.KitchenBlocks = TextCodec.Field(row, 68);
					if (row.Length > 72)
					{
						// iSurvival's needs (mod compatibility, 2026-12-09); an older mod's assignment keeps the defaults.
						a.Survival.ModNeeds = TextCodec.ReadBool(row, 69);
						a.Survival.ThirstPercent = TextCodec.ReadInt(row, 70);
						a.Survival.RestPercent = TextCodec.ReadInt(row, 71);
						a.Survival.DietPercent = TextCodec.ReadInt(row, 72);
						a.Survival.Validate(null);
					}

					if (a.IdentityId == 0)
						return result;
					result.Kind = PluginMessageKind.Assign;
					result.IdentityId = a.IdentityId;
					result.Assignment = a;
					break;
				case ForgetTag:
					result.Kind = PluginMessageKind.Forget;
					result.IdentityId = TextCodec.ReadLong(row, 1);
					break;
				case WeldOrderTag:
					result.ProjectorId = TextCodec.ReadLong(row, 1);
					if (result.ProjectorId == 0)
						return result;
					result.Kind = PluginMessageKind.WeldOrder;
					result.Ordered = TextCodec.ReadBool(row, 2);
					break;
				case CrewIdentityTag:
					result.IdentityId = TextCodec.ReadLong(row, 1);
					if (result.IdentityId == 0)
						return result;
					result.Kind = PluginMessageKind.CrewIdentity;
					break;
				case SupplyRequestTag:
					result.IdentityId = TextCodec.ReadLong(row, 1);
					if (result.IdentityId == 0)
						return result;
					result.Kind = PluginMessageKind.SupplyRequest;
					break;
				case VitalsRequestTag:
				case VitalsTag:
					result.IdentityId = TextCodec.ReadLong(row, 1);
					if (result.IdentityId == 0)
						return result;
					result.Kind = TextCodec.Field(row, 0) == VitalsTag ? PluginMessageKind.Vitals : PluginMessageKind.VitalsRequest;
					result.Vitals = TextCodec.Field(row, 2);
					break;
				case DealAnswerTag:
					result.IdentityId = TextCodec.ReadLong(row, 1);
					if (result.IdentityId == 0)
						return result;
					result.Kind = PluginMessageKind.DealAnswer;
					result.Ordered = TextCodec.ReadBool(row, 2);
					result.Proposal = TextCodec.ReadLong(row, 3);
					break;
				case AirRequestTag:
					result.Kind = PluginMessageKind.AirRequest;
					result.Request = TextCodec.ReadLong(row, 1);
					result.X = TextCodec.ReadDouble(row, 2);
					result.Y = TextCodec.ReadDouble(row, 3);
					result.Z = TextCodec.ReadDouble(row, 4);
					result.SeatId = TextCodec.ReadLong(row, 5);
					break;
				case AirTag:
					result.Kind = PluginMessageKind.Air;
					result.Request = TextCodec.ReadLong(row, 1);
					result.Air = Math.Max(0, Math.Min(1, TextCodec.ReadDouble(row, 2)));
					break;
				case EventTag:
					result.Kind = PluginMessageKind.Event;
					result.IdentityId = TextCodec.ReadLong(row, 1);
					result.EventName = TextCodec.Field(row, 2);
					result.Detail = TextCodec.Field(row, 3);
					result.Listener = TextCodec.Field(row, 4);
					break;
			}

			return result;
		}

		/// <summary>Settings' Survival from five fields; missing ones (an older mod) keep the defaults.</summary>
		private static SurvivalSettings ReadSurvival(string[] row, int at)
		{
			var s = new SurvivalSettings();
			if (row.Length <= at)
				return s;
			s.EnergyPercent = TextCodec.ReadInt(row, at);
			s.OxygenPercent = TextCodec.ReadInt(row, at + 1);
			s.HydrogenPercent = TextCodec.ReadInt(row, at + 2);
			s.FoodPercent = TextCodec.ReadInt(row, at + 3);
			s.RadiationPercent = TextCodec.ReadInt(row, at + 4);
			s.Validate(null);
			return s;
		}

		/// <summary>Settings' Kit from seven fields; missing ones keep the defaults.</summary>
		private static KitSettings ReadKit(string[] row, int at)
		{
			var k = new KitSettings();
			if (row.Length <= at)
				return k;
			k.Meals = TextCodec.ReadInt(row, at);
			k.Medkits = TextCodec.ReadInt(row, at + 1);
			k.OxygenBottles = TextCodec.ReadInt(row, at + 2);
			k.HydrogenBottles = TextCodec.ReadInt(row, at + 3);
			k.Powerkits = TextCodec.ReadInt(row, at + 4);
			k.RadiationKits = TextCodec.ReadInt(row, at + 5);
			k.Extras = TextCodec.ReadInt(row, at + 6);
			k.Validate(null);
			return k;
		}

		private static CrewRole ReadRole(string[] row, int index)
		{
			int v = TextCodec.ReadInt(row, index);
			return v >= 0 && v < CrewRoles.Count ? (CrewRole)v : CrewRole.Security;
		}

		private static SquadOrder ReadOrder(string[] row, int index)
		{
			return SquadRules.ReadOrder(TextCodec.ReadInt(row, index));
		}
	}
}
