using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Squads on the mod's side (Phase 7; user decisions 2026-11-27): a player takes crew into their squad from the crew
	/// screen and gives orders by chat, keys or the screen; members appear at a faction medical room or survival kit
	/// near the leader, wait while the leader is gone, work around the leader (the plugin; the leader's grid is their
	/// work grid) and go back to their post when stood down.
	/// </summary>
	public partial class ServerCore
	{
		private readonly List<IMyEntity> m_nearLeader = new List<IMyEntity>();

		/// <summary>The leader's grid (where they sit or stand) by leader identity, refreshed each pass.</summary>
		private readonly Dictionary<long, long> m_leaderGrids = new Dictionary<long, long>();

		private static bool FactionGrid(IMyCubeGrid grid, IMyFaction faction)
		{
			if (grid.BigOwners == null)
				return false;
			foreach (var owner in grid.BigOwners)
			{
				if (FactionOps.IsMember(faction, owner))
					return true;
			}

			return false;
		}

		private static string OrderText(SquadOrder order, string target)
		{
			switch (order)
			{
				case SquadOrder.Hold:
					return "holding where you stand";
				case SquadOrder.Attack:
					return "attacking " + target;
				case SquadOrder.Regroup:
					return "regrouping on you";
				case SquadOrder.Mine:
					return "mining";
				case SquadOrder.Salvage:
					return string.IsNullOrEmpty(target) ? "salvaging" : "salvaging " + target;
				case SquadOrder.Explore:
					return "scouting";
				case SquadOrder.Forage:
					return "hunting and gathering";
				default:
					return "following you";
			}
		}

		/// <summary>Why the squad can't attack the entity, or null; its name for the reply.</summary>
		private static string TargetProblem(IMyFaction faction, IMyCharacter leader, long entityId, out string name)
		{
			name = string.Empty;
			var e = entityId != 0 ? MyAPIGateway.Entities.GetEntityById(entityId) : null;
			long owner = 0;
			var ch = e as IMyCharacter;
			var block = e as IMyCubeBlock;
			var grid = e as IMyCubeGrid;
			if (ch != null)
			{
				owner = IdentityOf(ch);
				name = ch.DisplayName;
			}
			else if (block != null)
			{
				owner = block.OwnerId;
				name = (block as IMyTerminalBlock)?.CustomName ?? block.BlockDefinition.SubtypeName;
			}
			else if (grid != null)
			{
				owner = grid.BigOwners != null && grid.BigOwners.Count > 0 ? grid.BigOwners[0] : 0;
				name = grid.DisplayName;
			}

			bool found = e != null && !e.MarkedForClose && (ch == null || !ch.IsDead);
			double distance = found && leader != null ? Vector3D.Distance(e.GetPosition(), leader.GetPosition()) : 0;
			return Rules.TargetProblem(found, found && Friendly(faction, owner), distance);
		}

		/// <summary>Whether an identity is in the faction or an allied one (Friends); nobody (0) counts as hostile.</summary>
		private static bool Friendly(IMyFaction faction, long identity)
		{
			if (identity == 0)
				return false;
			var theirs = MyAPIGateway.Session.Factions.TryGetPlayerFaction(identity);
			if (theirs == null)
				return false;
			return theirs.FactionId == faction.FactionId ||
				MyAPIGateway.Session.Factions.GetRelationBetweenFactions(faction.FactionId, theirs.FactionId) == VRage.Game.MyRelationsBetweenFactions.Friends;
		}

		private static string IdentityName(long identity)
		{
			var found = new List<IMyIdentity>();
			MyAPIGateway.Players.GetAllIdentites(found, i => i.IdentityId == identity);
			return found.Count > 0 ? found[0].DisplayName : "another player";
		}

		/// <summary>The live body of the online player (or stand-in bot) with this identity, or null.</summary>
		private IMyCharacter LeaderBody(long identity)
		{
			if (identity == 0)
				return null;
			m_players.Clear();
			MyAPIGateway.Players.GetPlayers(m_players, p => p.IdentityId == identity);
			foreach (var p in m_players)
			{
				var ch = p.Character;
				if (ch != null && !ch.IsDead && !ch.MarkedForClose)
					return ch;
			}

			return null;
		}

		/// <summary>The grid the leader sits in, else the faction grid around them (the smallest whose box holds them), or 0.</summary>
		private long FindLeaderGrid(IMyCharacter leader, IMyFaction faction)
		{
			if (leader == null)
				return 0;
			var seat = leader.Parent as IMyCubeBlock;
			if (seat != null && seat.CubeGrid != null)
				return seat.CubeGrid.EntityId;
			var at = leader.GetPosition();
			var sphere = new BoundingSphereD(at, 2);
			m_nearLeader.Clear();
			m_nearLeader.AddRange(MyAPIGateway.Entities.GetEntitiesInSphere(ref sphere));
			IMyCubeGrid best = null;
			double bestVolume = double.MaxValue;
			foreach (var e in m_nearLeader)
			{
				var g = e as IMyCubeGrid;
				if (g == null || g.MarkedForClose || g.Physics == null || g.WorldAABB.Contains(at) != ContainmentType.Contains || !FactionGrid(g, faction))
					continue;
				double volume = g.WorldAABB.Volume;
				if (volume < bestVolume)
				{
					bestVolume = volume;
					best = g;
				}
			}

			return best != null ? best.EntityId : 0;
		}

		/// <summary>Refreshes every leader's grid once a reconcile pass, before the pass republishes the members.</summary>
		private void RefreshLeaderGrids()
		{
			var seen = new HashSet<long>();
			foreach (var r in m_roster.All)
			{
				if (!r.InGroup || !seen.Add(r.GroupLeaderIdentityId))
					continue;
				var faction = MyAPIGateway.Session.Factions.TryGetFactionById(r.FactionId);
				var leader = LeaderBody(r.GroupLeaderIdentityId);
				m_leaderGrids[r.GroupLeaderIdentityId] = FindLeaderGrid(leader, faction);
				NoteLeaderVehicle(r.GroupLeaderIdentityId, leader);
			}
		}

		private long LeaderGrid(CrewRecord r)
		{
			long grid;
			return r.InGroup && m_leaderGrids.TryGetValue(r.GroupLeaderIdentityId, out grid) ? grid : 0;
		}

		/// <summary>The working faction medical room or survival kit nearest the leader within
		/// <see cref="SquadRules.JoinMeters"/>, or null.</summary>
		private IMyTerminalBlock KitNear(IMyCharacter leader, IMyFaction faction)
		{
			if (leader == null)
				return null;
			var at = leader.GetPosition();
			var sphere = new BoundingSphereD(at, SquadRules.JoinMeters);
			m_nearLeader.Clear();
			m_nearLeader.AddRange(MyAPIGateway.Entities.GetEntitiesInSphere(ref sphere));
			var done = new HashSet<long>();
			IMyTerminalBlock best = null;
			double bestDistance = double.MaxValue;
			foreach (var e in m_nearLeader)
			{
				var g = e as IMyCubeGrid;
				if (g == null || g.MarkedForClose || !done.Add(g.EntityId))
					continue;
				var kit = PostBlocks.NearestMedical(g, at, faction);
				if (kit == null || !done.Add(kit.EntityId))
					continue;
				double d = Vector3D.Distance(kit.GetPosition(), at);
				if (d <= SquadRules.JoinMeters && d < bestDistance)
				{
					bestDistance = d;
					best = kit;
				}
			}

			return best;
		}

		/// <summary>The squad's members: the faction's records this identity leads.</summary>
		private List<CrewRecord> SquadOf(long factionId, long leader)
		{
			var list = new List<CrewRecord>();
			foreach (var r in m_roster.ForFaction(factionId))
			{
				if (r.LeaderIdentityId == leader)
					list.Add(r);
			}

			return list;
		}

		/// <summary>The squad fields of a reconcile pass: whether the leader is still in the faction, present (online, alive
		/// and, for a deployed member, within reach), and has a kit near them to appear at.</summary>
		private void ObserveSquad(CrewRecord r, IMyFaction faction, IMyCharacter body, ref Observation o)
		{
			if (!r.InGroup || faction == null)
				return;
			long who = r.GroupLeaderIdentityId;
			o.LeaderInFaction = m_factions.IdentityExists(who) && FactionOps.IsMember(faction, who);
			var leader = LeaderBody(who);
			o.LeaderPresent = leader != null &&
				(r.State != CrewState.Deployed || body == null || Vector3D.Distance(leader.GetPosition(), body.GetPosition()) <= SquadRules.WaitMeters);
			if (r.State == CrewState.Standby && r.IsEscortVehicle)
			{
				// An escort vehicle's pilot comes back at its helm, as any posted crew member does when a player is near.
				var post = r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyTerminalBlock : null;
				o.SpawnNearLeader = PostBlocks.IsFactions(post, faction) && PlayerNear(post.GetPosition(), RedeployRange);
			}
			else if (r.State == CrewState.Standby && leader != null)
			{
				o.SpawnNearLeader = KitNear(leader, faction) != null;
			}
		}

		/// <summary>Squad decisions of the reconcile pass.</summary>
		private void ExecuteSquad(CrewRecord r, Decision d, IMyFaction faction, IMyCharacter body)
		{
			switch (d)
			{
				case Decision.SquadStandDown:
					Log.Info(r.Name + "'s squad leader left " + faction.Tag + "; standing down.");
					StandDown(r, faction, body);
					break;
				case Decision.SquadWait:
					if (body != null)
					{
						var at = body.GetPosition();
						if (SquadRules.Wait(r, at.X, at.Y, at.Z))
						{
							Publish(r);
							SayEvent(r, "squad-waiting", string.Empty);
							Log.Info(r.Name + " lost their squad leader; holding where they are.");
						}
					}

					break;
				case Decision.SquadResume:
					if (SquadRules.Resume(r))
					{
						Publish(r);
						SayEvent(r, "squad-resumed", string.Empty);
						Log.Info(r.Name + "'s squad leader is back; following again.");
					}

					break;
				case Decision.Redeploy:
				{
					string p = SpawnForSquad(r, faction, LeaderBody(r.GroupLeaderIdentityId));
					if (p != null)
						Log.Info(r.Name + " could not rejoin their squad: " + p);
					break;
				}
			}
		}

		/// <summary>
		/// Spawns a squad member at the faction medical room or survival kit nearest its leader, unanchored (no grid's
		/// guard squad), following. Returns null on success or the reason it failed.
		/// </summary>
		private string SpawnForSquad(CrewRecord r, IMyFaction faction, IMyCharacter leader)
		{
			m_spawnWantsAir = false;
			if (leader == null)
				return "their leader isn't here.";
			var kit = KitNear(leader, faction);
			if (kit == null)
				return "There's no working medical room or survival kit of your faction within " + (int)SquadRules.JoinMeters + " m of you for " + r.Name + " to come out of.";
			int cooldown;
			if (m_spawnCooldown.TryGetValue(kit.EntityId, out cooldown) && m_tick < cooldown)
				return "Someone just appeared at " + kit.CustomName + "; try again in a moment.";
			IMyRespawnComponent respawn;
			if (!kit.Components.TryGet(out respawn) || respawn == null)
				return kit.CustomName + " has no respawn point.";
			var tier = m_settings.Tier(r.Role, r.Tier);
			RollLooks(r);
			string model = SpawnModel(r, tier);
			string air = AirProblem(r, model, respawn.GetSpawnPosition(), 0, kit.CustomName);
			if (air != null)
				return air;
			m_airTold.Remove(r.Id);
			long characterId = m_bots.Spawn(model, respawn.GetSpawnPosition(), r.Name, faction.Tag, 0, tier.BotSubtype, tier.WeaponsContainer, PluginReady);
			m_spawnCooldown[kit.EntityId] = m_tick + SpawnCooldownTicks;
			var ch = characterId != 0 ? MyAPIGateway.Entities.GetEntityById(characterId) as IMyCharacter : null;
			if (ch == null)
				return "The game would not spawn " + r.Name + " (bot limit reached). Details are in SpaceEngineers.log.";

			CheckModel(r, ch, model);
			long botIdentity = IdentityOf(ch);
			long placeholder = r.IdentityId;
			r.State = CrewState.Deployed;
			r.HasDeployed = true;
			r.CharacterId = characterId;
			r.IdentityId = botIdentity;
			r.SpawnBlockId = kit.EntityId;
			r.Order = r.InEscort ? SquadOrder.None : SquadOrder.Follow;
			r.Waiting = false;
			RememberCrewIdentity(botIdentity);
			Grace(r);
			Track(ch);
			BackWithAir(r, kit.CustomName);
			ApplyColor(r, faction);
			Dress(r, ch);
			string missing = BotFactory.Equip(ch, r.Role, tier);
			if (missing != null)
				Log.Info(r.Name + " could not carry their " + missing + ".");
			PrepareBody(r, ch, kit);
			m_leaderGrids[r.GroupLeaderIdentityId] = FindLeaderGrid(leader, faction);
			Publish(r);
			if (placeholder != 0 && placeholder != botIdentity)
				FactionOps.Kick(faction, placeholder);
			Log.Info(r.Name + " appeared at " + kit.CustomName + " to join their squad.");
			return null;
		}

		private void HandleJoinSquad(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long identity)
		{
			var squad = SquadOf(faction.FactionId, identity);
			string other = r != null && r.InGroup && r.GroupLeaderIdentityId != identity ? IdentityName(r.GroupLeaderIdentityId) : null;
			string p = Rules.JoinSquadProblem(r, faction.FactionId, mayManage, identity, other, squad.Count, m_settings.MaxSquadSize);
			var leader = LeaderBody(identity);
			if (p == null && leader == null)
				p = "You need to be out and about (not dead) to lead a squad.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			bool alive = r.State == CrewState.Deployed && body != null && !body.IsDead && !body.MarkedForClose;
			if (alive && Vector3D.Distance(body.GetPosition(), leader.GetPosition()) <= SquadRules.JoinMeters)
			{
				SquadRules.Join(r, identity);
				m_leaderGrids[identity] = FindLeaderGrid(leader, faction);
				Publish(r);
				SayEvent(r, "squad-joined", string.Empty);
				Reply(sender, r.Name + " joins your squad and is on the way to you." + SquadAirNote(r));
				Log.Info(r.Name + " joined " + IdentityName(identity) + "'s squad from where they stood.");
				return;
			}

			if (KitNear(leader, faction) == null)
			{
				Reply(sender, "There's no working medical room or survival kit of your faction within " + (int)SquadRules.JoinMeters + " m of you for " + r.Name + " to come out of.");
				return;
			}

			SquadRules.Join(r, identity);
			if (alive)
			{
				TakeBodyAway(r, faction, body);
				r.State = CrewState.Standby;
			}

			string spawn = SpawnForSquad(r, faction, leader);
			if (spawn != null)
			{
				// Too little air at the kit (Phase 16): it stays in the squad on standby and comes out once there is air
				// (user, 2026-12-09: the leader hears why, and may stand it down to pick someone else).
				if (m_spawnWantsAir)
				{
					if (r.State == CrewState.Reserve)
						r.State = CrewState.Standby;
					spawn += " They stay in your squad and join you when there's air; to take someone else instead, stand " + r.Name + " down.";
				}
				else if (r.State == CrewState.Reserve)
				{
					SquadRules.Leave(r);
				}

				Reply(sender, spawn);
				return;
			}

			SayEvent(r, "squad-joined", string.Empty);
			Reply(sender, r.Name + " joins your squad: they're coming out of " + (MyAPIGateway.Entities.GetEntityById(r.SpawnBlockId) as IMyTerminalBlock)?.CustomName + "." + SquadAirNote(r));
			BroadcastPosts(faction.FactionId);
		}

		/// <summary>
		/// Takes a member out of its squad, back to its post (user, 2026-11-27): it walks back when the post is within
		/// <see cref="SquadRules.WalkBackMeters"/>, else stands by there (back when a player is near); without a usable
		/// post it goes to reserve.
		/// </summary>
		private string StandDown(CrewRecord r, IMyFaction faction, IMyCharacter body)
		{
			SquadRules.Leave(r);
			EscortRules.Leave(r);
			var post = r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyTerminalBlock : null;
			bool postOk = PostBlocks.IsFactions(post, faction);
			bool alive = r.State == CrewState.Deployed && body != null && !body.IsDead && !body.MarkedForClose;
			string text;
			if (postOk && alive && Vector3D.Distance(body.GetPosition(), post.GetPosition()) <= SquadRules.WalkBackMeters)
			{
				r.GridId = post.CubeGrid.EntityId;
				r.GridName = post.CubeGrid.DisplayName ?? string.Empty;
				Publish(r);
				text = r.Name + " heads back to their post, " + post.CustomName + ".";
			}
			else if (postOk)
			{
				if (alive)
					TakeBodyAway(r, faction, body);
				r.State = CrewState.Standby;
				r.GridId = post.CubeGrid.EntityId;
				r.GridName = post.CubeGrid.DisplayName ?? string.Empty;
				text = r.Name + " goes back to their post on " + r.GridName + "; they'll be there when someone is near.";
			}
			else
			{
				if (alive)
					TakeBodyAway(r, faction, body);
				ClearAssignment(r);
				text = r.Name + " goes back to reserve.";
			}

			Log.Info("Stood down: " + text);
			BroadcastPosts(faction.FactionId);
			return text;
		}

		/// <param name="named">The request names one crew member (the crew screen); otherwise the whole squad (chat).</param>
		private void HandleStandDown(ulong sender, IMyFaction faction, CrewRecord r, long identity, bool named)
		{
			if (named && r == null)
			{
				Reply(sender, Rules.StandDownProblem(null, faction.FactionId, identity));
				return;
			}

			// The escort's leader stands the whole escort down; a member only itself.
			var members = !named ? SquadOf(faction.FactionId, identity)
				: r.EscortRank == EscortRank.Leader && r.VipIdentityId == identity ? EscortOf(faction.FactionId, identity) : new List<CrewRecord> { r };
			if (members.Count == 0)
			{
				Reply(sender, "You have no squad.");
				return;
			}

			var lines = new List<string>();
			foreach (var m in members)
			{
				string p = Rules.StandDownProblem(m, faction.FactionId, identity);
				if (p != null)
				{
					lines.Add(p);
					continue;
				}

				var body = m.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(m.CharacterId) as IMyCharacter : null;
				SayEvent(m, "squad-stood-down", string.Empty);
				lines.Add(StandDown(m, faction, body));
			}

			Reply(sender, string.Join(" ", lines));
		}

		private void HandleSquadOrder(ulong sender, IMyFaction faction, long identity, Request q)
		{
			if (FieldRules.IsField(q.Order))
			{
				HandleFieldOrder(sender, faction, identity, q);
				return;
			}

			var squad = SquadOf(faction.FactionId, identity);
			var escort = q.Order == SquadOrder.Attack ? EscortOf(faction.FactionId, identity) : new List<CrewRecord>();
			var leader = LeaderBody(identity);
			string targetProblem = null;
			string targetName = string.Empty;
			if (q.Order == SquadOrder.Attack)
				targetProblem = TargetProblem(faction, leader, q.BlockId, out targetName);
			string p = Rules.OrderProblem(squad.Count + escort.Count, q.Order, targetProblem);
			if (p == null && leader == null)
				p = "You need to be out and about (not dead) to give orders.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			var at = leader.GetPosition();
			CrewRecord speaker = null;
			CrewRecord fighter = null;
			// The escort takes only the Attack (user, 2026-11-27); after it, it patrols again.
			foreach (var r in squad.Concat(escort))
			{
				SquadRules.Give(r, q.Order, q.BlockId, at.X, at.Y, at.Z);
				Publish(r);
				if (r.State != CrewState.Deployed)
					continue;
				if (speaker == null)
					speaker = r;
				if (fighter == null && SquadRules.Fights(r.Role))
					fighter = r;
			}

			// An attack is answered by a fighter; a squad of support crew only says it stays close (user, 2026-11-27).
			string eventName = "order-" + q.Order.ToString().ToLowerInvariant();
			if (q.Order == SquadOrder.Attack && fighter == null)
				eventName = "order-attack-support";
			else if (q.Order == SquadOrder.Attack)
				speaker = fighter;
			if (speaker != null)
				SayEvent(speaker, eventName, targetName);
			string who = squad.Count > 0 ? "Squad (" + squad.Count + ")" + (escort.Count > 0 ? " and escort (" + escort.Count + ")" : string.Empty) : "Escort (" + escort.Count + ")";
			Reply(sender, who + ": " + OrderText(q.Order, targetName) + ".");
		}

		private void HandleSquadStatus(ulong sender, IMyFaction faction, long identity)
		{
			var squad = SquadOf(faction.FactionId, identity);
			string escort = EscortStatus(faction, identity);
			if (squad.Count == 0)
			{
				Reply(sender, "You have no squad. Take crew into it from the crew screen (Crew button on any of your blocks)." + escort);
				return;
			}

			var leader = LeaderBody(identity);
			var sb = new StringBuilder("Your squad (" + squad.Count + " of " + m_settings.MaxSquadSize + "): ");
			for (int i = 0; i < squad.Count; i++)
			{
				var r = squad[i];
				var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
				var effective = SquadRules.Effective(r.Order, r.ResumeOrder, false, r.Role);
				var job = FieldRules.Job(r.Role, effective);
				string doing = r.State != CrewState.Deployed ? "on the way" : r.Waiting ? "waiting for you" : FieldRules.IsField(r.Order) && effective == SquadOrder.Hold ? "guarding the work"
					: job == FieldJob.Guard ? "looking after the squad at the work" : job == FieldJob.Collect ? "picking up and hauling" : OrderText(effective, string.Empty);
				if (i > 0)
					sb.Append("; ");
				sb.Append(r.Name).Append(" (").Append(CrewRoles.DisplayName(r.Role)).Append(", ").Append(doing);
				if (body != null && leader != null)
					sb.Append(", ").Append((int)Vector3D.Distance(body.GetPosition(), leader.GetPosition())).Append(" m");
				sb.Append(')');
			}

			Reply(sender, sb.Append('.').Append(escort).ToString());
		}

		/// <summary>A squad line from a member, in the words of its line sets, if work reports are on.</summary>
		private void SayEvent(CrewRecord r, string eventName, string detail)
		{
			if (r.State != CrewState.Deployed || !RadioLines.IsOn(m_settings, RadioKind.WorkReport))
				return;
			string text = m_radioLines.Line(Speaker(r), eventName, detail, string.Empty, m_rng.NextDouble());
			if (text != null)
				SpeakAs(r, text);
		}
	}
}
