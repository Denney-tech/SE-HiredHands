using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Posts and beds, what the server plugin is told about each crew member, free-time banter, and the scenario hook.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>The chance that a grid's free crew hold a conversation rather than one of them talking alone.</summary>
		private const double ConversationShare = 0.7;

		private const double DefaultDayMinutes = 120;

		private readonly Dictionary<long, string> m_postsSent = new Dictionary<long, string>();

		private static string FirstName(string name)
		{
			if (string.IsNullOrEmpty(name))
				return string.Empty;
			int space = name.IndexOf(' ');
			return space > 0 ? name.Substring(0, space) : name;
		}

		private static void AddBlockName(RosterView view, long blockId)
		{
			if (blockId == 0 || view.BlockNames.ContainsKey(blockId))
				return;
			var block = MyAPIGateway.Entities.GetEntityById(blockId) as IMyTerminalBlock;
			if (block != null)
				view.BlockNames[blockId] = block.CustomName ?? string.Empty;
		}

		/// <summary>Whether two grids are the same or joined by rotors, pistons or connectors.</summary>
		private static bool Connected(IMyCubeGrid grid, long otherGridId)
		{
			if (grid == null || otherGridId == 0)
				return false;
			if (grid.EntityId == otherGridId)
				return true;
			var grids = new List<IMyCubeGrid>();
			MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, grids);
			foreach (var g in grids)
			{
				if (g.EntityId == otherGridId)
					return true;
			}

			return false;
		}

		/// <summary>What the routine has the crew member doing now, by the world's day length and its watch.</summary>
		private static string ActivityNow(CrewRecord r)
		{
			if (r.InGroup)
				return string.Empty;
			double dayMinutes = MyAPIGateway.Session.SessionSettings.SunRotationIntervalMinutes;
			if (dayMinutes <= 0)
				dayMinutes = DefaultDayMinutes;
			double day = Routine.DayFraction(MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds, dayMinutes);
			return Routine.ActivityAt(day, r.Watch);
		}

		private static void AddPostLine(Dictionary<long, string> lines, long blockId, string text)
		{
			if (blockId == 0)
				return;
			string line;
			lines[blockId] = lines.TryGetValue(blockId, out line) ? line + ", " + text : "Crew: " + text;
		}

		/// <summary>Where the crew member speaks from: its body, else its post.</summary>
		private static bool TryVoice(CrewRecord r, out Vector3D at, out IMyCubeGrid grid)
		{
			var post = r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyTerminalBlock : null;
			grid = post != null && !post.MarkedForClose ? post.CubeGrid : null;
			var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			if (body != null && !body.MarkedForClose && !body.IsDead)
			{
				at = body.GetPosition();
				return true;
			}

			at = grid != null ? post.GetPosition() : Vector3D.Zero;
			return grid != null;
		}

		/// <summary>Tells the server plugin what a deployed crew member is to do; the link sends only changes.</summary>
		private void Publish(CrewRecord r)
		{
			if (r.State != CrewState.Deployed || r.IdentityId == 0)
				return;
			var a = CrewAssignment.From(r, m_settings, ActivityNow(r), LeaderGrid(r), HaulGrid(r));
			a.Settled = SettledOf(r.Id);
			m_plugin.Publish(a);
		}

		/// <summary>The crew member of the faction whose post (or bed) the block is, or empty.</summary>
		private string Holder(long factionId, long blockId, bool bed)
		{
			foreach (var r in m_roster.ForFaction(factionId))
			{
				if ((bed ? r.BedId : r.PostId) == blockId)
					return r.Name;
			}

			return string.Empty;
		}

		/// <summary>Removes a deployed body and gives the record a bodiless placeholder in its place.</summary>
		private void TakeBodyAway(CrewRecord r, IMyFaction faction, IMyCharacter body)
		{
			long botIdentity = r.IdentityId;
			string vitals = m_plugin.RequestVitals(botIdentity);
			KeepVitals(r, string.IsNullOrEmpty(vitals) && body != null && !body.IsDead ? CrewBody.Read(body).Encode() : vitals);
			m_plugin.Forget(botIdentity);
			Silence(r);
			r.IdentityId = m_factions.EnsurePlaceholder(faction, r.Name, m_roster);
			RemoveBody(body);
			r.CharacterId = 0;
			Grace(r);

			// The body's identity leaves the faction once the body is gone.
			m_nextTick.Add(() => FactionOps.Kick(faction, botIdentity));
		}

		private void HandleBed(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long blockId)
		{
			if (r == null)
			{
				Reply(sender, "That crew member is no longer on the roster.");
				return;
			}

			var block = MyAPIGateway.Entities.GetEntityById(blockId) as IMyTerminalBlock;
			string blockProblem = PostBlocks.Problem(block, faction);
			if (blockProblem == null && PostBlocks.Kind(block) != PostKind.Bed)
				blockProblem = "Only a bed or a cryo pod can be a crew member's bed.";
			bool sameGrid = block != null && Connected(block.CubeGrid, r.GridId);
			string p = Rules.BedProblem(r, faction.FactionId, mayManage, blockProblem, sameGrid, Holder(faction.FactionId, blockId, true));
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			r.BedId = blockId;
			Publish(r);
			BroadcastPosts(faction.FactionId);
			Reply(sender, block.CustomName + " is " + r.Name + "'s bed now.");
		}

		/// <summary>"Crew: Name (post)" and "Crew: Name (bed)" by block, for the faction's blocks.</summary>
		private Dictionary<long, string> PostLines(long factionId)
		{
			var lines = new Dictionary<long, string>();
			foreach (var r in m_roster.ForFaction(factionId))
			{
				AddPostLine(lines, r.PostId, r.Name + " (post)");
				AddPostLine(lines, r.BedId, r.Name + " (bed)");
			}

			return lines;
		}

		private void SendPosts(ulong steamId, long factionId)
		{
			string encoded = MessageCodec.EncodePosts(PostLines(factionId));
			m_postsSent[factionId] = encoded;
			if (steamId != 0)
				Net.SendToClient(steamId, encoded);
		}

		/// <summary>Sends the faction's online members its post lines when they changed.</summary>
		private void BroadcastPosts(long factionId)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(factionId);
			if (faction == null)
				return;
			string encoded = MessageCodec.EncodePosts(PostLines(factionId));
			string last;
			if (m_postsSent.TryGetValue(factionId, out last) && last == encoded)
				return;
			m_postsSent[factionId] = encoded;
			foreach (long member in faction.Members.Keys)
			{
				ulong steamId = MyAPIGateway.Players.TryGetSteamId(member);
				if (steamId != 0)
					Net.SendToClient(steamId, encoded);
			}
		}

		/// <summary>The faction members a line said at <paramref name="at"/> reaches (<see cref="RadioReach"/>).</summary>
		private HashSet<long> Hearers(IMyFaction faction, Vector3D at, IMyCubeGrid grid)
		{
			var nodes = m_radio.Collect(faction.FounderId);
			long group = grid != null && !grid.MarkedForClose ? m_radio.Logical(grid) : 0;
			return RadioReach.Listeners(at.X, at.Y, at.Z, group, RadioReach.SuitRadioMeters, nodes);
		}

		private bool AnyoneHears(IMyFaction faction, Vector3D at, IMyCubeGrid grid)
		{
			foreach (long identity in Hearers(faction, at, grid))
			{
				if (faction.Members.ContainsKey(identity) && MyAPIGateway.Players.TryGetSteamId(identity) != 0)
					return true;
			}

			return false;
		}

		/// <summary>A radio line in the crew member's name, from where it is.</summary>
		private void SpeakAs(CrewRecord r, string text)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(r.FactionId);
			Vector3D at;
			IMyCubeGrid grid;
			if (faction == null || !TryVoice(r, out at, out grid))
				return;
			Speak(faction, Announcements.Author(faction.Tag, r.Name), text, at, grid);
		}

		private void Silence(CrewRecord r)
		{
			foreach (var clock in m_banter.Values)
				clock.Silence(r.Id);
		}

		/// <summary>
		/// Once a second: says the banter lines whose time has come, and starts a new cluster on each grid whose clock
		/// is due, among the deployed crew there in their meal or free time, when a faction member would hear it.
		/// </summary>
		private void BanterTick()
		{
			double now = m_tick / 60.0;
			var idle = new Dictionary<long, List<CrewRecord>>();
			var posted = new HashSet<long>();
			foreach (var r in m_roster.All)
			{
				if (r.State != CrewState.Deployed || r.InGroup || r.GridId == 0)
					continue;
				posted.Add(r.GridId);
				string activity = ActivityNow(r);
				if (activity != Routine.Lounge && activity != Routine.Meal)
					continue;
				List<CrewRecord> list;
				if (!idle.TryGetValue(r.GridId, out list))
					idle[r.GridId] = list = new List<CrewRecord>();
				list.Add(r);
			}

			foreach (long gridId in new List<long>(m_banter.Keys))
			{
				if (!posted.Contains(gridId))
					m_banter.Remove(gridId);
			}

			foreach (var kv in m_banter)
			{
				foreach (var line in kv.Value.TakeDue(now))
				{
					var r = m_roster.Get(line.CrewId);
					if (r != null && r.State == CrewState.Deployed)
						SpeakAs(r, line.Text);
				}
			}

			if (!RadioLines.IsOn(m_settings, RadioKind.Banter))
				return;
			foreach (var kv in idle)
			{
				BanterClock clock;
				if (!m_banter.TryGetValue(kv.Key, out clock))
					m_banter[kv.Key] = clock = new BanterClock();
				if (!clock.IsDue(now, m_rng))
					continue;
				var cluster = BanterCluster(kv.Value);
				if (cluster == null)
					clock.Skip(now);
				else
					clock.Play(cluster, now, m_rng);
			}
		}

		/// <summary>A conversation among the crew, or one line from one of them; null when nobody would hear it or
		/// there is nothing to say.</summary>
		private List<KeyValuePair<string, string>> BanterCluster(List<CrewRecord> crew)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(crew[0].FactionId);
			Vector3D at;
			IMyCubeGrid grid;
			if (faction == null || !TryVoice(crew[0], out at, out grid) || !AnyoneHears(faction, at, grid))
				return null;
			var cluster = new List<KeyValuePair<string, string>>();
			if (crew.Count >= 2 && m_rng.NextDouble() < ConversationShare)
			{
				var speakers = new List<RadioSpeaker>();
				foreach (var r in crew)
					speakers.Add(Speaker(r));
				var script = m_radioLines.Converse(speakers, m_rng.NextDouble(), m_rng.NextDouble());
				if (script != null)
				{
					foreach (var line in script)
					{
						if (!string.IsNullOrEmpty(line.Text))
							cluster.Add(new KeyValuePair<string, string>(crew[line.Speaker].Id, line.Text));
					}

					return cluster.Count > 0 ? cluster : null;
				}
			}

			var one = crew[m_rng.Next(crew.Count)];
			string text = RememberLine(one) ?? m_radioLines.Line(Speaker(one), RadioLines.Banter, string.Empty, string.Empty, m_rng.NextDouble());
			if (string.IsNullOrEmpty(text))
				return null;
			cluster.Add(new KeyValuePair<string, string>(one.Id, text));
			return cluster;
		}

		/// <summary>A scenario's message (<see cref="TestHooks"/>); registered only with ScenarioHooks on.</summary>
		private void OnHook(object payload)
		{
			var f = TestHooks.Parse(payload);
			if (f == null)
				return;
			try
			{
				if (f[0] == TestHooks.TierBotTag && f.Length >= 4)
				{
					var tier = m_settings.Tier((CrewRole)TextCodec.ReadInt(f, 1), TextCodec.ReadInt(f, 2));
					tier.BotSubtype = f[3];
					Log.Info("Hook: tier " + tier.Name + " now spawns from HumanoidBot/" + f[3] + ".");
					return;
				}

				long identity = TextCodec.ReadLong(f, 1);
				if (f[0] == TestHooks.NewDayTag)
				{
					// Today() first: it may move the ledger's day back (a longer sun rotation), and the advance is
					// reckoned from the day it settles on.
					long today = Today();
					if (m_ledger.Day < 0)
						m_ledger.Roll(today);

					// The clock itself moves on, so the normal ticks after agree with it.
					m_hookDays += m_ledger.Day + 1 - today;
					Log.Info("Hook: new day " + (m_ledger.Day + 1) + ".");
					NewDay(m_ledger.Day + 1);
					return;
				}

				if (f[0] == TestHooks.HireTag && f.Length >= 5)
				{
					var offer = new Offer
					{
						Name = f[4],
						Role = (CrewRole)TextCodec.ReadInt(f, 2),
						Tier = TextCodec.ReadInt(f, 3),
						StationName = "a scenario",
					};
					string p = HireProblem(identity, offer);
					var r = p == null ? AddHire(identity, offer) : null;
					Log.Info(r != null ? "Hook: hired " + r.Name + " as " + r.Id + "." : "Hook: hire refused: " + (p ?? "no faction") + ".");
					return;
				}

				var q = f[0] == TestHooks.RequestTag ? MessageCodec.Decode(f[2]) as Request : null;
				if (q == null)
				{
					Log.Info("Hook: unreadable request.");
					return;
				}

				Log.Info("Hook: " + q.Kind + " for " + q.CrewId + " at " + q.BlockId + ".");
				HandleRequest(q, identity, 0);
			}
			catch (Exception e)
			{
				Log.Error("Hook failed: " + e);
			}
		}
	}
}
