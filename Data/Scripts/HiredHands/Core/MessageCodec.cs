using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>Encodes every message as <see cref="TextCodec"/> text; the first line's tag says which message it is.</summary>
	public static class MessageCodec
	{
		private const string RequestTag = "Q";
		private const string ViewTag = "V";
		private const string NoticeTag = "N";
		private const string ChatTag = "C";
		private const string TitleTag = "T";
		private const string BlockNameTag = "B";
		private const string BandTag = "H";
		private const string PostsTag = "P";
		private const string WeldOrdersTag = "W";
		private const string LeaderTag = "L";
		private const string OrdererTag = "O";
		private const string ContactTag = "K";
		private const string DealTag = "D";
		private const string DealClosedTag = "X";
		private const string PayTag = "G";
		private const string LedgerLineTag = "J";
		private const string MemorialLineTag = "E";
		private const string PageTag = "A";
		private const string PageLineTag = "Z";

		public static string EncodeRequest(Request q)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(RequestTag).Add((int)q.Kind).Add(q.CrewId).Add(q.BlockId).Add(q.Model)
				.Add(q.HasColor).Add(q.Hue).Add(q.Saturation).Add(q.Value).Add(q.Flag).Add(q.Watch).Add((int)q.Order)
				.Add(q.X).Add(q.Y).Add(q.Z).Add(q.Name).Add(q.Speed).Add(q.Proposal).End();
			return sb.ToString();
		}

		/// <summary>The projectors whose projections crew are ordered to weld, for the clients' checkboxes.</summary>
		public static string EncodeWeldOrders(IEnumerable<long> projectorIds)
		{
			var sb = new StringBuilder();
			var line = TextCodec.Line(sb).Add(WeldOrdersTag);
			foreach (long id in projectorIds)
				line.Add(id);
			line.End();
			return sb.ToString();
		}

		public static string EncodeView(RosterView v)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(ViewTag).Add(v.FactionId).Add(v.FactionTag).Add(v.BlockId).Add(v.GridId)
				.Add(v.GridName).Add(v.BlockProblem).Add(v.FactionCap).Add(v.GridCap).Add(v.CanManage)
				.Add(string.Join(",", v.RoleGridCaps)).Add((int)v.BlockKind).Add(v.ViewerIdentityId).Add(v.MaxSquad).Add(v.Wages).End();
			foreach (var r in v.Records)
				RecordCodec.Write(sb, r);
			foreach (var kv in v.Titles)
				TextCodec.Line(sb).Add(TitleTag).Add(kv.Key).Add(kv.Value).End();
			foreach (var kv in v.BlockNames)
				TextCodec.Line(sb).Add(BlockNameTag).Add(kv.Key).Add(kv.Value).End();
			foreach (var kv in v.Bands)
				TextCodec.Line(sb).Add(BandTag).Add(kv.Key).Add(kv.Value.Min).Add(kv.Value.Max).End();
			foreach (var kv in v.LeaderNames)
				TextCodec.Line(sb).Add(LeaderTag).Add(kv.Key).Add(kv.Value).End();
			foreach (var id in v.Orderers)
				TextCodec.Line(sb).Add(OrdererTag).Add(id).End();
			foreach (var kv in v.Pay)
			{
				int days;
				v.NextTierDays.TryGetValue(kv.Key, out days);
				TextCodec.Line(sb).Add(PayTag).Add(kv.Key).Add(kv.Value).Add(days).End();
			}

			foreach (string line in v.LedgerLines)
				TextCodec.Line(sb).Add(LedgerLineTag).Add(line).End();
			foreach (string line in v.MemorialLines)
				TextCodec.Line(sb).Add(MemorialLineTag).Add(line).End();
			return sb.ToString();
		}

		/// <summary>The lines crew blocks show in the control panel ("Crew: Name (post)"), by block id, for one
		/// faction's members.</summary>
		public static string EncodePosts(Dictionary<long, string> lines)
		{
			var sb = new StringBuilder();
			var line = TextCodec.Line(sb).Add(PostsTag);
			foreach (var kv in lines)
				line.Add(kv.Key).Add(kv.Value);
			line.End();
			return sb.ToString();
		}

		public static string EncodeNotice(string text)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(NoticeTag).Add(text).End();
			return sb.ToString();
		}

		public static string EncodeChat(ChatLine line)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(ChatTag).Add(line.Author).Add(line.Text).End();
			return sb.ToString();
		}

		/// <summary>A page of lines (<see cref="TextPage"/>).</summary>
		public static string EncodePage(TextPage page)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(PageTag).Add(page.Title).End();
			foreach (string line in page.Lines)
				TextCodec.Line(sb).Add(PageLineTag).Add(line).End();
			return sb.ToString();
		}

		/// <summary>The quick menu's answer to <see cref="RequestKind.Interact"/>.</summary>
		public static string EncodeContact(CrewContact c)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(ContactTag).Add(c.CrewId).Add(c.Name).Add(c.Title).Add(c.InMySquad).Add(c.CanJoin).Add(c.PostId).End();
			return sb.ToString();
		}

		/// <summary>A deal a crew member proposed, for the player who may answer it (its <c>Until</c> is set on arrival).</summary>
		public static string EncodeDeal(string crewId, string name, string text, string kind = "", long proposal = 0)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(DealTag).Add(crewId).Add(name).Add(text).Add(kind ?? string.Empty).Add(proposal).End();
			return sb.ToString();
		}

		/// <summary>The crew member's deal closed: take its prompt away (only the prompt of that proposal, when
		/// <paramref name="proposal"/> isn't 0).</summary>
		public static string EncodeDealClosed(string crewId, string kind = "", long proposal = 0)
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(DealClosedTag).Add(crewId).Add(kind ?? string.Empty).Add(proposal).End();
			return sb.ToString();
		}

		/// <summary>Returns a <see cref="Request"/>, a <see cref="RosterView"/>, a <see cref="ChatLine"/>, a notice
		/// string, the ordered projector ids as a <c>HashSet&lt;long&gt;</c>, a <see cref="CrewContact"/>, a
		/// <see cref="DealPrompt"/>, a <see cref="DealClosed"/>, a <see cref="TextPage"/>, or null for anything else.</summary>
		public static object Decode(string text)
		{
			var rows = TextCodec.Parse(text);
			if (rows.Count == 0)
				return null;
			var head = rows[0];
			switch (head[0])
			{
				case RequestTag:
					return DecodeRequest(head);
				case ViewTag:
				{
					var v = new RosterView
					{
						FactionId = TextCodec.ReadLong(head, 1),
						FactionTag = TextCodec.Field(head, 2),
						BlockId = TextCodec.ReadLong(head, 3),
						GridId = TextCodec.ReadLong(head, 4),
						GridName = TextCodec.Field(head, 5),
						BlockProblem = TextCodec.Field(head, 6),
						FactionCap = TextCodec.ReadInt(head, 7),
						GridCap = TextCodec.ReadInt(head, 8),
						CanManage = TextCodec.ReadBool(head, 9),
						RoleGridCaps = ReadInts(TextCodec.Field(head, 10)),
						BlockKind = ReadKind(TextCodec.ReadInt(head, 11)),
						ViewerIdentityId = TextCodec.ReadLong(head, 12),
						MaxSquad = TextCodec.ReadInt(head, 13),
						Wages = TextCodec.ReadBool(head, 14),
					};
					for (int i = 1; i < rows.Count; i++)
					{
						var row = rows[i];
						if (row.Length >= 3 && row[0] == TitleTag)
						{
							v.Titles[row[1]] = row[2];
							continue;
						}

						if (row.Length >= 3 && row[0] == BlockNameTag)
						{
							v.BlockNames[TextCodec.ReadLong(row, 1)] = row[2];
							continue;
						}

						if (row.Length >= 2 && row[0] == OrdererTag)
						{
							v.Orderers.Add(row[1]);
							continue;
						}

						if (row.Length >= 4 && row[0] == PayTag)
						{
							v.Pay[row[1]] = TextCodec.ReadInt(row, 2);
							v.NextTierDays[row[1]] = TextCodec.ReadInt(row, 3);
							continue;
						}

						if (row.Length >= 2 && row[0] == LedgerLineTag)
						{
							v.LedgerLines.Add(row[1]);
							continue;
						}

						if (row.Length >= 2 && row[0] == MemorialLineTag)
						{
							v.MemorialLines.Add(row[1]);
							continue;
						}

						if (row.Length >= 3 && row[0] == LeaderTag)
						{
							v.LeaderNames[TextCodec.ReadLong(row, 1)] = row[2];
							continue;
						}

						if (row.Length >= 4 && row[0] == BandTag)
						{
							v.Bands[row[1]] = new HealthBand(TextCodec.ReadInt(row, 2), TextCodec.ReadInt(row, 3));
							continue;
						}

						var r = RecordCodec.Read(row);
						if (r != null)
							v.Records.Add(r);
					}

					return v;
				}

				case NoticeTag:
					return TextCodec.Field(head, 1);
				case PostsTag:
				{
					var lines = new Dictionary<long, string>();
					for (int i = 1; i + 1 < head.Length; i += 2)
					{
						long id = TextCodec.ReadLong(head, i);
						if (id != 0)
							lines[id] = head[i + 1];
					}

					return lines;
				}

				case ChatTag:
					return new ChatLine { Author = TextCodec.Field(head, 1), Text = TextCodec.Field(head, 2) };
				case PageTag:
				{
					var page = new TextPage { Title = TextCodec.Field(head, 1) };
					for (int i = 1; i < rows.Count; i++)
					{
						if (rows[i].Length >= 2 && rows[i][0] == PageLineTag)
							page.Lines.Add(rows[i][1]);
					}

					return page;
				}
				case ContactTag:
					return new CrewContact
					{
						CrewId = TextCodec.Field(head, 1),
						Name = TextCodec.Field(head, 2),
						Title = TextCodec.Field(head, 3),
						InMySquad = TextCodec.ReadBool(head, 4),
						CanJoin = TextCodec.ReadBool(head, 5),
						PostId = TextCodec.ReadLong(head, 6),
					};
				case DealTag:
					return new DealPrompt { CrewId = TextCodec.Field(head, 1), Name = TextCodec.Field(head, 2), Text = TextCodec.Field(head, 3), Kind = TextCodec.Field(head, 4), Proposal = TextCodec.ReadLong(head, 5) };
				case DealClosedTag:
					return new DealClosed { CrewId = TextCodec.Field(head, 1), Kind = TextCodec.Field(head, 2), Proposal = TextCodec.ReadLong(head, 3) };
				case WeldOrdersTag:
				{
					var ids = new HashSet<long>();
					for (int i = 1; i < head.Length; i++)
					{
						long id = TextCodec.ReadLong(head, i);
						if (id != 0)
							ids.Add(id);
					}

					return ids;
				}

				default:
					return null;
			}
		}

		private static Request DecodeRequest(string[] head)
		{
			int kind = TextCodec.ReadInt(head, 1);
			if (kind < (int)RequestKind.RosterQuery || kind > (int)RequestKind.Ledger)
				return null;
			return new Request
			{
				Kind = (RequestKind)kind,
				CrewId = TextCodec.Field(head, 2),
				BlockId = TextCodec.ReadLong(head, 3),
				Model = TextCodec.Field(head, 4),
				HasColor = TextCodec.ReadBool(head, 5),
				Hue = Clamp01(TextCodec.ReadFloat(head, 6)),
				Saturation = Clamp01(TextCodec.ReadFloat(head, 7)),
				Value = Clamp01(TextCodec.ReadFloat(head, 8)),
				Flag = TextCodec.ReadBool(head, 9),
				Watch = TextCodec.ReadInt(head, 10),
				Order = SquadRules.ReadOrder(TextCodec.ReadInt(head, 11)),
				X = TextCodec.ReadDouble(head, 12),
				Y = TextCodec.ReadDouble(head, 13),
				Z = TextCodec.ReadDouble(head, 14),
				Name = TextCodec.Field(head, 15),
				Speed = TextCodec.ReadInt(head, 16),
				Proposal = TextCodec.ReadLong(head, 17),
			};
		}

		private static float Clamp01(float v)
		{
			if (float.IsNaN(v) || v < 0f)
				return 0f;
			return v > 1f ? 1f : v;
		}

		private static PostKind ReadKind(int v)
		{
			return v >= (int)PostKind.None && v <= (int)PostKind.Trade ? (PostKind)v : PostKind.None;
		}

		/// <summary>Comma-separated whole numbers; anything unreadable counts as 0.</summary>
		private static List<int> ReadInts(string text)
		{
			var list = new List<int>();
			if (string.IsNullOrEmpty(text))
				return list;
			foreach (string part in text.Split(','))
			{
				int v;
				list.Add(int.TryParse(part, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : 0);
			}

			return list;
		}
	}
}
