using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>Writes and reads <see cref="CrewRecord"/> lines. The first field is the line tag "M".</summary>
	public static class RecordCodec
	{
		public const string Tag = "M";

		public static void Write(StringBuilder sb, CrewRecord r)
		{
			TextCodec.Line(sb)
				.Add(Tag)
				.Add(r.Id)
				.Add(r.Name)
				.Add(r.FactionId)
				.Add((int)r.State)
				.Add(r.IdentityId)
				.Add(r.CharacterId)
				.Add(r.GridId)
				.Add(r.SpawnBlockId)
				.Add(r.GridName)
				.Add(r.Model)
				.Add(r.HasColor)
				.Add(r.Hue)
				.Add(r.Saturation)
				.Add(r.Value)
				.Add(r.Price)
				.Add(r.HiredFrom)
				.Add(r.HiredAtSeconds)
				.Add((int)r.Role)
				.Add(r.Tier)
				.Add(r.Watch)
				.Add(r.PostId)
				.Add(r.BedId)
				.Add(r.LeaderIdentityId)
				.Add((int)r.Order)
				.Add((int)r.ResumeOrder)
				.Add(r.HoldX)
				.Add(r.HoldY)
				.Add(r.HoldZ)
				.Add(r.TargetEntityId)
				.Add(r.HasDeployed)
				.Add(r.Skin)
				.Add(r.Waiting)
				.Add(r.VipIdentityId)
				.Add((int)r.EscortRank)
				.Add(r.EscortLeaderId)
				.Add((int)r.Patrol)
				.Add(r.PatrolIndex)
				.Add(r.PatrolCount)
				.Add(r.Flying)
				.Add(r.FlyX)
				.Add(r.FlyY)
				.Add(r.FlyZ)
				.Add(r.FlyName)
				.Add(r.FlySpeed)
				.Add(r.Ore)
				.Add(r.FieldOre)
				.Add(r.Vitals)
				.Add(r.Meal)
				.Add(r.Crop)
				.Add(r.Authority)
				.Add(r.Wants)
				.Add(r.Sells)
				.Add(r.Balance)
				.Add(r.Owed)
				.Add(r.Morale)
				.Add(r.LowDays)
				.Add(r.Notice)
				.Add(r.Experience)
				.Add(r.Gear)
				.Add(r.RaiseAfterDay)
				.End();
		}

		/// <summary>Reads a line written by <see cref="Write"/>; null when the line is not a record or has no id.</summary>
		public static CrewRecord Read(string[] row)
		{
			if (row == null || row.Length < 2 || row[0] != Tag || string.IsNullOrEmpty(row[1]))
				return null;
			int state = TextCodec.ReadInt(row, 4);
			if (state < 0 || state > (int)CrewState.Standby)
				state = (int)CrewState.Reserve;
			var r = new CrewRecord
			{
				Id = row[1],
				Name = TextCodec.Field(row, 2),
				FactionId = TextCodec.ReadLong(row, 3),
				State = (CrewState)state,
				IdentityId = TextCodec.ReadLong(row, 5),
				CharacterId = TextCodec.ReadLong(row, 6),
				GridId = TextCodec.ReadLong(row, 7),
				SpawnBlockId = TextCodec.ReadLong(row, 8),
				GridName = TextCodec.Field(row, 9),
				Model = TextCodec.Field(row, 10),
				HasColor = TextCodec.ReadBool(row, 11),
				Hue = TextCodec.ReadFloat(row, 12),
				Saturation = TextCodec.ReadFloat(row, 13),
				Value = TextCodec.ReadFloat(row, 14),
				Price = TextCodec.ReadInt(row, 15),
				HiredFrom = TextCodec.Field(row, 16),
				HiredAtSeconds = TextCodec.ReadLong(row, 17),
				Role = CrewRoles.FromInt(TextCodec.ReadInt(row, 18)),
				Tier = System.Math.Max(0, TextCodec.ReadInt(row, 19)),
				Watch = Clamp(TextCodec.ReadInt(row, 20), 0, Routine.Watches - 1),
				PostId = TextCodec.ReadLong(row, 21),
				BedId = TextCodec.ReadLong(row, 22),
				LeaderIdentityId = TextCodec.ReadLong(row, 23),
				Order = ReadOrder(row, 24),
				ResumeOrder = ReadOrder(row, 25),
				HoldX = TextCodec.ReadDouble(row, 26),
				HoldY = TextCodec.ReadDouble(row, 27),
				HoldZ = TextCodec.ReadDouble(row, 28),
				TargetEntityId = TextCodec.ReadLong(row, 29),
				HasDeployed = TextCodec.ReadBool(row, 30),
				Skin = TextCodec.Field(row, 31),
				Waiting = TextCodec.ReadBool(row, 32),
				VipIdentityId = TextCodec.ReadLong(row, 33),
				EscortRank = EscortRules.ReadRank(TextCodec.ReadInt(row, 34)),
				EscortLeaderId = TextCodec.Field(row, 35),
				Patrol = EscortRules.ReadPatrol(TextCodec.ReadInt(row, 36)),
				PatrolIndex = TextCodec.ReadInt(row, 37),
				PatrolCount = TextCodec.ReadInt(row, 38),
				Flying = TextCodec.ReadBool(row, 39),
				FlyX = TextCodec.ReadDouble(row, 40),
				FlyY = TextCodec.ReadDouble(row, 41),
				FlyZ = TextCodec.ReadDouble(row, 42),
				FlyName = TextCodec.Field(row, 43),
				FlySpeed = TextCodec.ReadInt(row, 44),
				Ore = TextCodec.Field(row, 45),
				FieldOre = TextCodec.Field(row, 46),
				Vitals = TextCodec.Field(row, 47),
				Meal = TextCodec.Field(row, 48),
				Crop = TextCodec.Field(row, 49),
				Authority = TextCodec.Field(row, 50),
				Wants = TextCodec.Field(row, 51),
				Sells = TextCodec.Field(row, 52),
				Balance = System.Math.Max(0, TextCodec.ReadLong(row, 53)),
				Owed = System.Math.Max(0, TextCodec.ReadLong(row, 54)),
				Morale = row.Length > 55 ? Core.Morale.Clamp(TextCodec.ReadInt(row, 55)) : Core.Morale.Start,
				LowDays = System.Math.Max(0, TextCodec.ReadInt(row, 56)),
				Notice = TextCodec.ReadBool(row, 57),
				Experience = System.Math.Max(0, TextCodec.ReadInt(row, 58)),
				Gear = TextCodec.Field(row, 59),
				RaiseAfterDay = TextCodec.ReadLong(row, 60),
			};

			// Saved before posts (Phase 5): an assigned crew member's post was its spawn block, and it had deployed.
			if (r.State != CrewState.Reserve && r.PostId == 0)
				r.PostId = r.SpawnBlockId;
			if (row.Length <= 30 && r.State != CrewState.Reserve)
				r.HasDeployed = true;
			return r;
		}

		public static string WriteAll(IEnumerable<CrewRecord> records)
		{
			var sb = new StringBuilder();
			foreach (var r in records)
				Write(sb, r);
			return sb.ToString();
		}

		public static List<CrewRecord> ReadAll(string text)
		{
			var list = new List<CrewRecord>();
			foreach (var row in TextCodec.Parse(text))
			{
				var r = Read(row);
				if (r != null)
					list.Add(r);
			}

			return list;
		}

		private static int Clamp(int v, int min, int max)
		{
			return v < min ? min : v > max ? max : v;
		}

		private static SquadOrder ReadOrder(string[] row, int index)
		{
			return SquadRules.ReadOrder(TextCodec.ReadInt(row, index));
		}
	}
}
