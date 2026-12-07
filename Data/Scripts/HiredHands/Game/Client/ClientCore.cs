using System;
using System.Collections.Generic;
using System.Text;
using HiredHands.Core;
using HiredHands.Core.Ui;
using HiredHands.Game.Client.Hud;
using HiredHands.Game.Server;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage.Game.ModAPI;
using VRage.Utils;

namespace HiredHands.Game.Client
{
	/// <summary>The player's half: the Crew button on blocks crew can be posted at, the "Crew: Name (post)" line in their
	/// control panel, the crew screen, and server notices.</summary>
	public class ClientCore
	{
		private readonly Dictionary<long, IMyTerminalBlock> m_infoBlocks = new Dictionary<long, IMyTerminalBlock>();
		private readonly SquadInput m_squad = new SquadInput();
		private readonly HudControls m_hud;
		private IMyTerminalControlSeparator m_separator;
		private IMyTerminalControlButton m_crewButton;
		private IMyTerminalControlSeparator m_weldSeparator;
		private IMyTerminalControlCheckbox m_weldBox;

		/// <summary>Projectors crew are ordered to weld, as the server last said.</summary>
		private HashSet<long> m_weldOrders = new HashSet<long>();
		private bool m_weldOrdersAsked;
		private CrewScreen m_screen;
		private List<string> m_models;

		/// <summary>"Crew: Name (post)" by block, for the local player's faction, as the server last said.</summary>
		private Dictionary<long, string> m_posts = new Dictionary<long, string>();
		private bool m_postsAsked;

		public ClientCore()
		{
			m_hud = new HudControls(m_squad, OpenScreenAt);
		}

		public static void Send(Request q)
		{
			Net.SendToServer(MessageCodec.EncodeRequest(q));
		}

		public static float Now()
		{
			return (float)MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds;
		}

		public void Start()
		{
			var tc = MyAPIGateway.TerminalControls;
			m_separator = tc.CreateControl<IMyTerminalControlSeparator, IMyTerminalBlock>("HiredHands_Separator");
			m_separator.Visible = IsCrewBlock;
			m_crewButton = tc.CreateControl<IMyTerminalControlButton, IMyTerminalBlock>("HiredHands_Crew");
			m_crewButton.Title = MyStringId.GetOrCompute("Crew");
			m_crewButton.Tooltip = MyStringId.GetOrCompute("Your faction's hired crew: post them at this block (or give them this bed), set their watch, recall or dismiss them, and choose how they look.");
			m_crewButton.Visible = IsCrewBlock;
			m_crewButton.Enabled = IsCrewBlock;
			m_crewButton.Action = OpenScreen;

			m_weldSeparator = tc.CreateControl<IMyTerminalControlSeparator, IMyTerminalBlock>("HiredHands_WeldSeparator");
			m_weldSeparator.Visible = IsOwnProjector;
			m_weldBox = tc.CreateControl<IMyTerminalControlCheckbox, IMyTerminalBlock>("HiredHands_WeldProjection");
			m_weldBox.Title = MyStringId.GetOrCompute("Crew: weld projection");
			m_weldBox.Tooltip = MyStringId.GetOrCompute("Your faction's crew engineers build this projection, finishing each block before placing the next, " +
				"until it is complete, removed or another blueprint is loaded. The new blocks belong to the projector's owner.");
			m_weldBox.Visible = IsOwnProjector;
			m_weldBox.Enabled = IsOwnProjector;
			m_weldBox.Getter = b => m_weldOrders.Contains(b.EntityId);
			m_weldBox.Setter = SetWeldOrder;
			tc.CustomControlGetter += AddControls;
			MyAPIGateway.Utilities.MessageEntered += OnChat;
			m_squad.Load();
			m_hud.Start();
		}

		/// <summary>Every frame: the squad order keys, and the controls on Rich HUD.</summary>
		public void Update()
		{
			m_squad.Update();
			m_hud.Update(Now());
		}

		public void Unload()
		{
			MyAPIGateway.TerminalControls.CustomControlGetter -= AddControls;
			MyAPIGateway.Utilities.MessageEntered -= OnChat;
			m_hud.Unload();
			foreach (var b in m_infoBlocks.Values)
			{
				b.AppendingCustomInfo -= AppendCrewInfo;
				b.OnMarkForClose -= OnInfoBlockClosing;
			}

			m_infoBlocks.Clear();
			if (m_screen != null && m_screen.IsOpen)
				m_screen.CloseNow();
			m_screen = null;
		}

		public void OnMessage(string text)
		{
			object msg = MessageCodec.Decode(text);
			var view = msg as RosterView;
			if (view != null)
			{
				if (m_screen != null && m_screen.IsOpen)
					m_screen.Model.SetView(view, Now());
				return;
			}

			var posts = msg as Dictionary<long, string>;
			if (posts != null)
			{
				var old = m_posts;
				m_posts = posts;
				foreach (var kv in m_infoBlocks)
				{
					string before, after;
					old.TryGetValue(kv.Key, out before);
					posts.TryGetValue(kv.Key, out after);
					if (before != after)
						kv.Value.RefreshCustomInfo();
				}

				return;
			}

			var ordered = msg as HashSet<long>;
			if (ordered != null)
			{
				m_weldOrders = ordered;
				return;
			}

			var contact = msg as CrewContact;
			if (contact != null)
			{
				m_hud.OnContact(contact);
				return;
			}

			var deal = msg as DealPrompt;
			if (deal != null)
			{
				m_hud.OnDeal(deal, Now());
				return;
			}

			var closed = msg as DealClosed;
			if (closed != null)
			{
				m_hud.OnDealClosed(closed.CrewId, closed.Kind, closed.Proposal);
				return;
			}

			var page = msg as TextPage;
			if (page != null)
			{
				m_hud.OpenText(page.Title, page.Lines);
				return;
			}

			var chat = msg as ChatLine;
			if (chat != null)
			{
				MyAPIGateway.Utilities.ShowMessage(chat.Author, chat.Text);
				return;
			}

			var notice = msg as string;
			if (notice == null)
				return;
			if (m_screen != null && m_screen.IsOpen)
				m_screen.Model.OnNotice(notice);
			else
				MyAPIGateway.Utilities.ShowNotification(notice, 6000);
		}

		/// <summary>A block crew can be posted at, or a bed (<see cref="PostBlocks.Kind"/>), which the local player owns or
		/// shares through a player faction.</summary>
		private static bool IsCrewBlock(IMyTerminalBlock block)
		{
			if (block == null || MyAPIGateway.Session.Player == null)
				return false;
			if (PostBlocks.Kind(block) == PostKind.None)
				return false;
			long me = MyAPIGateway.Session.Player.IdentityId;
			var faction = MyAPIGateway.Session.Factions.TryGetPlayerFaction(me);
			if (!FactionOps.IsPlayerFaction(faction))
				return false;
			var rel = block.GetUserRelationToOwner(me);
			return rel == VRage.Game.MyRelationsBetweenPlayerAndBlock.Owner || rel == VRage.Game.MyRelationsBetweenPlayerAndBlock.FactionShare;
		}

		/// <summary>A projector the local player owns or shares through a player faction.</summary>
		private static bool IsOwnProjector(IMyTerminalBlock block)
		{
			if (!(block is IMyProjector) || MyAPIGateway.Session.Player == null)
				return false;
			long me = MyAPIGateway.Session.Player.IdentityId;
			if (!FactionOps.IsPlayerFaction(MyAPIGateway.Session.Factions.TryGetPlayerFaction(me)))
				return false;
			var rel = block.GetUserRelationToOwner(me);
			return rel == VRage.Game.MyRelationsBetweenPlayerAndBlock.Owner || rel == VRage.Game.MyRelationsBetweenPlayerAndBlock.FactionShare;
		}

		/// <summary>"/hh fly Marker [speed]": the player's own GPS marker of that name (any case), sent as a point.</summary>
		private static void FlyTo(string command)
		{
			string marker;
			int speed;
			var me = MyAPIGateway.Session.Player;
			if (!ChatCommands.TryParseFly(command, out marker, out speed) || me == null)
			{
				MyAPIGateway.Utilities.ShowMessage("Hired Hands", "Say /hh fly and the name of one of your GPS markers, and a speed if you like.");
				return;
			}

			foreach (var gps in MyAPIGateway.Session.GPS.GetGpsList(me.IdentityId))
			{
				if (gps == null || !string.Equals(gps.Name, marker, StringComparison.OrdinalIgnoreCase))
					continue;
				var at = gps.Coords;
				Send(new Request { Kind = RequestKind.Fly, X = at.X, Y = at.Y, Z = at.Z, Name = gps.Name, Speed = speed });
				return;
			}

			MyAPIGateway.Utilities.ShowMessage("Hired Hands", "You have no GPS marker called '" + marker + "'.");
		}

		/// <summary>"/hh ..." chat commands: kept out of chat and sent to the server.</summary>
		private void OnChat(string text, ref bool sendToOthers)
		{
			string command;
			if (!ChatCommands.TryParse(text, out command))
				return;
			sendToOthers = false;
			string ore;
			var order = ChatCommands.OrderOf(command);
			string meal;
			if (ChatCommands.TryParseMine(command, out ore))
				m_squad.Give(SquadOrder.Mine, ore);
			else if (ChatCommands.TryParseCook(command, out meal))
				Send(new Request { Kind = RequestKind.SetMeal, BlockId = m_squad.AimedAt(), Name = meal });
			else if (ChatCommands.TryParsePlant(command, out meal))
				Send(new Request { Kind = RequestKind.SetCrop, BlockId = m_squad.AimedAt(), Name = meal });
			else if (ChatCommands.TryParseWord(command, ChatCommands.Broker, out meal) || ChatCommands.TryParseWord(command, ChatCommands.Want, out meal)
				|| ChatCommands.TryParseWord(command, ChatCommands.Sell, out meal))
				Send(new Request { Kind = RequestKind.Broker, BlockId = m_squad.AimedAt(), Name = command });
			else if (ChatCommands.TryParseWord(command, ChatCommands.Deal, out meal) && (meal == "yes" || meal == "no"))
				Send(new Request { Kind = RequestKind.DealAnswer, Flag = meal == "yes" });
			else if (order != SquadOrder.None)
				m_squad.Give(order);
			else if (command == ChatCommands.Ledger)
				Send(new Request { Kind = RequestKind.Ledger });
			else if (command == ChatCommands.Supply)
				Send(new Request { Kind = RequestKind.SupplyRequest });
			else if (command == ChatCommands.Squad)
				Send(new Request { Kind = RequestKind.SquadStatus });
			else if (command == ChatCommands.StandDown)
				Send(new Request { Kind = RequestKind.StandDown });
			else if (command == ChatCommands.StandDownEscort)
				Send(new Request { Kind = RequestKind.StandDownEscort });
			else if (command == ChatCommands.Stop)
				Send(new Request { Kind = RequestKind.StopFlight });
			else if (command == ChatCommands.Disembark)
				Send(new Request { Kind = RequestKind.Disembark });
			else if (command.StartsWith(ChatCommands.Fly + " ", StringComparison.Ordinal))
				FlyTo(command);
			else if (command == ChatCommands.Keys)
				ShowKeys();
			else
				MyAPIGateway.Utilities.ShowMessage("Hired Hands", ChatCommands.Help);
		}

		/// <summary><c>/hh keys</c>: Rich HUD's key settings when it runs, else the key file's keys.</summary>
		private void ShowKeys()
		{
			if (!m_hud.Ready)
			{
				MyAPIGateway.Utilities.ShowMessage("Hired Hands", m_squad.KeysText);
				return;
			}

			MyAPIGateway.Utilities.ShowMessage("Hired Hands", HudControls.KeysText);
			m_hud.OpenKeys();
		}

		private void AddControls(IMyTerminalBlock block, List<IMyTerminalControl> controls)
		{
			if (IsOwnProjector(block))
			{
				if (!m_weldOrdersAsked)
				{
					m_weldOrdersAsked = true;
					Send(new Request { Kind = RequestKind.WeldOrderQuery });
				}

				controls.Add(m_weldSeparator);
				controls.Add(m_weldBox);
			}

			if (!IsCrewBlock(block))
				return;
			controls.Add(m_separator);
			controls.Add(m_crewButton);
			WatchInfo(block);
		}

		/// <summary>Adds the block's "Crew: ..." line to its control panel info from now on.</summary>
		private void WatchInfo(IMyTerminalBlock block)
		{
			if (!m_postsAsked)
			{
				m_postsAsked = true;
				Send(new Request { Kind = RequestKind.PostsQuery });
			}

			if (m_infoBlocks.ContainsKey(block.EntityId))
				return;
			m_infoBlocks[block.EntityId] = block;
			block.AppendingCustomInfo += AppendCrewInfo;
			block.OnMarkForClose += OnInfoBlockClosing;
			block.RefreshCustomInfo();
		}

		private void OnInfoBlockClosing(VRage.ModAPI.IMyEntity e)
		{
			var block = e as IMyTerminalBlock;
			if (block == null)
				return;
			block.AppendingCustomInfo -= AppendCrewInfo;
			block.OnMarkForClose -= OnInfoBlockClosing;
			m_infoBlocks.Remove(block.EntityId);
		}

		private void AppendCrewInfo(IMyTerminalBlock block, StringBuilder info)
		{
			string line;
			if (m_posts.TryGetValue(block.EntityId, out line) && !string.IsNullOrEmpty(line))
				info.AppendLine(line);
		}

		private void SetWeldOrder(IMyTerminalBlock block, bool on)
		{
			if (on)
				m_weldOrders.Add(block.EntityId);
			else
				m_weldOrders.Remove(block.EntityId);
			Send(new Request { Kind = RequestKind.SetWeldOrder, BlockId = block.EntityId, Flag = on });
		}

		private void OpenScreen(IMyTerminalBlock block)
		{
			OpenScreenAt(block.EntityId);
		}

		/// <summary>Opens the crew screen in the context of a block (0: none, from the quick menu of a crew member
		/// without a post).</summary>
		private void OpenScreenAt(long blockId)
		{
			if (m_models == null)
				m_models = BotFactory.HumanoidModels();
			if (m_screen != null && m_screen.IsOpen)
				m_screen.CloseNow();
			m_screen = new CrewScreen(m_models);
			m_screen.Model.Ores.AddRange(OreNames.Known());
			m_screen.Model.Meals.AddRange(MealNames.Known());
			m_screen.Model.Crops.AddRange(CropNames.Known());
			var me = MyAPIGateway.Session.Player;
			if (me != null)
			{
				foreach (var gps in MyAPIGateway.Session.GPS.GetGpsList(me.IdentityId))
				{
					if (gps != null)
						m_screen.Model.Markers.Add(new ScreenMarker { Name = gps.Name, X = gps.Coords.X, Y = gps.Coords.Y, Z = gps.Coords.Z });
				}
			}

			m_screen.Model.ListsAvailable = m_hud.Ready;
			if (m_hud.Ready)
				m_screen.OpenLists = m_hud.OpenItems;
			m_screen.OpenText = m_hud.OpenText;
			m_screen.Open();
			Send(new Request { Kind = RequestKind.RosterQuery, BlockId = blockId });
		}
	}
}
