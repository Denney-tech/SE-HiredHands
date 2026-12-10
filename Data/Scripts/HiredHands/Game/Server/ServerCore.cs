using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// The authoritative half: owns the roster, validates every request, spawns and removes bodies, and keeps each
	/// crew member's faction membership in step with its state (see Core.Reconciler for the rules).
	/// </summary>
	public partial class ServerCore
	{
		public const string SettingsFile = "Settings.xml";
		public const string StateFile = "Roster.txt";
		public const string CrewIdentitiesFile = "CrewIdentities.txt";

		private const int ReconcileInterval = 120;
		private const int GraceTicks = 180;
		private const int SpawnCooldownTicks = 120;

		private readonly IMyModContext m_mod;
		private readonly Roster m_roster = new Roster();
		private readonly FactionOps m_factions = new FactionOps();
		private readonly BotFactory m_bots = new BotFactory();
		private readonly HireOffers m_offers;
		private readonly Random m_rng = new Random();

		private readonly Dictionary<long, IMyCharacter> m_tracked = new Dictionary<long, IMyCharacter>();
		private readonly HashSet<string> m_died = new HashSet<string>();
		private readonly HashSet<string> m_recallRequested = new HashSet<string>();
		private readonly Dictionary<string, int> m_graceUntil = new Dictionary<string, int>();
		private readonly Dictionary<long, int> m_spawnCooldown = new Dictionary<long, int>();
		private readonly List<IMyPlayer> m_players = new List<IMyPlayer>();

		/// <summary>Admins told this session about a mod crew aren't supported under.</summary>
		private readonly HashSet<ulong> m_warnedAdmins = new HashSet<ulong>();

		private readonly List<Action> m_nextTick = new List<Action>();
		private readonly Announcements m_announcements = new Announcements();
		private readonly RadioScan m_radio = new RadioScan();
		private readonly PluginLink m_plugin = new PluginLink();
		private readonly ProjectionDesk m_projections;
		private readonly CrewIdentities m_crewIdentities = new CrewIdentities();
		private readonly RadioBook m_radioBook = new RadioBook();
		private readonly Dictionary<long, BanterClock> m_banter = new Dictionary<long, BanterClock>();

		/// <summary>That warning (<see cref="ModConflicts"/>), or null when no such mod is loaded.</summary>
		private string m_warnAdmins;
		private RadioCatalog m_radioLines = new RadioCatalog();
		private bool m_hooks;

		private Settings m_settings = new Settings();

		/// <summary>The redeploy range last reported as capped, so the log says it once per change.</summary>
		private int m_redeployCapLogged;
		private int m_tick;
		private int m_nextReconcile = 60;
		private int m_nextOfferRefresh = 600;

		public ServerCore(IMyModContext mod)
		{
			m_mod = mod;
			m_offers = new HireOffers(this);
			m_projections = new ProjectionDesk(m_plugin, Speak);
		}

		/// <summary>Whether the server plugin answered the handshake (roles that need it are offered only then).</summary>
		public bool PluginReady
		{
			get { return m_plugin.Handshake.Ready; }
		}

		/// <summary>
		/// RedeployRangeMeters, capped so redeployed crew stay inside the range at which the game removes bots far from
		/// players (<see cref="BotRemoval"/>): the plugin's range when it is present, the game's 400 m otherwise.
		/// </summary>
		private int RedeployRange
		{
			get
			{
				int removal = m_plugin.Handshake.BotRemovalRangeMeters;
				int range = BotRemoval.EffectiveRedeployRange(m_settings.RedeployRangeMeters, removal);
				if (range < m_settings.RedeployRangeMeters && range != m_redeployCapLogged)
				{
					m_redeployCapLogged = range;
					Log.Info("RedeployRangeMeters " + m_settings.RedeployRangeMeters + " is beyond the game's bot removal range (" + removal +
						" m), so crew redeploy within " + range + " m. The server plugin's BotRemovalRangeMeters raises it.");
				}

				return range;
			}
		}

		public static void NotifyIdentity(long identityId, string text)
		{
			ulong steamId = MyAPIGateway.Players.TryGetSteamId(identityId);
			if (steamId != 0)
				Reply(steamId, text);
		}

		public void Start()
		{
			LoadSettings();
			LoadRadioLines();
			foreach (var mod in MyAPIGateway.Session.Mods)
			{
				if (mod.PublishedFileId == ModConflicts.DailyNeeds)
				{
					m_warnAdmins = ModConflicts.DailyNeedsWarning;
					Log.Info(m_warnAdmins);
				}
			}

			if (m_settings.ScenarioHooks)
			{
				MyAPIGateway.Utilities.RegisterMessageHandler(TestHooks.Channel, OnHook);
				m_hooks = true;
				Log.Info("Scenario hooks are on (Settings.xml ScenarioHooks): test messages from the server process are accepted.");
			}
			string state = ReadWorldFile(StateFile);
			foreach (var r in RecordCodec.ReadAll(state))
				m_roster.Add(r);
			m_offers.Load(state);
			m_ledger.Load(state);
			m_memorial.Load(state);
			m_bots.Init(m_settings, m_mod.ModItem);
			ModelCatalog.FemaleModels = m_settings.FemaleModels;
			PostBlocks.KitchenBlocks = string.Join(",", m_settings.KitchenBlocks);
			m_bots.PluginPicks = () => m_plugin.Handshake.PicksModels;
			m_bots.PickModel = m_plugin.PickModel;
			m_offers.Start();
			m_plugin.Start();
			m_projections.Load(ReadWorldFile(ProjectionDesk.File));
			m_crewIdentities.ReadAll(ReadWorldFile(CrewIdentitiesFile));
			foreach (long id in m_crewIdentities.All)
				m_plugin.AddCrewIdentity(id);

			foreach (var r in m_roster.All)
			{
				if (r.State != CrewState.Deployed)
					continue;
				var ch = MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter;
				if (ch != null && !ch.IsDead && !ch.MarkedForClose)
					Track(ch);
			}

			Log.Info("Server started: " + m_roster.Count + " crew, " + CountOffers() + " open offers.");
		}

		public void Unload()
		{
			m_offers.Unload();
			m_plugin.Unload();
			KitItems.Clear();
			if (m_hooks)
				MyAPIGateway.Utilities.UnregisterMessageHandler(TestHooks.Channel, OnHook);
			m_hooks = false;
			foreach (var ch in m_tracked.Values)
			{
				ch.CharacterDied -= OnCharacterDied;
				ch.OnClose -= OnCharacterClosed;
			}

			m_tracked.Clear();
		}

		public void Save()
		{
			var sb = new System.Text.StringBuilder();
			sb.Append(RecordCodec.WriteAll(m_roster.All));
			sb.Append(Offer.WriteAll(m_offers.Offers));
			sb.Append(m_ledger.WriteAll());
			sb.Append(m_memorial.WriteAll());
			WriteWorldFile(StateFile, sb.ToString());
			WriteWorldFile(ProjectionDesk.File, m_projections.Save());
			WriteWorldFile(CrewIdentitiesFile, m_crewIdentities.WriteAll());
		}

		public void Update()
		{
			m_tick++;
			if (m_nextTick.Count > 0)
			{
				var actions = new List<Action>(m_nextTick);
				m_nextTick.Clear();
				foreach (var a in actions)
					a();
			}

			m_offers.ProcessPending();
			m_plugin.Update(m_tick);

			// Plugin events: the projection prompt, and the role's radio line for greetings and work reports.
			foreach (var kv in m_plugin.TakeVitals())
				KeepVitals(m_roster.FindByIdentity(kv.Key), kv.Value);
			foreach (var e in m_plugin.TakeEvents())
			{
				NoteDeal(e);
				if (OnWageEvent(e))
					continue;
				if (e.EventName == PluginProtocol.ProjectionAvailableEvent)
					m_projections.OnPrompt(e, m_roster.FindByIdentity(e.IdentityId));
				else if (e.EventName == PluginProtocol.EscortThreatEvent)
					OnEscortThreat(e);
				else if (e.EventName == SurvivalRules.NoAirStandbyEvent)
					OnNoAirStandby(e);
				else if (FieldRules.IsMarked(e.EventName))
					OnFieldReport(e);
				else
					SayReport(e);
			}

			m_projections.Update(m_tick);
			HelmTick();
			if (m_tick >= m_nextReconcile)
			{
				m_nextReconcile = m_tick + ReconcileInterval;
				ReconcileAll();
			}

			if (m_announcements.Count > 0)
				Announce();
			if (m_tick % 60 == 0)
			{
				BanterTick();
				WagesTick();
				if (!PluginReady)
					CareTick();
			}

			if (m_tick % 3600 == 0)
				m_offers.GuardHook();
			if (m_warnAdmins != null && m_tick % 600 == 0)
				WarnAdmins();

			if (m_tick >= m_nextOfferRefresh)
			{
				m_nextOfferRefresh = m_tick + (m_settings.OfferRefreshMinutes * 60 * 60);
				m_offers.TopUp(m_settings);
			}
		}

		public void OnMessage(string text, ulong sender)
		{
			var q = MessageCodec.Decode(text) as Request;
			if (q == null)
				return;
			long identity = MyAPIGateway.Players.TryGetIdentityId(sender);
			if (identity == 0)
				return;
			HandleRequest(q, identity, sender);
		}

		public string HireProblem(long identityId, Offer offer)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetPlayerFaction(identityId);
			bool inPlayerFaction = FactionOps.IsPlayerFaction(faction);
			int count = inPlayerFaction ? m_roster.CountForFaction(faction.FactionId) : 0;
			bool isLeader = inPlayerFaction && FactionOps.IsLeader(faction, identityId);
			string p = Rules.HireProblem(inPlayerFaction, isLeader, m_settings.HireLeadersOnly, count, m_settings.MaxCrewPerFaction);
			if (p != null || offer == null)
				return p;
			var role = m_settings.Role(offer.Role);
			return Rules.RoleHireProblem(offer.Role, role.Enabled, PluginReady, m_roster.CountRole(faction.FactionId, offer.Role), role.MaxPerFaction);
		}

		/// <summary>Called by HireOffers once the fee is paid.</summary>
		public CrewRecord AddHire(long hirerIdentity, Offer offer)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetPlayerFaction(hirerIdentity);
			if (faction == null)
				return null;
			string name = offer.Name;
			for (int n = 2; m_roster.NameTaken(faction.FactionId, name); n++)
				name = offer.Name + " " + n;
			var r = new CrewRecord
			{
				Id = Guid.NewGuid().ToString("N"),
				Name = name,
				FactionId = faction.FactionId,
				State = CrewState.Reserve,
				Price = offer.Price,
				Role = offer.Role,
				Tier = offer.Tier,
				HiredFrom = offer.StationName,
				HiredAtSeconds = (long)MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds,
			};
			RollLooks(r);
			m_roster.Add(r);
			m_factions.RefreshIdentities();
			r.IdentityId = m_factions.EnsurePlaceholder(faction, r.Name, m_roster);
			Grace(r);
			string title = m_settings.Tier(r.Role, r.Tier).Name + " " + CrewRoles.DisplayName(r.Role);
			Log.Info("Hired " + r.Name + " (" + title + ") for " + faction.Tag + " at " + offer.Price + " SC.");
			m_ledger.Add(faction.FactionId, LedgerCategory.Hiring, -offer.Price);
			NotifyFaction(faction.FactionId, r.Name + ", " + title + ", has joined " + faction.Tag + ". Post them with the Crew button on a block of yours.");
			return r;
		}

		/// <summary>Sends <paramref name="text"/> to the faction's connected players; whether anyone got it.</summary>
		public bool NotifyFaction(long factionId, string text)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(factionId);
			if (faction == null)
				return false;
			m_players.Clear();
			MyAPIGateway.Players.GetPlayers(m_players);
			bool told = false;
			foreach (var p in m_players)
			{
				if (!p.IsBot && faction.Members.ContainsKey(p.IdentityId))
				{
					Reply(p.SteamUserId, text);
					told = true;
				}
			}

			return told;
		}

		private static void ApplyColor(CrewRecord r, IMyFaction faction)
		{
			if (r.IdentityId == 0)
				return;
			Vector3 mask = r.HasColor
				? MyColorPickerConstants.HSVToHSVOffset(new Vector3(r.Hue, r.Saturation, r.Value))
				: faction.CustomColor;
			MyVisualScriptLogicProvider.SetPlayersColorInHSV(r.IdentityId, mask);
		}

		private static long IdentityOf(IMyCharacter ch)
		{
			if (ch.ControllerInfo != null && ch.ControllerInfo.ControllingIdentityId != 0)
				return ch.ControllerInfo.ControllingIdentityId;
			var players = new List<IMyPlayer>();
			MyAPIGateway.Players.GetPlayers(players, p => p.Character == ch);
			return players.Count > 0 ? players[0].IdentityId : 0;
		}

		/// <summary>Back to reserve, which also takes the member out of any squad.</summary>
		private static void ClearAssignment(CrewRecord r)
		{
			SquadRules.Leave(r);
			EscortRules.Leave(r);
			r.State = CrewState.Reserve;
			r.GridId = 0;
			r.SpawnBlockId = 0;
			r.PostId = 0;
			r.BedId = 0;
			r.GridName = string.Empty;
		}

		private static void Reply(ulong steamId, string text)
		{
			if (steamId == 0)
				Log.Info("Reply: " + text);
			else
				Net.SendToClient(steamId, MessageCodec.EncodeNotice(text));
		}

		private static string ReadWorldFile(string name)
		{
			if (!MyAPIGateway.Utilities.FileExistsInWorldStorage(name, typeof(HiredHandsSession)))
				return string.Empty;
			using (var reader = MyAPIGateway.Utilities.ReadFileInWorldStorage(name, typeof(HiredHandsSession)))
				return reader.ReadToEnd();
		}

		/// <summary>Keeps a body's reported levels on its record, so the next body starts with them (Phase 11).</summary>
		private static void KeepVitals(CrewRecord r, string vitals)
		{
			if (r == null || string.IsNullOrEmpty(vitals) || r.Vitals == vitals)
				return;
			r.Vitals = vitals;
		}

		private static void WriteWorldFile(string name, string text)
		{
			using (var writer = MyAPIGateway.Utilities.WriteFileInWorldStorage(name, typeof(HiredHandsSession)))
				writer.Write(text);
		}

		/// <summary>The crew member as the line sets see it: the model its body wears (else the one picked for it).</summary>
		private static RadioSpeaker Speaker(CrewRecord r)
		{
			var speaker = new RadioSpeaker { Role = r.Role, Name = FirstName(r.Name), Mood = Morale.MoodOf(r.Morale) };
			var body = MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter;
			var def = body != null ? body.Definition as MyCharacterDefinition : null;
			if (def == null && !string.IsNullOrEmpty(r.Model))
			{
				foreach (var c in MyDefinitionManager.Static.Characters)
				{
					if (c != null && c.Name == r.Model)
						def = c;
				}
			}

			if (def != null)
			{
				speaker.Gender = ModelCatalog.Gender(def);
				speaker.Models.Add(def.Name ?? string.Empty);
				speaker.Models.Add(def.Id.SubtypeName);
			}

			return speaker;
		}

		private void HandleAssign(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long blockId, int watch)
		{
			var block = MyAPIGateway.Entities.GetEntityById(blockId) as IMyTerminalBlock;
			string blockProblem = PostBlocks.Problem(block, faction);
			if (blockProblem == null && r != null)
				blockProblem = Rules.PostProblem(r, PostBlocks.Kind(block), Holder(faction.FactionId, blockId, false));
			long gridId = block != null ? block.CubeGrid.EntityId : 0;
			int onGrid = m_roster.CountAssignedToGrid(gridId);
			int roleOnGrid = r != null ? m_roster.CountRoleOnGrid(gridId, r.Role) : 0;
			int roleCap = r != null ? m_settings.Role(r.Role).MaxPerGrid : 0;
			string p = Rules.AssignProblem(r, faction.FactionId, mayManage, blockProblem, gridId, onGrid, m_settings.MaxAssignedPerGrid, roleOnGrid, roleCap);
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			var before = r.Clone();
			if (r.GridId != gridId)
				r.BedId = 0;
			r.PostId = blockId;
			r.GridId = gridId;
			r.GridName = block.CubeGrid.DisplayName ?? string.Empty;
			r.Watch = Math.Max(0, Math.Min(Routine.Watches - 1, watch));
			p = TrySpawn(r, faction);
			if (p != null && m_spawnWantsAir)
			{
				// No air there for a crew member without a helmet (user, 2026-12-07): the post is kept with a warning,
				// and it appears once the air is breathable.
				r.State = CrewState.Standby;
				BroadcastPosts(faction.FactionId);
				Reply(sender, r.Name + " takes the post " + block.CustomName + " on " + r.GridName + ", watch " + (r.Watch + 1) + ". " + p);
				return;
			}

			if (p != null)
			{
				r.PostId = before.PostId;
				r.BedId = before.BedId;
				r.GridId = before.GridId;
				r.GridName = before.GridName;
				r.Watch = before.Watch;
				Reply(sender, p);
				return;
			}

			BroadcastPosts(faction.FactionId);
			Reply(sender, r.Name + " reports for duty at " + block.CustomName + " on " + r.GridName + ", watch " + (r.Watch + 1) + ".");
		}

		private void HandleAppearance(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, Request q)
		{
			string p = Rules.ManageProblem(r, faction.FactionId, mayManage);
			if (p == null && !string.IsNullOrEmpty(q.Model) && !BotFactory.IsHumanoidModel(q.Model))
				p = "The character model '" + q.Model + "' is not available in this world.";
			if (p == null && r != null)
				p = Rules.ModelProblem(r, q.Model, ModelCatalog.MaxHealth(q.Model), HealthBand.Of(m_settings.Tier(r.Role, r.Tier)));
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			bool modelChanged = (r.Model ?? string.Empty) != (q.Model ?? string.Empty);
			r.Model = q.Model ?? string.Empty;
			r.HasColor = q.HasColor;
			r.Hue = q.Hue;
			r.Saturation = q.Saturation;
			r.Value = q.Value;
			if (r.State == CrewState.Deployed)
				ApplyColor(r, faction);
			string note = modelChanged && r.State == CrewState.Deployed ? " The new model shows on their next deployment." : string.Empty;
			if (modelChanged && !m_bots.CanChooseModel(m_settings.Tier(r.Role, r.Tier).BotSubtype))
				note = " Their tier's BotSubtype setting does not allow picking models.";
			string air = modelChanged ? Rules.AirNote(r, r.Model, ModelCatalog.NeedsOxygen(r.Model), MyAPIGateway.Session.SessionSettings.EnableOxygen) : null;
			if (air != null)
				note += " " + air;
			Reply(sender, r.Name + "'s appearance was updated." + note);
		}

		private void ReconcileAll()
		{
			m_factions.RefreshIdentities();
			RefreshLeaderGrids();
			EscortPass();
			foreach (var r in new List<CrewRecord>(m_roster.All))
			{
				Reconcile(r);
				RememberCrewIdentity(r.IdentityId);
				if (r.State == CrewState.Deployed && m_roster.Get(r.Id) != null)
					Publish(r);
			}
		}

		/// <summary>Keeps every identity used for crew, for the plugin's ownership pass (<see cref="CrewIdentities"/>).</summary>
		private void RememberCrewIdentity(long identityId)
		{
			if (m_crewIdentities.Add(identityId))
				m_plugin.AddCrewIdentity(identityId);
		}

		private void Reconcile(CrewRecord r)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(r.FactionId);
			var ch = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			var block = r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyTerminalBlock : null;
			var bed = r.BedId != 0 ? MyAPIGateway.Entities.GetEntityById(r.BedId) as IMyTerminalBlock : null;
			var grid = block != null ? block.CubeGrid : null;

			// A post on a grid that split or merged follows its block.
			if (grid != null && !grid.MarkedForClose && grid.EntityId != r.GridId && r.IsAssigned)
			{
				r.GridId = grid.EntityId;
				r.GridName = grid.DisplayName ?? string.Empty;
			}

			int grace;
			var o = new Observation
			{
				FactionExists = faction != null,
				IdentityExists = m_factions.IdentityExists(r.IdentityId),
				IdentityIsMember = FactionOps.IsMember(faction, r.IdentityId),
				BodyAlive = ch != null && !ch.IsDead && !ch.MarkedForClose,
				BodyDied = m_died.Contains(r.Id),
				RecallRequested = m_recallRequested.Contains(r.Id),
				GridExists = grid != null && !grid.MarkedForClose,
				PostUsable = PostBlocks.IsFactions(block, faction),
				BedGone = r.BedId != 0 && !PostBlocks.IsFactions(bed, faction),
				InGrace = m_graceUntil.TryGetValue(r.Id, out grace) && m_tick < grace,
			};
			if (r.State == CrewState.Standby && o.PostUsable)
				o.PlayerNear = PlayerNear(block.GetPosition(), RedeployRange);
			ObserveSquad(r, faction, ch, ref o);

			var decision = Reconciler.Decide(r, o);
			if (decision != Decision.Keep)
			{
				Execute(r, decision, faction, ch, block);
				BroadcastPosts(r.FactionId);
			}
		}

		private void Execute(CrewRecord r, Decision d, IMyFaction faction, IMyCharacter body, IMyTerminalBlock block)
		{
			switch (d)
			{
				case Decision.FactionGone:
					RemoveBody(body);
					m_plugin.Forget(r.IdentityId);
					Forget(r);
					Log.Info(r.Name + " left: their faction no longer exists.");
					break;

				case Decision.Died:
					Remember(r, faction);
					FactionOps.Kick(faction, r.IdentityId);
					m_plugin.Forget(r.IdentityId);
					Forget(r);
					Log.Info(r.Name + " (" + faction.Tag + ") was killed.");
					NotifyFaction(r.FactionId, r.Name + " was killed in action on " + r.GridName + ".");
					break;

				case Decision.KickedByFaction:
					RemoveBody(body);
					m_plugin.Forget(r.IdentityId);
					Forget(r);
					Log.Info(r.Name + " was removed from " + faction.Tag + " through the faction screen.");
					NotifyFaction(r.FactionId, r.Name + " was removed from the faction and has left.");
					break;

				case Decision.CreatePlaceholder:
					r.IdentityId = m_factions.EnsurePlaceholder(faction, r.Name, m_roster);
					Grace(r);
					break;

				case Decision.BodyLostToStandby:
				case Decision.BodyLostToReserve:
				{
					long botIdentity = r.IdentityId;
					m_plugin.Forget(botIdentity);
					Silence(r);
					Untrack(r.CharacterId);
					r.CharacterId = 0;
					r.IdentityId = m_factions.EnsurePlaceholder(faction, r.Name, m_roster);
					FactionOps.Kick(faction, botIdentity);
					Grace(r);
					if (d == Decision.BodyLostToStandby && r.InGroup)
					{
						r.State = CrewState.Standby;
						Log.Info(r.Name + " lost their body; they'll rejoin their squad at a kit near their leader.");
					}
					else if (d == Decision.BodyLostToStandby)
					{
						r.State = CrewState.Standby;
						m_announcements.Add(r.FactionId, faction.Tag, r.GridId, r.PostId, r.GridName, false, r.Name);
						Log.Info(r.Name + " lost their body on " + r.GridName + "; standing by until a player comes near.");
					}
					else
					{
						NotifyFaction(r.FactionId, r.Name + " lost their post on " + r.GridName + " and returned to reserve.");
						ClearAssignment(r);
					}

					break;
				}

				case Decision.RecallBody:
					m_recallRequested.Remove(r.Id);
					TakeBodyAway(r, faction, body);
					ClearAssignment(r);
					break;

				case Decision.PostGone:
				{
					string grid = r.GridName;
					if (r.State == CrewState.Deployed)
						TakeBodyAway(r, faction, body);
					ClearAssignment(r);
					Log.Info(r.Name + "'s post on " + grid + " is gone; back in reserve.");
					NotifyFaction(r.FactionId, r.Name + "'s post on " + grid + " is gone, so they returned to reserve.");
					break;
				}

				case Decision.BedGone:
					r.BedId = 0;
					Publish(r);
					Log.Info(r.Name + "'s bed on " + r.GridName + " is gone.");
					NotifyFaction(r.FactionId, r.Name + "'s bed on " + r.GridName + " is gone; they'll sleep on the floor at their post.");
					break;

				case Decision.SquadStandDown:
				case Decision.SquadWait:
				case Decision.SquadResume:
					ExecuteSquad(r, d, faction, body);
					break;

				case Decision.Redeploy:
					if (r.InGroup && !r.IsEscortVehicle)
					{
						ExecuteSquad(r, d, faction, body);
					}
					else
					{
						string why = TrySpawn(r, faction);
						if (why == null)
						{
							m_announcements.Add(r.FactionId, faction.Tag, r.GridId, r.PostId, r.GridName, true, r.Name);
							Log.Info(r.Name + " redeployed on " + r.GridName + ".");
						}
						else if (why.StartsWith("The game would not spawn", System.StringComparison.Ordinal))
						{
							TellRefusal(r, why);
						}
					}

					break;
			}
		}

		/// <summary>
		/// Spawns <paramref name="r"/> for its post (<see cref="SpawnRules"/>): the first time at the medical room or
		/// survival kit nearest its post, later at its bed when it has one, else there; beside the post with neither.
		/// It joins its post grid's squad. Returns null on success or the reason it failed.
		/// </summary>
		private string TrySpawn(CrewRecord r, IMyFaction faction)
		{
			m_spawnWantsAir = false;
			var post = MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyTerminalBlock;
			if (post == null || post.MarkedForClose)
				return r.Name + "'s post no longer exists.";
			var bed = r.BedId != 0 ? MyAPIGateway.Entities.GetEntityById(r.BedId) as IMyTerminalBlock : null;
			var bedSpot = MatrixD.Identity;
			bool bedOk = bed != null && bed.IsFunctional && PostBlocks.IsFactions(bed, faction) && PostBlocks.TryFindStandSpot(bed, out bedSpot);
			var medical = PostBlocks.NearestMedical(post.CubeGrid, post.GetPosition(), faction);
			MatrixD postSpot;
			bool postOk = PostBlocks.TryFindStandSpot(post, out postSpot);

			IMyTerminalBlock from;
			MatrixD at;
			switch (SpawnRules.Choose(!r.HasDeployed, bedOk, medical != null, postOk))
			{
				case SpawnPoint.Bed:
					from = bed;
					at = bedSpot;
					break;
				case SpawnPoint.Medical:
				{
					IMyRespawnComponent respawn;
					if (!medical.Components.TryGet(out respawn) || respawn == null)
						return medical.CustomName + " has no respawn point.";
					from = medical;
					at = respawn.GetSpawnPosition();
					break;
				}

				case SpawnPoint.Post:
					from = post;
					at = postSpot;
					break;
				default:
					return "There's nowhere for " + r.Name + " to appear: no working medical room or survival kit on " +
						post.CubeGrid.DisplayName + ", and no free floor beside " + post.CustomName + ".";
			}

			// A pilot with a flight under way, crewing an escort vehicle, or without the plugin (its only job) appears in
			// its helm seat: a spawn there, not a teleport (user, 2026-11-27: the pilot reappears seated at the helm).
			var helmSeat = post as IMyCockpit;
			bool seatAtHelm = r.Role == CrewRole.Pilot && helmSeat != null && helmSeat.CanControlShip && helmSeat.Pilot == null && helmSeat.IsFunctional
				&& (r.Flying || r.IsEscortVehicle || !PluginReady);
			if (seatAtHelm)
			{
				// Beside the seat, then into it: the seat records where its pilot sat down from as the way out (a bot
				// gets out there unchecked), and the seat's own matrix is inside the block.
				from = post;
				at = postOk ? postSpot : post.WorldMatrix;
			}

			int cooldown;
			if (m_spawnCooldown.TryGetValue(from.EntityId, out cooldown) && m_tick < cooldown)
				return "Someone just appeared at " + from.CustomName + "; try again in a moment.";
			var tier = m_settings.Tier(r.Role, r.Tier);
			RollLooks(r);
			string model = SpawnModel(r, tier);
			string air = AirProblem(r, model, at, seatAtHelm ? helmSeat.EntityId : 0, from.CustomName);
			if (air != null)
				return air;

			long characterId = m_bots.Spawn(model, at, r.Name, faction.Tag, post.CubeGrid.EntityId, tier.BotSubtype, tier.WeaponsContainer, PluginReady);
			m_spawnCooldown[from.EntityId] = m_tick + SpawnCooldownTicks;
			var ch = characterId != 0 ? MyAPIGateway.Entities.GetEntityById(characterId) as IMyCharacter : null;
			if (ch == null)
				return Refusal(r, faction, post.CubeGrid);
			ForgetRefusals(r);

			CheckModel(r, ch, model);
			long botIdentity = IdentityOf(ch);
			long placeholder = r.IdentityId;
			r.State = CrewState.Deployed;
			r.HasDeployed = true;
			r.CharacterId = characterId;
			r.IdentityId = botIdentity;
			RememberCrewIdentity(botIdentity);
			r.GridId = post.CubeGrid.EntityId;
			r.SpawnBlockId = from.EntityId;
			r.GridName = post.CubeGrid.DisplayName ?? string.Empty;
			Grace(r);
			Track(ch);
			ApplyColor(r, faction);
			Dress(r, ch);
			string missing = BotFactory.Equip(ch, r.Role, tier);
			if (missing != null)
				Log.Info(r.Name + " could not carry their " + missing + ".");
			PrepareBody(r, ch, from);
			if (seatAtHelm)
				helmSeat.AttachPilot(ch);
			Publish(r);
			if (placeholder != 0 && placeholder != botIdentity)
				FactionOps.Kick(faction, placeholder);
			m_airTold.Remove(r.Id);
			BackWithAir(r, from.CustomName);
			Log.Info(r.Name + " appeared at " + from.CustomName + " (" + (seatAtHelm ? "seated at the helm" : from == bed ? "bed" : from == medical ? "medical" : "post") + ") for their post " + post.CustomName + ".");
			return null;
		}

		/// <summary>Rolls what the record doesn't have yet: a model from the tier's Models that is loaded, sealed and in
		/// its health band (none: the bot definition's own), and a skin set from its Skins (kept for good). A model
		/// without a helmet is never rolled: only a player picks one (Phase 16).</summary>
		private void RollLooks(CrewRecord r)
		{
			var tier = m_settings.Tier(r.Role, r.Tier);
			var band = HealthBand.Of(tier);
			if (string.IsNullOrEmpty(r.Model))
				r.Model = Looks.RollModel(tier, m => BotFactory.IsHumanoidModel(m) && !ModelCatalog.NeedsOxygen(m) && band.Fits(ModelCatalog.MaxHealth(m)), m_rng);
			if (string.IsNullOrEmpty(r.Skin) || (Looks.HasSkin(r.Skin) && !ModelCatalog.SkinExists(r.Skin)))
				r.Skin = Looks.RollSkin(tier, ModelCatalog.SkinExists, m_rng);
		}

		/// <summary>Puts the record's skin on a new body when its model wears vanilla skins (the NPC suits, Settings'
		/// SkinModels); other models keep their own look.</summary>
		private void Dress(CrewRecord r, IMyCharacter body)
		{
			var def = body.Definition as MyCharacterDefinition;
			string model = def != null ? def.Name : string.Empty;
			bool listed = m_settings.SkinModels.Contains(model);
			if (!Looks.HasSkin(r.Skin) || !(listed || ModelCatalog.HasNpcSkins(model)))
				return;
			int parts = BotFactory.ApplySkin(body, r.Skin, listed);
			if (parts == 0)
				Log.Info(r.Name + " could not wear the " + r.Skin + " skin on " + model + ".");
		}

		/// <summary>
		/// Any human player of any faction who controls something within range: the same players whose distance the
		/// game's fauna cleanup measures before removing bots (MySpaceFaunaComponent), so hostile visitors bring the
		/// defenders back too.
		/// </summary>
		private bool PlayerNear(Vector3D position, double range)
		{
			m_players.Clear();
			MyAPIGateway.Players.GetPlayers(m_players);
			double r2 = range * range;
			foreach (var p in m_players)
			{
				if (p.IsBot || p.Controller == null || p.Controller.ControlledEntity == null)
					continue;
				if (Vector3D.DistanceSquared(p.GetPosition(), position) <= r2)
					return true;
			}

			return false;
		}

		/// <summary>
		/// Speaks the queued standby and back-on-duty lines from each crew block. Only faction members the line
		/// reaches by suit radio or the antenna network (<see cref="RadioReach"/>) get it; the rest never do.
		/// </summary>
		private void Announce()
		{
			foreach (var a in m_announcements.Take())
			{
				var faction = MyAPIGateway.Session.Factions.TryGetFactionById(a.FactionId);
				var block = MyAPIGateway.Entities.GetEntityById(a.BlockId) as IMyTerminalBlock;
				if (faction == null || block == null || block.MarkedForClose)
					continue;
				Speak(faction, Announcements.Author(faction.Tag, a.Names[0]), Announcements.Text(a, RedeployRange), block);
			}
		}

		/// <summary>Says a deployed crew member's report in the words of the line sets that match it (its role, its
		/// character's gender and model; <see cref="RadioCatalog"/>), if that kind is switched on, from its spawn block;
		/// the same report at most once a minute.</summary>
		private void SayReport(PluginMessage e)
		{
			var kind = m_radioLines.KindOf(e.EventName);
			if (kind == RadioKind.None || !RadioLines.IsOn(m_settings, kind))
				return;
			var r = m_roster.FindByIdentity(e.IdentityId);
			if (r == null || r.State != CrewState.Deployed)
				return;
			string text = m_radioLines.Line(Speaker(r), e.EventName, e.Detail, e.Listener, m_rng.NextDouble());
			if (text == null || (kind == RadioKind.WorkReport && !m_radioBook.TrySay(r.Id, e.EventName, m_tick / 60.0)))
				return;
			SpeakAs(r, text);
		}

		/// <summary>A radio line from a block: only faction members it reaches (<see cref="RadioReach"/>) hear it.</summary>
		private void Speak(IMyFaction faction, string author, string text, IMyCubeBlock block)
		{
			if (faction == null || block == null || block.MarkedForClose)
				return;
			Speak(faction, author, text, block.GetPosition(), block.CubeGrid);
		}

		/// <summary>A radio line from a point, on <paramref name="grid"/>'s antenna network if it has one.</summary>
		private void Speak(IMyFaction faction, string author, string text, Vector3D at, IMyCubeGrid grid)
		{
			var heard = Hearers(faction, at, grid);
			var line = new ChatLine { Author = author, Text = text };
			string encoded = MessageCodec.EncodeChat(line);
			int sent = 0;
			foreach (long identity in heard)
			{
				ulong steamId = faction.Members.ContainsKey(identity) ? MyAPIGateway.Players.TryGetSteamId(identity) : 0;
				if (steamId == 0)
					continue;
				Net.SendToClient(steamId, encoded);
				sent++;
			}

			Log.Info(line.Author + ": " + line.Text + " (heard by " + sent + " member(s))");
		}

		private void Track(IMyCharacter ch)
		{
			if (m_tracked.ContainsKey(ch.EntityId))
				return;
			m_tracked[ch.EntityId] = ch;
			ch.CharacterDied += OnCharacterDied;
			ch.OnClose += OnCharacterClosed;
		}

		private void Untrack(long characterId)
		{
			IMyCharacter ch;
			if (!m_tracked.TryGetValue(characterId, out ch))
				return;
			m_tracked.Remove(characterId);
			ch.CharacterDied -= OnCharacterDied;
			ch.OnClose -= OnCharacterClosed;
		}

		private void OnCharacterDied(IMyCharacter ch)
		{
			var r = m_roster.FindByCharacter(ch.EntityId);
			if (r == null)
				return;
			m_died.Add(r.Id);
			m_nextReconcile = m_tick + 1;
		}

		private void OnCharacterClosed(IMyEntity e)
		{
			// Only tracked bodies get here (RemoveBody untracks first), so this one closed without our asking:
			// the next pass sees no body and decides between death and standby.
			Untrack(e.EntityId);
			m_nextReconcile = m_tick + 1;
		}

		private void RemoveBody(IMyCharacter body)
		{
			if (body == null || body.MarkedForClose)
				return;
			Untrack(body.EntityId);
			body.Close();
		}

		private void Forget(CrewRecord r)
		{
			Untrack(r.CharacterId);
			m_died.Remove(r.Id);
			m_recallRequested.Remove(r.Id);
			m_graceUntil.Remove(r.Id);
			m_careLast.Remove(r.Id);
			m_careHurtUntil.Remove(r.Id);
			m_careSaidLow.Remove(r.Id);
			m_roster.Remove(r.Id);
		}

		private void Grace(CrewRecord r)
		{
			m_graceUntil[r.Id] = m_tick + GraceTicks;
		}

		private void SendView(ulong steamId, IMyFaction faction, long identity, long blockId)
		{
			var block = blockId != 0 ? MyAPIGateway.Entities.GetEntityById(blockId) as IMyTerminalBlock : null;
			var view = new RosterView
			{
				FactionId = faction.FactionId,
				FactionTag = faction.Tag,
				BlockId = blockId,
				GridId = block != null ? block.CubeGrid.EntityId : 0,
				GridName = block != null ? block.CubeGrid.DisplayName ?? string.Empty : string.Empty,
				BlockProblem = PostBlocks.Problem(block, faction) ?? string.Empty,
				BlockKind = PostBlocks.Kind(block),
				FactionCap = m_settings.MaxCrewPerFaction,
				GridCap = m_settings.MaxAssignedPerGrid,
				CanManage = !m_settings.ManageLeadersOnly || FactionOps.IsLeader(faction, identity),
				ViewerIdentityId = identity,
				MaxSquad = m_settings.MaxSquadSize,
				Wages = m_settings.Wages,
			};
			for (int i = 0; i < CrewRoles.Count; i++)
				view.RoleGridCaps.Add(m_settings.Role((CrewRole)i).MaxPerGrid);
			foreach (var r in m_roster.ForFaction(faction.FactionId))
			{
				view.Records.Add(r.Clone());
				view.Titles[r.Id] = m_settings.Tier(r.Role, r.Tier).Name + " " + CrewRoles.DisplayName(r.Role);
				if (r.Role != CrewRole.Broker && Procurement.Orders(r.Role, m_settings.Tier(r.Role, r.Tier).Plans))
					view.Orderers.Add(r.Id);
				view.Bands[r.Id] = HealthBand.Of(m_settings.Tier(r.Role, r.Tier));
				AddBlockName(view, r.PostId);
				AddBlockName(view, r.BedId);
				if (r.InGroup && !view.LeaderNames.ContainsKey(r.GroupLeaderIdentityId))
					view.LeaderNames[r.GroupLeaderIdentityId] = IdentityName(r.GroupLeaderIdentityId);
				view.Pay[r.Id] = m_settings.WageOf(r.Role, r.Tier);
				view.NextTierDays[r.Id] = r.Tier + 1 < m_settings.TierCount(r.Role) ? m_settings.ExperienceFor(r.Role, r.Tier + 1) : 0;
			}

			AddWageLines(view, faction);
			if (steamId != 0)
				Net.SendToClient(steamId, MessageCodec.EncodeView(view));
		}

		private int CountOffers()
		{
			int n = 0;
			foreach (var o in m_offers.Offers)
				n++;
			return n;
		}

		/// <summary>
		/// Reads Settings.xml, then writes it back with every setting so admins can see what exists. A file that
		/// does not parse is left untouched for the admin to fix, and the defaults are used until then.
		/// </summary>
		private void LoadSettings()
		{
			string xml = ReadWorldFile(SettingsFile);
			bool rewrite = true;
			m_settings = new Settings();
			if (xml.Trim().Length > 0)
			{
				try
				{
					m_settings = MyAPIGateway.Utilities.SerializeFromXML<Settings>(xml) ?? new Settings();
				}
				catch (Exception e)
				{
					Log.Info(SettingsFile + " could not be read, so the defaults are in use and the file was left as it is: " + e.Message);
					rewrite = false;
				}
			}

			var warnings = new List<string>();
			m_settings.Validate(warnings);
			foreach (var w in warnings)
				Log.Info(w);
			if (rewrite)
				WriteWorldFile(SettingsFile, MyAPIGateway.Utilities.SerializeToXML(m_settings));
		}

		/// <summary>Reads <see cref="RadioLines.ModFilePath"/> from every loaded mod (this one ships the built-in lines),
		/// then the world's <see cref="RadioLines.WorldFile"/>. Problems are logged; a file that can't be read is skipped.</summary>
		private void LoadRadioLines()
		{
			m_radioLines = new RadioCatalog();
			var warnings = new List<string>();
			foreach (var mod in MyAPIGateway.Session.Mods)
			{
				if (!MyAPIGateway.Utilities.FileExistsInModLocation(RadioLines.ModFilePath, mod))
					continue;
				string xml;
				using (var reader = MyAPIGateway.Utilities.ReadFileInModLocation(RadioLines.ModFilePath, mod))
					xml = reader.ReadToEnd();
				AddRadioLines(xml, "mod " + (string.IsNullOrEmpty(mod.FriendlyName) ? mod.Name : mod.FriendlyName), warnings);
			}

			string world = ReadWorldFile(RadioLines.WorldFile);
			if (world.Trim().Length > 0)
				AddRadioLines(world, "the world's " + RadioLines.WorldFile, warnings);
			foreach (var w in warnings)
				Log.Info(w);
			if (m_radioLines.LineCount == 0)
				Log.Error("No radio lines loaded: " + RadioLines.ModFilePath + " is missing from this mod.");
		}

		private void AddRadioLines(string xml, string source, List<string> warnings)
		{
			RadioLineFile file;
			try
			{
				file = MyAPIGateway.Utilities.SerializeFromXML<RadioLineFile>(xml);
			}
			catch (Exception e)
			{
				Log.Info("Radio lines in " + source + " could not be read and are skipped: " + e.Message);
				return;
			}

			int lines = m_radioLines.LineCount;
			int sets = m_radioLines.Add(file, source, warnings);
			Log.Info("Radio lines: " + sets + " sets, " + (m_radioLines.LineCount - lines) + " lines from " + source + ".");
		}
	}
}
