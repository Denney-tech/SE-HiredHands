using System;
using System.Collections.Generic;
using HiredHands.Core;
using RichHudFramework;
using RichHudFramework.Client;
using RichHudFramework.UI;
using RichHudFramework.UI.Client;
using Sandbox.Game;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Input;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// The controls on Rich HUD Framework (user, 2026-12-06): key binds players change in Rich HUD's settings (F2),
	/// the command wheel, the quick menu on Use, the deal prompts and the broker's item window. All of it starts only
	/// once Rich HUD Master answers; until then, and without it, <see cref="SquadInput"/> and chat work as before.
	/// </summary>
	public class HudControls
	{
		/// <summary>The binds as the player set them, in the mod's local storage.</summary>
		public const string BindFile = "Binds.xml";

		private const string GroupName = "HiredHands";
		private const string WheelBind = "Wheel";

		private readonly SquadInput m_squad;
		private readonly Action<long> m_openScreen;
		private readonly DealPrompts m_prompts = new DealPrompts();
		private readonly List<IHitInfo> m_hits = new List<IHitInfo>();
		private readonly Dictionary<SquadOrder, IBind> m_orderBinds = new Dictionary<SquadOrder, IBind>();
		private IBindGroup m_binds;
		private IBind m_wheelBind;
		private RebindPage m_keysPage;
		private CommandWheel m_wheel;
		private QuickMenuBox m_quick;
		private Vector3D m_quickAt;
		private DealPanel m_deals;
		private ItemWindow m_items;
		private TextWindow m_text;

		/// <param name="openScreen">Opens the crew screen in the context of a block (0: none).</param>
		public HudControls(SquadInput squad, Action<long> openScreen)
		{
			m_squad = squad;
			m_openScreen = openScreen;
		}

		public static string KeysText
		{
			get { return "Hired Hands keys are in Rich HUD's settings (F2, or /rhd open): the command wheel (mouse button 5) and the squad order keys."; }
		}

		/// <summary>Whether Rich HUD answered and the controls are up.</summary>
		public bool Ready
		{
			get { return RichHudClient.Registered && m_binds != null; }
		}

		public void Start()
		{
			RichHudClient.Init("Hired Hands", OnRegistered, OnReset);
		}

		public void Unload()
		{
			SaveBinds();
		}

		/// <summary>Opens Rich HUD's settings on the mod's keys (<c>/hh keys</c>).</summary>
		public void OpenKeys()
		{
			if (Ready && m_keysPage != null)
				RichHudTerminal.OpenToPage(m_keysPage);
		}

		/// <summary>Every frame.</summary>
		public void Update(float now)
		{
			if (!Ready)
				return;
			bool chat = MyAPIGateway.Gui.ChatEntryVisible;
			bool gameScreen = MyAPIGateway.Gui.IsCursorVisible && !chat;
			var me = MyAPIGateway.Session.Player != null ? MyAPIGateway.Session.Player.Character : null;

			if (m_wheel.IsOpen && !m_wheelBind.IsPressed)
				Give(m_wheel.Close());
			else if (!m_wheel.IsOpen && m_wheelBind.IsNewPressed && !chat && !gameScreen && !m_quick.IsOpen && !m_items.IsOpen && !m_text.IsOpen)
				m_wheel.Open();

			if (!chat && !gameScreen && !m_wheel.IsOpen && !m_items.IsOpen && !m_text.IsOpen)
			{
				foreach (var kv in m_orderBinds)
				{
					if (kv.Value.IsNewPressed)
					{
						m_squad.Give(kv.Key);
						break;
					}
				}

				if (MyAPIGateway.Input.IsNewGameControlPressed(MyControlsSpace.USE) && !m_quick.IsOpen)
					AskAboutAimed(me);
			}

			if (m_quick.IsOpen)
			{
				m_quick.Update();
				bool away = me == null || me.IsDead || Vector3D.Distance(me.GetPosition(), m_quickAt) > QuickMenu.ReachMeters;
				if (away || MyAPIGateway.Input.IsNewKeyPressed(MyKeys.Escape))
					m_quick.Close();
			}

			m_items.Update();
			m_prompts.Expire(now);
			m_deals.Show(m_prompts.Open, now);
			HudMain.EnableCursor = m_wheel.IsOpen || m_quick.IsOpen || m_items.IsOpen || m_text.IsOpen || (chat && m_prompts.Open.Count > 0);
		}

		/// <summary>The server's answer to Use on a crew member.</summary>
		public void OnContact(CrewContact c)
		{
			if (!Ready || c == null)
				return;
			var me = MyAPIGateway.Session.Player != null ? MyAPIGateway.Session.Player.Character : null;
			if (me == null)
				return;
			m_quickAt = me.GetPosition();
			m_quick.Open(c);
		}

		/// <summary>A deal for the player to answer; whether it is shown (else chat is the way, as before).</summary>
		public bool OnDeal(DealPrompt p, float now)
		{
			if (!Ready || p == null)
				return false;
			m_prompts.Add(p.CrewId, p.Name, p.Text, now, p.Kind, p.Proposal);
			string about = p.Kind == DealPrompts.RaiseKind ? "promotion" : "a deal";
			MyAPIGateway.Utilities.ShowNotification(p.Name + " asks about " + about + ": press Enter to answer.", 5000);
			return true;
		}

		public void OnDealClosed(string crewId, string kind, long proposal)
		{
			m_prompts.Close(crewId, kind, proposal);
		}

		/// <summary>Opens the broker's item window (the crew screen's Lists button).</summary>
		public void OpenItems(CrewRecord broker)
		{
			if (Ready && broker != null)
				m_items.Open(broker, ItemNames.Known());
		}

		/// <summary>Shows a page of lines (the crew screen's ledger and memorial): in a window with Rich HUD, else in chat.</summary>
		public void OpenText(string title, List<string> lines)
		{
			if (Ready)
			{
				m_text.Open(title, lines);
				return;
			}

			MyAPIGateway.Utilities.ShowMessage("Hired Hands", title + ":");
			foreach (string line in lines)
				MyAPIGateway.Utilities.ShowMessage("Hired Hands", line);
		}

		/// <summary>A Keys.txt binding as up to three controls: the modifiers, then the key.</summary>
		private static List<ControlHandle> Combo(KeyBinding b)
		{
			var list = new List<ControlHandle>();
			MyKeys key;
			if (b == null || !Enum.TryParse(b.Key, true, out key) || key == MyKeys.None)
				return list;
			if (b.Ctrl)
				list.Add(new ControlHandle(MyKeys.Control));
			if (b.Alt)
				list.Add(new ControlHandle(MyKeys.Alt));
			if (b.Shift && list.Count < 2)
				list.Add(new ControlHandle(MyKeys.Shift));
			list.Add(new ControlHandle(key));
			return list;
		}

		private static BindDefinition[] LoadBinds()
		{
			try
			{
				if (!MyAPIGateway.Utilities.FileExistsInLocalStorage(BindFile, typeof(HudControls)))
					return null;
				using (var reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(BindFile, typeof(HudControls)))
					return MyAPIGateway.Utilities.SerializeFromXML<BindDefinition[]>(reader.ReadToEnd());
			}
			catch (Exception e)
			{
				Log.Error("HudControls.LoadBinds", e);
				return null;
			}
		}

		private void OnRegistered()
		{
			m_binds = BindManager.GetOrCreateGroup(GroupName);
			var defaults = DefaultBinds();
			m_binds.RegisterBinds(defaults);
			var saved = LoadBinds();
			if (saved == null || !m_binds.TryLoadBindData(saved))
			{
				// First run on Rich HUD: the defaults carry the player's Keys.txt over; it is then retired.
				SaveBinds();
				SquadInput.RetireKeysFile();
			}

			m_wheelBind = m_binds[WheelBind];
			m_orderBinds.Clear();
			foreach (var order in KeyBindings.Orders)
				m_orderBinds[order] = m_binds[order.ToString()];
			m_squad.Suspended = true;

			m_keysPage = new RebindPage { Name = "Keys" };
			m_keysPage.Add(m_binds, DefaultDefinitions());
			RichHudTerminal.Root.Enabled = true;
			RichHudTerminal.Root.AddRange(new IModRootMember[] { m_keysPage });

			var root = HudMain.HighDpiRoot;
			m_wheel = new CommandWheel(root);
			m_quick = new QuickMenuBox(root, OnQuickPicked);
			m_deals = new DealPanel(root, OnAnswered);
			m_items = new ItemWindow(root, (crewId, words) => ClientCore.Send(new Request { Kind = RequestKind.Broker, CrewId = crewId, Name = words }));
			m_text = new TextWindow(root);
			Log.Info("Rich HUD controls ready: command wheel, quick menu, deal prompts, item and text windows.");
		}

		private void OnReset()
		{
			m_binds = null;
			m_wheelBind = null;
			m_orderBinds.Clear();
			m_squad.Suspended = false;
		}

		/// <summary>The wheel on mouse button 5, and the order keys as <see cref="SquadInput"/> has them (Keys.txt or
		/// the defaults, Ctrl+Alt+F and so on).</summary>
		private BindGroupInitializer DefaultBinds()
		{
			var init = new BindGroupInitializer();
			init.Add(WheelBind, new ControlHandle(MyKeys.ExtraButton2));
			foreach (var order in KeyBindings.Orders)
			{
				var combo = Combo(m_squad.Bindings.Of(order));
				init.Add(order.ToString(), combo.Count > 0 ? combo[0] : (ControlHandle?)null, combo.Count > 1 ? combo[1] : (ControlHandle?)null, combo.Count > 2 ? combo[2] : (ControlHandle?)null);
			}

			return init;
		}

		private BindDefinition[] DefaultDefinitions()
		{
			var list = new List<BindDefinition> { new BindDefinition(WheelBind, new[] { BindManager.GetControlName(new ControlHandle(MyKeys.ExtraButton2)) }) };
			foreach (var order in KeyBindings.Orders)
			{
				var names = new List<string>();
				foreach (var c in Combo(m_squad.Bindings.Of(order)))
					names.Add(BindManager.GetControlName(c));
				list.Add(new BindDefinition(order.ToString(), names.ToArray()));
			}

			return list.ToArray();
		}

		private void SaveBinds()
		{
			if (m_binds == null)
				return;
			try
			{
				using (var writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(BindFile, typeof(HudControls)))
					writer.Write(MyAPIGateway.Utilities.SerializeToXML(m_binds.GetBindDefinitions()));
			}
			catch (Exception e)
			{
				Log.Error("HudControls.SaveBinds", e);
			}
		}

		/// <summary>Use pressed: asks the server about the character in the middle of the view within reach.</summary>
		private void AskAboutAimed(IMyCharacter me)
		{
			var camera = MyAPIGateway.Session.Camera;
			if (camera == null || me == null)
				return;
			var from = camera.WorldMatrix.Translation;
			m_hits.Clear();
			MyAPIGateway.Physics.CastRay(from, from + (camera.WorldMatrix.Forward * (QuickMenu.ReachMeters + 4)), m_hits);
			foreach (var hit in m_hits)
			{
				var ch = hit.HitEntity as IMyCharacter;
				if (hit.HitEntity == null || hit.HitEntity == me)
					continue;
				if (ch == null || ch.IsDead || Vector3D.Distance(ch.GetPosition(), me.GetPosition()) > QuickMenu.ReachMeters)
					return;
				ClientCore.Send(new Request { Kind = RequestKind.Interact, BlockId = ch.EntityId });
				return;
			}
		}

		private void Give(WheelEntry e)
		{
			if (e == null)
				return;
			if (e.Action == WheelAction.Order)
				m_squad.Give(e.Order);
			else
				ClientCore.Send(WheelMenu.RequestFor(e));
		}

		private void OnQuickPicked(QuickAction a, CrewContact c)
		{
			if (a == QuickAction.OpenScreen)
				m_openScreen(c.PostId);
			else
				ClientCore.Send(QuickMenu.RequestFor(a, c));
		}

		private void OnAnswered(DealPrompt p, bool yes)
		{
			m_prompts.Close(p.CrewId, p.Kind);
			ClientCore.Send(DealPrompts.Answer(p, yes));
		}
	}
}
