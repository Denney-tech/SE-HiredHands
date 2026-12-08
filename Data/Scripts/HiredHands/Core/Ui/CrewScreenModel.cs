using System;
using System.Collections.Generic;

namespace HiredHands.Core.Ui
{
	/// <summary>
	/// Everything about the crew screen except painting: layout, which crew member is selected, the appearance being
	/// edited, button states with the reasons they are disabled, input handling and the draw list. The game layer
	/// (CrewScreen) feeds it the cursor and paints what <see cref="BuildDrawList"/> returns, so the harness can
	/// drive the whole screen without the game.
	/// </summary>
	public class CrewScreenModel
	{
		public const float TitleScale = 0.85f;
		public const float BodyScale = 0.62f;
		public const float SmallScale = 0.52f;
		public const float RowHeight = 0.034f;

		/// <summary>Seconds a request may wait for the server's answer before the screen stops waiting.</summary>
		public const float PendingTimeout = 6f;

		/// <summary>Seconds the "confirm dismiss" state lasts.</summary>
		public const float ConfirmWindow = 3f;

		public static readonly Rgba TextColor = new Rgba(225, 232, 240);
		public static readonly Rgba DimText = new Rgba(140, 148, 158);
		public static readonly Rgba WarnText = new Rgba(240, 190, 90);
		public static readonly Rgba ListBack = new Rgba(18, 26, 34, 210);
		public static readonly Rgba RowSelected = new Rgba(55, 95, 135, 230);
		public static readonly Rgba RowHover = new Rgba(38, 60, 82, 220);
		public static readonly Rgba ButtonBack = new Rgba(42, 76, 108, 235);
		public static readonly Rgba ButtonHover = new Rgba(66, 116, 162, 245);
		public static readonly Rgba ButtonDisabled = new Rgba(44, 46, 52, 220);
		public static readonly Rgba SliderTrack = new Rgba(30, 38, 48, 230);
		public static readonly Rgba SliderFill = new Rgba(90, 140, 190, 240);

		private readonly List<string> m_models;
		private readonly List<string> m_modelLabels;
		private readonly Dictionary<string, int> m_health = new Dictionary<string, int>();
		private readonly List<ScreenMarker> m_markers = new List<ScreenMarker>();
		private readonly List<string> m_ores = new List<string>();
		private readonly List<string> m_meals = new List<string>();
		private readonly List<string> m_crops = new List<string>();

		private Rect m_title;
		private Rect m_status;
		private Rect m_list;
		private Rect m_detail;
		private Rect m_btnAssign;
		private Rect m_btnRecall;
		private Rect m_btnDismiss;
		private Rect m_btnWatch;
		private Rect m_btnClearBed;
		private Rect m_btnSquad;
		private Rect m_btnEscort;
		private Rect m_btnMarker;
		private Rect m_btnFly;
		private Rect m_btnOre;
		private Rect m_btnOrder;
		private Rect m_appearanceHeader;
		private Rect m_btnModelPrev;
		private Rect m_modelLabel;
		private Rect m_btnModelNext;
		private Rect m_btnFactionColor;
		private Rect[] m_sliders = new Rect[3];
		private Rect m_swatch;
		private Rect m_btnApply;
		private Rect m_messageRect;
		private Rect m_btnRefresh;
		private Rect m_btnClose;
		private Rect m_btnLedger;
		private Rect m_btnMemorial;

		private string m_selectedId;
		private bool m_dirty;
		private int m_modelIndex;
		private bool m_hasColor;
		private float[] m_hsv = new float[3];
		private int m_watch;
		private int m_markerIndex;

		private float m_scroll;
		private int m_dragSlider = -1;
		private float m_cursorX;
		private float m_cursorY;
		private bool m_hasCursor;

		private bool m_pending;
		private float m_pendingSince;
		private string m_confirmDismissId;
		private float m_confirmUntil;
		private string m_message;
		private bool m_messageIsWarning;

		/// <param name="panel">The screen's background panel in normalized coordinates.</param>
		/// <param name="models">Character model names offered; the empty string (the bot definition's own
		/// models) is added first if missing.</param>
		/// <param name="health">Each model's maximum health, for the tiers' health bands; a model missing here is offered
		/// to every tier (the server checks again).</param>
		public CrewScreenModel(Rect panel, IEnumerable<string> models, IDictionary<string, int> health = null)
		{
			if (health != null)
			{
				foreach (var kv in health)
					m_health[kv.Key] = kv.Value;
			}

			Panel = panel;
			m_models = new List<string> { string.Empty };
			if (models != null)
			{
				foreach (var m in models)
				{
					if (!string.IsNullOrEmpty(m) && !m_models.Contains(m))
						m_models.Add(m);
				}
			}

			m_modelLabels = new List<string>();
			foreach (var m in m_models)
				m_modelLabels.Add(Label(m));
			Layout();
			m_message = "Loading roster...";
		}

		public Rect Panel { get; private set; }

		/// <summary>The offered models without a helmet, in a world with oxygen (Phase 16): the screen warns about
		/// them.</summary>
		public HashSet<string> Helmetless { get; set; }

		public RosterView View { get; private set; }

		public bool CloseRequested { get; private set; }

		/// <summary>Whether the item window (Rich HUD) can open: the broker's Lists button shows only then.</summary>
		public bool ListsAvailable { get; set; }

		/// <summary>The broker whose wish and sell lists the player asked to edit (the Lists button), once; the screen
		/// takes it and opens the item window.</summary>
		public CrewRecord ListsRequested { get; set; }

		/// <summary>The Ledger or Memorial button was clicked (Phase 15), once; the screen takes it and shows the page.</summary>
		public bool LedgerRequested { get; set; }

		public bool MemorialRequested { get; set; }

		public bool IsPending
		{
			get { return m_pending; }
		}

		public string SelectedId
		{
			get { return m_selectedId; }
		}

		public CrewRecord Selected
		{
			get { return Find(m_selectedId); }
		}

		public int ModelIndex
		{
			get { return m_modelIndex; }
		}

		public bool EditHasColor
		{
			get { return m_hasColor; }
		}

		public float EditHue
		{
			get { return m_hsv[0]; }
		}

		public float EditSaturation
		{
			get { return m_hsv[1]; }
		}

		public float EditValue
		{
			get { return m_hsv[2]; }
		}

		public string Message
		{
			get { return m_message; }
		}

		public Rect AssignButton
		{
			get { return m_btnAssign; }
		}

		public Rect RecallButton
		{
			get { return m_btnRecall; }
		}

		public Rect DismissButton
		{
			get { return m_btnDismiss; }
		}

		public Rect WatchButton
		{
			get { return m_btnWatch; }
		}

		public Rect ClearBedButton
		{
			get { return m_btnClearBed; }
		}

		/// <summary>The viewer's GPS markers, newest list from the client when the screen opens (Phase 8).</summary>
		public List<ScreenMarker> Markers
		{
			get { return m_markers; }
		}

		/// <summary>The pilot's marker picker (click for the next GPS marker) and its Fly there / Stop button (Phase 8).</summary>
		public Rect MarkerButton
		{
			get { return m_btnMarker; }
		}

		public Rect FlyButton
		{
			get { return m_btnFly; }
		}

		/// <summary>The Ordering button of chefs, quartermasters and top farmers (Phase 14 home duties).</summary>
		public Rect OrderButton
		{
			get { return m_btnOrder; }
		}

		/// <summary>The loaded ore names (MinedOre), filled by the client, for the miner's ore picker (Phase 10).</summary>
		public List<string> Ores
		{
			get { return m_ores; }
		}

		/// <summary>The loaded meal names (<see cref="Cooking.MealName"/>), filled by the client, for the chef's meal
		/// picker (Phase 12).</summary>
		public List<string> Meals
		{
			get { return m_meals; }
		}

		/// <summary>The loaded crop names (<see cref="Farming.CropName"/>), filled by the client, for the farmer's crop
		/// picker (Phase 13).</summary>
		public List<string> Crops
		{
			get { return m_crops; }
		}

		/// <summary>A miner's ore picker: click for the next ore, after the last "nearest ore" (Phase 10). For a chef the
		/// same button picks its meal, after the last "menu" (Phase 12); for a farmer its crop, after the last
		/// "balanced" (Phase 13).</summary>
		public Rect OreButton
		{
			get { return m_btnOre; }
		}

		/// <summary>"Lead my escort": the selected crew member leads an escort for the viewer (Phase 7b).</summary>
		public Rect EscortButton
		{
			get { return m_btnEscort; }
		}

		/// <summary>"Take into my squad", or "Stand down" for a member of the viewer's squad or escort.</summary>
		public Rect SquadButton
		{
			get { return m_btnSquad; }
		}

		/// <summary>The watch the selected crew member is on, or will be put on when assigned (0-2).</summary>
		public int Watch
		{
			get { return m_watch; }
		}

		public Rect ModelPrevButton
		{
			get { return m_btnModelPrev; }
		}

		public Rect ModelNextButton
		{
			get { return m_btnModelNext; }
		}

		public Rect FactionColorButton
		{
			get { return m_btnFactionColor; }
		}

		public Rect ApplyButton
		{
			get { return m_btnApply; }
		}

		public Rect CloseButton
		{
			get { return m_btnClose; }
		}

		public Rect RefreshButton
		{
			get { return m_btnRefresh; }
		}

		public Rect ListRect
		{
			get { return m_list; }
		}

		public static string ModelLabel(string model)
		{
			return string.IsNullOrEmpty(model) ? "Default (mixed)" : model.Replace('_', ' ');
		}

		public static string StateLabel(CrewRecord r)
		{
			switch (r.State)
			{
				case CrewState.Deployed:
					if (r.InEscort)
						return r.Waiting ? "Escort: waiting" : r.EscortRank == EscortRank.Leader ? "Escort leader" : r.Patrol == EscortPatrol.Close ? "Escort: close" : "Escort: perimeter";
					return r.InSquad ? (r.Waiting ? "Squad: waiting" : "With a squad") : "On " + r.GridName;
				case CrewState.Standby:
					if (r.InEscort)
						return "Escort: on the way";
					return r.InSquad ? "Squad: on the way" : "Standby: " + r.GridName;
				default: return "Reserve";
			}
		}

		/// <summary>"Morale 64 (content)   Pay 150 SC a day   Holds 1,200 SC   Experience 3.5 of 10 days" (Phase 15); what is
		/// owed shows when there is some, and a crew member at the top tier has no experience target.</summary>
		public static string WageLine(CrewRecord r, int wage, int nextTierDays)
		{
			var c = System.Globalization.CultureInfo.InvariantCulture;
			string mood = Morale.MoodOf(r.Morale);
			string line = "Morale " + r.Morale + (mood.Length > 0 ? " (" + mood + ")" : string.Empty)
				+ "   Pay " + wage.ToString("N0", c) + " SC a day   Holds " + r.Balance.ToString("N0", c) + " SC";
			if (r.Owed > 0)
				line += "   Owed " + r.Owed.ToString("N0", c) + " SC";
			if (r.Notice)
				line += "   Has given notice";
			else if (nextTierDays > 0)
				line += "   Experience " + (r.Experience / (double)Promotion.PerDay).ToString("0.#", c) + " of " + nextTierDays + " days";
			return line;
		}

		public Rect SliderRect(int i)
		{
			return m_sliders[i];
		}

		public Rect RowRect(int index)
		{
			return new Rect(m_list.X, m_list.Y + (index * RowHeight) - m_scroll, m_list.W, RowHeight);
		}

		public void SetView(RosterView view, float now)
		{
			View = view;
			m_pending = false;
			if (Find(m_selectedId) == null)
				Select(view != null && view.Records.Count > 0 ? view.Records[0].Id : null);
			else if (!m_dirty)
				LoadEditBuffer(Selected);
			if (view != null && m_message == "Loading roster...")
				SetMessage(view.Records.Count == 0 ? "No crew yet. Hire them from contracts at NPC economy stations." : string.Empty, false);
			ClampScroll();
		}

		public void SetMessage(string text, bool warning)
		{
			m_message = text ?? string.Empty;
			m_messageIsWarning = warning;
		}

		/// <summary>The server answered with a notice (success or refusal); stop waiting.</summary>
		public void OnNotice(string text)
		{
			m_pending = false;
			SetMessage(text, true);
		}

		public string AssignProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			var v = View;
			if (v.BlockKind == PostKind.Bed)
				return Rules.BedProblem(r, v.FactionId, v.CanManage, v.BlockProblem, r.GridId == v.GridId, HolderOf(v.BlockId, true));
			string blockProblem = string.IsNullOrEmpty(v.BlockProblem) ? Rules.PostProblem(r, v.BlockKind, HolderOf(v.BlockId, false)) : v.BlockProblem;
			return Rules.AssignProblem(r, v.FactionId, v.CanManage, blockProblem, v.GridId, AssignedToGrid(), v.GridCap, AssignedToGrid(r.Role), v.RoleGridCap(r.Role));
		}

		public string WatchProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			return Rules.WatchProblem(r, View.FactionId, View.CanManage, (m_watch + 1) % Routine.Watches);
		}

		/// <summary>Whether the selected crew member is in the viewer's own squad or escort (the button stands them down).</summary>
		public bool SelectedInMySquad()
		{
			var r = Selected;
			return View != null && r != null && r.InGroup && r.GroupLeaderIdentityId == View.ViewerIdentityId;
		}

		public bool SelectedIsMiner()
		{
			var r = Selected;
			return r != null && r.Role == CrewRole.Miner;
		}

		public bool SelectedIsChef()
		{
			var r = Selected;
			return r != null && r.Role == CrewRole.Chef;
		}

		public bool SelectedIsFarmer()
		{
			var r = Selected;
			return r != null && r.Role == CrewRole.Farmer;
		}

		public bool SelectedIsBroker()
		{
			var r = Selected;
			return r != null && r.Role == CrewRole.Broker;
		}

		/// <summary>Whether the selected crew member orders supplies for its base without being a broker (chefs,
		/// quartermasters, the farmer tier that plans), as the server says.</summary>
		public bool SelectedOrders()
		{
			var r = Selected;
			return View != null && r != null && r.Role != CrewRole.Broker && View.Orderers.Contains(r.Id);
		}

		public string OrderProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			return Rules.OrderProblem(Selected, View.FactionId, View.CanManage, SelectedOrders());
		}

		/// <summary>The Ordering button's hint: what the crew member orders, its level and cap, and what a click sets.</summary>
		public string OrderHint()
		{
			var r = Selected;
			if (r == null)
				return string.Empty;
			string what = r.Role == CrewRole.Chef ? "meals and raw meat" : r.Role == CrewRole.Quartermaster ? "medkits, powerkits and bottles" : "seeds";
			var a = BrokerAuthority.Parse(r.Authority);
			return "Orders " + what + " for its base when no broker is on duty (no haggling, double delivery fee): "
				+ TradeLevel().ToString().ToLowerInvariant() + ", cap " + Brokerage.Credits(a.Cap) + ". Click to set it to "
				+ NextTradeLevel().ToString().ToLowerInvariant() + ".";
		}

		/// <summary>The selected broker's trading level (buying's; the button sets buying and selling together).</summary>
		public AuthorityLevel TradeLevel()
		{
			var r = Selected;
			return r == null ? AuthorityLevel.Off : BrokerAuthority.Parse(r.Authority).Of(TradeCategory.Buying);
		}

		/// <summary>The trading level the button would set next: off, ask, auto, then off again.</summary>
		public AuthorityLevel NextTradeLevel()
		{
			return (AuthorityLevel)(((int)TradeLevel() + 1) % 3);
		}

		public string TradeProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			return Rules.BrokerProblem(Selected, View.FactionId, View.CanManage);
		}

		/// <summary>The trading button's hint: the broker's whole authority and what a click sets.</summary>
		public string TradeHint()
		{
			var r = Selected;
			return r == null ? string.Empty : BrokerAuthority.Parse(r.Authority).Describe() + ". Click to set buying and selling to "
				+ NextTradeLevel().ToString().ToLowerInvariant() + "; /hh broker sets contracts and the cap.";
		}

		/// <summary>The crop the picker would set next for the selected farmer.</summary>
		public string NextCrop()
		{
			var r = Selected;
			return r == null ? string.Empty : Farming.NextCrop(r.Crop, m_crops);
		}

		public string CropProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			if (m_crops.Count == 0)
				return "No crops are loaded.";
			return Rules.CropProblem(Selected, View.FactionId, View.CanManage, NextCrop(), m_crops);
		}

		/// <summary>The meal the picker would set next for the selected chef.</summary>
		public string NextMeal()
		{
			var r = Selected;
			return r == null ? string.Empty : Cooking.NextMeal(r.Meal, m_meals);
		}

		public string MealProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			if (m_meals.Count == 0)
				return "No meals are loaded.";
			return Rules.MealProblem(Selected, View.FactionId, View.CanManage, NextMeal(), m_meals);
		}

		/// <summary>The ore the picker would set next for the selected miner.</summary>
		public string NextOre()
		{
			var r = Selected;
			return r == null ? string.Empty : FieldRules.NextOre(r.Ore, m_ores);
		}

		public string OreProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			if (m_ores.Count == 0)
				return "No ores are loaded.";
			return Rules.OreProblem(Selected, View.FactionId, View.CanManage, NextOre(), m_ores);
		}

		/// <summary>Whether the selected crew member is a pilot (the screen shows the pilot controls).</summary>
		public bool SelectedIsPilot()
		{
			var r = Selected;
			return r != null && r.Role == CrewRole.Pilot;
		}

		/// <summary>Why the selected pilot can't be sent to the chosen marker (or stopped), or null. The server checks the
		/// vehicle itself.</summary>
		public string FlyProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			string other = r.InGroup ? View.LeaderName(r.GroupLeaderIdentityId) : null;
			string p = Rules.StopFlightProblem(r, View.FactionId, View.CanManage, View.ViewerIdentityId, other);
			if (p == null && !r.Flying && m_markers.Count == 0)
				p = "You have no GPS markers to send " + r.Name + " to.";
			return p;
		}

		public string EscortProblem()
		{
			if (SelectedIsPilot())
				return EscortVehicleProblem();
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			var leader = View.EscortLeader();
			string other = r.InGroup ? View.LeaderName(r.GroupLeaderIdentityId) : null;
			return Rules.EscortProblem(r, View.FactionId, View.CanManage, View.ViewerIdentityId, TitleOf(r), other, leader != null ? leader.Name : null, View.MaxSquad);
		}

		public string SquadProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			if (SelectedInMySquad())
				return Rules.StandDownProblem(r, View.FactionId, View.ViewerIdentityId);
			string other = r.InGroup ? View.LeaderName(r.GroupLeaderIdentityId) : null;
			return Rules.JoinSquadProblem(r, View.FactionId, View.CanManage, View.ViewerIdentityId, other, View.SquadSize(), View.MaxSquad);
		}

		/// <summary>Taking a helmetless crew member into a squad (Phase 16, user 2026-12-07): on airless ground it stays
		/// aboard the vehicle. Null when it doesn't apply.</summary>
		public string SquadAirNote()
		{
			var r = Selected;
			if (r == null || SelectedInMySquad() || !IsHelmetless(r.Model))
				return null;
			return r.Name + " has no helmet: on airless ground they stay aboard, in a pressurized seat or room.";
		}

		/// <summary>Whether a model has no helmet in this world (<see cref="Helmetless"/>).</summary>
		public bool IsHelmetless(string model)
		{
			return !string.IsNullOrEmpty(model) && Helmetless != null && Helmetless.Contains(model);
		}

		public string ClearBedProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			return Rules.ClearBedProblem(r, View.FactionId, View.CanManage);
		}

		/// <summary>The crew member whose post (or bed) the block is, or empty.</summary>
		public string HolderOf(long blockId, bool bed)
		{
			if (View == null || blockId == 0)
				return string.Empty;
			foreach (var r in View.Records)
			{
				if ((bed ? r.BedId : r.PostId) == blockId)
					return r.Name;
			}

			return string.Empty;
		}

		/// <summary>"Veteran Mercenary": the tier and role the server named, else the role.</summary>
		public string TitleOf(CrewRecord r)
		{
			string title;
			if (View != null && View.Titles.TryGetValue(r.Id, out title) && !string.IsNullOrEmpty(title))
				return title;
			return CrewRoles.DisplayName(r.Role);
		}

		public string RecallProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			return Rules.RecallProblem(r, View.FactionId, View.CanManage);
		}

		public string DismissProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			return Rules.DismissProblem(r, View.FactionId, View.CanManage);
		}

		public string AppearanceProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			if (r == null)
				return "Select a crew member.";
			string p = Rules.ManageProblem(r, View.FactionId, View.CanManage);
			if (p != null)
				return p;
			string model = m_models[m_modelIndex];
			int health;
			if (m_health.TryGetValue(model, out health))
			{
				p = Rules.ModelProblem(r, model, health, View.BandOf(r.Id));
				if (p != null)
					return p;
			}

			return m_dirty ? null : "Change the model or colour first.";
		}

		/// <summary>Whether the crew member's tier may wear the model (unknown health: yes, the server decides).</summary>
		public bool ModelFits(CrewRecord r, string model)
		{
			int health;
			return r == null || View == null || string.IsNullOrEmpty(model) || !m_health.TryGetValue(model, out health) || View.BandOf(r.Id).Fits(health);
		}

		/// <summary>Crew of <paramref name="role"/> assigned to the block's grid.</summary>
		public int AssignedToGrid(CrewRole role)
		{
			int n = 0;
			if (View == null)
				return 0;
			foreach (var r in View.Records)
			{
				if (r.IsAssigned && r.GridId == View.GridId && r.Role == role)
					n++;
			}

			return n;
		}

		public int AssignedToGrid()
		{
			int n = 0;
			if (View == null)
				return 0;
			foreach (var r in View.Records)
			{
				if (r.IsAssigned && r.GridId == View.GridId)
					n++;
			}

			return n;
		}

		/// <summary>
		/// One frame of input. Returns the request to send to the server, or null. <paramref name="clicked"/> is a
		/// new left press this frame, <paramref name="held"/> whether the left button is down, <paramref name="wheel"/>
		/// the scroll wheel delta in notches (positive scrolls up).
		/// </summary>
		public Request HandleInput(float x, float y, bool hasCursor, bool clicked, bool held, int wheel, float now)
		{
			m_cursorX = x;
			m_cursorY = y;
			m_hasCursor = hasCursor;
			if (m_pending && now - m_pendingSince > PendingTimeout)
			{
				m_pending = false;
				SetMessage("The server did not answer. Press Refresh to try again.", true);
			}

			if (m_confirmDismissId != null && now > m_confirmUntil)
				m_confirmDismissId = null;

			if (!held)
				m_dragSlider = -1;
			if (m_dragSlider >= 0 && hasCursor)
			{
				SetSlider(m_dragSlider, x);
				return null;
			}

			if (wheel != 0 && hasCursor && m_list.Contains(x, y))
			{
				m_scroll -= wheel * RowHeight * 3f;
				ClampScroll();
			}

			if (!clicked || !hasCursor)
				return null;

			if (m_btnClose.Contains(x, y))
			{
				CloseRequested = true;
				return null;
			}

			if (m_btnRefresh.Contains(x, y) && View != null)
				return Send(new Request { Kind = RequestKind.RosterQuery, BlockId = View.BlockId }, now);

			if (View != null && m_btnLedger.Contains(x, y))
			{
				LedgerRequested = true;
				return null;
			}

			if (View != null && m_btnMemorial.Contains(x, y))
			{
				MemorialRequested = true;
				return null;
			}

			if (m_list.Contains(x, y) && View != null)
			{
				int index = (int)((y - m_list.Y + m_scroll) / RowHeight);
				if (index >= 0 && index < View.Records.Count)
					Select(View.Records[index].Id);
				return null;
			}

			var r = Selected;
			if (r == null)
				return null;

			if (m_btnAssign.Contains(x, y))
			{
				if (AssignProblem() != null)
					return null;
				var kind = View.BlockKind == PostKind.Bed ? RequestKind.AssignBed : RequestKind.Assign;
				return Send(new Request { Kind = kind, CrewId = r.Id, BlockId = View.BlockId, Watch = m_watch }, now);
			}

			if (m_btnWatch.Contains(x, y))
			{
				if (WatchProblem() != null)
					return null;
				m_watch = (m_watch + 1) % Routine.Watches;
				if (!r.IsAssigned)
					return null;
				return Send(new Request { Kind = RequestKind.SetWatch, CrewId = r.Id, BlockId = View.BlockId, Watch = m_watch }, now);
			}

			if (m_btnClearBed.Contains(x, y))
			{
				if (ClearBedProblem() != null)
					return null;
				return Send(new Request { Kind = RequestKind.ClearBed, CrewId = r.Id, BlockId = View.BlockId }, now);
			}

			if (m_btnEscort.Contains(x, y))
			{
				if (EscortProblem() != null)
					return null;
				var kind = SelectedIsPilot() ? RequestKind.EscortVehicle : RequestKind.Escort;
				return Send(new Request { Kind = kind, CrewId = r.Id, BlockId = View.BlockId }, now);
			}

			if (SelectedIsMiner() && m_btnOre.Contains(x, y))
			{
				if (OreProblem() != null)
					return null;
				return Send(new Request { Kind = RequestKind.SetOre, CrewId = r.Id, BlockId = View.BlockId, Name = NextOre() }, now);
			}

			if (SelectedIsChef() && m_btnOre.Contains(x, y))
			{
				if (MealProblem() != null)
					return null;
				return Send(new Request { Kind = RequestKind.SetMeal, CrewId = r.Id, BlockId = View.BlockId, Name = NextMeal() }, now);
			}

			if (SelectedIsFarmer() && m_btnOre.Contains(x, y))
			{
				if (CropProblem() != null)
					return null;
				return Send(new Request { Kind = RequestKind.SetCrop, CrewId = r.Id, BlockId = View.BlockId, Name = NextCrop() }, now);
			}

			if (SelectedIsBroker() && m_btnOre.Contains(x, y))
			{
				if (TradeProblem() != null)
					return null;
				string words = ChatCommands.Broker + " trade " + NextTradeLevel().ToString().ToLowerInvariant();
				return Send(new Request { Kind = RequestKind.Broker, CrewId = r.Id, BlockId = View.BlockId, Name = words }, now);
			}

			if (SelectedIsBroker() && ListsAvailable && m_btnOrder.Contains(x, y))
			{
				if (TradeProblem() == null)
					ListsRequested = r;
				return null;
			}

			if (SelectedOrders() && m_btnOrder.Contains(x, y))
			{
				if (OrderProblem() != null)
					return null;
				string words = ChatCommands.Broker + " buying " + NextTradeLevel().ToString().ToLowerInvariant();
				return Send(new Request { Kind = RequestKind.Broker, CrewId = r.Id, BlockId = View.BlockId, Name = words }, now);
			}

			if (SelectedIsPilot() && m_btnMarker.Contains(x, y))
			{
				if (m_markers.Count > 0)
					m_markerIndex = (m_markerIndex + 1) % m_markers.Count;
				return null;
			}

			if (SelectedIsPilot() && m_btnFly.Contains(x, y))
			{
				if (FlyProblem() != null)
					return null;
				if (r.Flying)
					return Send(new Request { Kind = RequestKind.StopFlight, CrewId = r.Id, BlockId = View.BlockId }, now);
				var m = m_markers[Math.Min(m_markerIndex, m_markers.Count - 1)];
				return Send(new Request { Kind = RequestKind.Fly, CrewId = r.Id, BlockId = View.BlockId, X = m.X, Y = m.Y, Z = m.Z, Name = m.Name }, now);
			}

			if (m_btnSquad.Contains(x, y))
			{
				if (SquadProblem() != null)
					return null;
				return Send(new Request { Kind = SelectedInMySquad() ? RequestKind.StandDown : RequestKind.JoinSquad, CrewId = r.Id, BlockId = View.BlockId }, now);
			}

			if (m_btnRecall.Contains(x, y))
			{
				if (RecallProblem() != null)
					return null;
				return Send(new Request { Kind = RequestKind.Recall, CrewId = r.Id, BlockId = View.BlockId }, now);
			}

			if (m_btnDismiss.Contains(x, y))
			{
				if (DismissProblem() != null)
					return null;
				if (m_confirmDismissId != r.Id)
				{
					m_confirmDismissId = r.Id;
					m_confirmUntil = now + ConfirmWindow;
					SetMessage("Click Dismiss again to let " + r.Name + " go. Their fee is not refunded.", true);
					return null;
				}

				m_confirmDismissId = null;
				return Send(new Request { Kind = RequestKind.Dismiss, CrewId = r.Id, BlockId = View.BlockId }, now);
			}

			if (m_btnModelPrev.Contains(x, y))
			{
				Step(r, -1);
				return null;
			}

			if (m_btnModelNext.Contains(x, y))
			{
				Step(r, 1);
				return null;
			}

			if (m_btnFactionColor.Contains(x, y))
			{
				m_hasColor = !m_hasColor;
				m_dirty = true;
				return null;
			}

			for (int i = 0; i < 3; i++)
			{
				if (m_sliders[i].Contains(x, y))
				{
					if (!m_hasColor)
					{
						m_hasColor = true;
					}

					m_dragSlider = i;
					SetSlider(i, x);
					return null;
				}
			}

			if (m_btnApply.Contains(x, y))
			{
				if (AppearanceProblem() != null)
					return null;
				m_dirty = false;
				var appearance = new Request
				{
					Kind = RequestKind.SetAppearance,
					CrewId = r.Id,
					BlockId = View.BlockId,
					Model = m_models[m_modelIndex],
					HasColor = m_hasColor,
					Hue = m_hsv[0],
					Saturation = m_hsv[1],
					Value = m_hsv[2],
				};
				return Send(appearance, now);
			}

			return null;
		}

		public List<DrawItem> BuildDrawList(float now)
		{
			var items = new List<DrawItem>();
			string titleText = View == null ? "Crew" : "Crew - " + View.GridName + "  [" + View.FactionTag + "]";
			Text(items, m_title, titleText, TitleScale, TextColor, TextAlign.Left);
			Text(items, m_status, StatusLine(), SmallScale, View != null && !string.IsNullOrEmpty(View.BlockProblem) ? WarnText : DimText, TextAlign.Left);

			Box(items, m_list, ListBack);
			if (View != null)
			{
				for (int i = 0; i < View.Records.Count; i++)
				{
					var r = View.Records[i];
					var row = RowRect(i);
					if (row.Bottom < m_list.Y || row.Y > m_list.Bottom)
						continue;
					if (r.Id == m_selectedId)
						Box(items, row, RowSelected, m_list);
					else if (m_hasCursor && m_list.Contains(m_cursorX, m_cursorY) && row.Contains(m_cursorX, m_cursorY))
						Box(items, row, RowHover, m_list);
					var inner = row.Inset(0.006f, 0.004f);
					var nameCol = new Rect(inner.X, inner.Y, inner.W * 0.42f, inner.H);
					var titleCol = new Rect(inner.X + (inner.W * 0.42f), inner.Y, inner.W * 0.3f, inner.H);
					Text(items, nameCol, r.Name, BodyScale, TextColor, TextAlign.Left, m_list);
					Text(items, titleCol, TitleOf(r), SmallScale, DimText, TextAlign.Left, m_list);
					Text(items, inner, StateLabel(r), SmallScale, r.State == CrewState.Reserve ? DimText : TextColor, TextAlign.Right, m_list);
				}
			}

			DrawDetail(items, now);
			Text(items, m_messageRect, CurrentHint(), SmallScale, m_messageIsWarning ? WarnText : DimText, TextAlign.Left);
			Button(items, m_btnRefresh, "Refresh", View != null && !m_pending);
			Button(items, m_btnClose, "Close", true);
			if (View != null)
				Button(items, m_btnLedger, "Ledger", true);
			if (View != null)
				Button(items, m_btnMemorial, "Memorial (" + View.MemorialLines.Count + ")", View.MemorialLines.Count > 0);
			return items;
		}

		private static void Box(List<DrawItem> items, Rect r, Rgba color, Rect clip = default(Rect))
		{
			items.Add(new DrawItem { Kind = DrawKind.Box, Rect = r, Color = color, Clip = clip });
		}

		private static void Text(List<DrawItem> items, Rect r, string text, float scale, Rgba color, TextAlign align, Rect clip = default(Rect))
		{
			if (string.IsNullOrEmpty(text))
				return;
			items.Add(new DrawItem { Kind = DrawKind.Text, Rect = r, Text = text, Scale = scale, Color = color, Align = align, Clip = clip });
		}

		private void DrawDetail(List<DrawItem> items, float now)
		{
			var r = Selected;
			float x = m_detail.X;
			float w = m_detail.W;
			if (r == null)
			{
				Text(items, new Rect(x, m_detail.Y, w, 0.03f), View == null ? string.Empty : "Select a crew member on the left.", BodyScale, DimText, TextAlign.Left);
				return;
			}

			Text(items, new Rect(x, m_detail.Y, w, 0.035f), r.Name, TitleScale, TextColor, TextAlign.Left);
			Text(items, new Rect(x, m_detail.Y + 0.04f, w, 0.028f), TitleOf(r) + "  -  " + StateLabel(r), BodyScale, TextColor, TextAlign.Left);
			Text(items, new Rect(x, m_detail.Y + 0.068f, w, 0.028f), PlaceLine(r), SmallScale, DimText, TextAlign.Left);
			string hired = "Hired from " + (string.IsNullOrEmpty(r.HiredFrom) ? "an NPC station" : r.HiredFrom) + " for " + r.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " SC";
			Text(items, new Rect(x, m_detail.Y + 0.094f, w, 0.028f), View != null && View.Wages ? WageLine(r, PayOf(r), NextTierDaysOf(r)) : hired, SmallScale, DimText, TextAlign.Left);

			Button(items, m_btnAssign, View != null && View.BlockKind == PostKind.Bed ? "Bed here" : "Post here", AssignProblem() == null);
			Button(items, m_btnWatch, "Watch " + (m_watch + 1) + " of " + Routine.Watches, WatchProblem() == null);
			Button(items, m_btnClearBed, "Take bed away", ClearBedProblem() == null);
			string squadLabel = !SelectedInMySquad() ? "Take into my squad" : r.EscortRank == EscortRank.Leader ? "Stand down escort" : "Stand down";
			Button(items, m_btnSquad, squadLabel, SquadProblem() == null);
			Button(items, m_btnEscort, SelectedIsPilot() ? "Crew my escort" : "Lead my escort", EscortProblem() == null);
			if (SelectedIsPilot())
			{
				string marker = m_markers.Count == 0 ? "No GPS markers" : "To: " + m_markers[Math.Min(m_markerIndex, m_markers.Count - 1)].Name;
				Button(items, m_btnMarker, marker, m_markers.Count > 1);
				Button(items, m_btnFly, r.Flying ? "Stop (" + r.FlyName + ")" : "Fly there", FlyProblem() == null);
			}

			if (SelectedIsMiner())
				Button(items, m_btnOre, "Ore: " + (string.IsNullOrEmpty(r.Ore) ? "nearest" : r.Ore), OreProblem() == null);
			if (SelectedIsChef())
				Button(items, m_btnOre, "Meal: " + (string.IsNullOrEmpty(r.Meal) ? "menu" : r.Meal), MealProblem() == null);
			if (SelectedIsFarmer())
				Button(items, m_btnOre, "Crop: " + (string.IsNullOrEmpty(r.Crop) ? "balanced" : r.Crop), CropProblem() == null);
			if (SelectedIsBroker())
				Button(items, m_btnOre, "Trading: " + TradeLevel().ToString().ToLowerInvariant(), TradeProblem() == null);
			if (SelectedIsBroker() && ListsAvailable)
				Button(items, m_btnOrder, "Lists...", TradeProblem() == null);
			if (SelectedOrders())
				Button(items, m_btnOrder, "Ordering: " + TradeLevel().ToString().ToLowerInvariant(), OrderProblem() == null);
			Button(items, m_btnRecall, "Recall", RecallProblem() == null);
			Button(items, m_btnDismiss, m_confirmDismissId == r.Id && now <= m_confirmUntil ? "Confirm dismiss" : "Dismiss", DismissProblem() == null);

			Text(items, m_appearanceHeader, "Appearance", BodyScale, TextColor, TextAlign.Left);
			Button(items, m_btnModelPrev, "<", true);
			Box(items, m_modelLabel, SliderTrack);
			Text(items, m_modelLabel.Inset(0.006f, 0.004f), m_modelLabels[m_modelIndex], BodyScale, TextColor, TextAlign.Center);
			Button(items, m_btnModelNext, ">", true);
			Button(items, m_btnFactionColor, m_hasColor ? "Custom colour (click for faction colour)" : "Faction colour (click to customise)", true);

			string[] names = { "Hue", "Saturation", "Value" };
			for (int i = 0; i < 3; i++)
			{
				var s = m_sliders[i];
				Text(items, new Rect(x, s.Y - 0.002f, 0.09f, s.H), names[i], SmallScale, m_hasColor ? TextColor : DimText, TextAlign.Left);
				Box(items, s, SliderTrack);
				Box(items, new Rect(s.X, s.Y, s.W * m_hsv[i], s.H), m_hasColor ? SliderFill : ButtonDisabled);
			}

			Box(items, m_swatch, m_hasColor ? Rgba.FromHsv(m_hsv[0], m_hsv[1], m_hsv[2]) : ButtonDisabled);
			if (!m_hasColor)
				Text(items, m_swatch, "faction", SmallScale, DimText, TextAlign.Center);
			Button(items, m_btnApply, "Apply appearance", AppearanceProblem() == null);
			float noteY = m_btnApply.Bottom + 0.008f;
			if (r.State == CrewState.Deployed && m_models[m_modelIndex] != r.Model)
			{
				Text(items, new Rect(x, noteY, w, 0.026f), "A new model shows when " + r.Name + " next deploys; colour changes at once.", SmallScale, DimText, TextAlign.Left);
				noteY += 0.028f;
			}

			if (IsHelmetless(m_models[m_modelIndex]))
				Text(items, new Rect(x, noteY, w, 0.026f), "No helmet: needs breathable air, stays aboard on airless ground.", SmallScale, DimText, TextAlign.Left);
		}

		private int PayOf(CrewRecord r)
		{
			int v;
			return View != null && View.Pay.TryGetValue(r.Id, out v) ? v : 0;
		}

		private int NextTierDaysOf(CrewRecord r)
		{
			int v;
			return View != null && View.NextTierDays.TryGetValue(r.Id, out v) ? v : 0;
		}

		/// <summary>"Post: Turret 3   Bed: Bunk 2   Watch 2" for the detail pane.</summary>
		private string PlaceLine(CrewRecord r)
		{
			string post = r.PostId == 0 ? "none" : BlockName(r.PostId);
			string bed = r.BedId == 0 ? "none" : BlockName(r.BedId);
			return "Post: " + post + "    Bed: " + bed + "    Watch " + (r.Watch + 1);
		}

		private string BlockName(long id)
		{
			string name;
			return View != null && View.BlockNames.TryGetValue(id, out name) && !string.IsNullOrEmpty(name) ? name : "a block";
		}

		private string StatusLine()
		{
			if (View == null)
				return string.Empty;
			if (!string.IsNullOrEmpty(View.BlockProblem))
				return View.BlockProblem;
			var escort = View.EscortLeader();
			string squad = View.MaxSquad > 0 ? "    Your squad: " + View.SquadSize() + " / " + View.MaxSquad : string.Empty;
			if (escort != null)
				squad += "    Escort: " + escort.Name;
			return "Assigned to this grid: " + AssignedToGrid() + " / " + View.GridCap +
				   "    Faction roster: " + View.Records.Count + " / " + View.FactionCap + squad;
		}

		/// <summary>The reason a hovered disabled button is disabled, else the current message.</summary>
		private string CurrentHint()
		{
			if (m_hasCursor && Selected != null)
			{
				if (m_btnAssign.Contains(m_cursorX, m_cursorY))
					return AssignProblem() ?? m_message;
				if (m_btnRecall.Contains(m_cursorX, m_cursorY))
					return RecallProblem() ?? m_message;
				if (m_btnWatch.Contains(m_cursorX, m_cursorY))
					return WatchProblem() ?? m_message;
				if (m_btnClearBed.Contains(m_cursorX, m_cursorY))
					return ClearBedProblem() ?? m_message;
				if (m_btnSquad.Contains(m_cursorX, m_cursorY))
					return SquadProblem() ?? SquadAirNote() ?? m_message;
				if (m_btnEscort.Contains(m_cursorX, m_cursorY))
					return EscortProblem() ?? m_message;
				if (SelectedIsPilot() && m_btnFly.Contains(m_cursorX, m_cursorY))
					return FlyProblem() ?? m_message;
				if (SelectedIsMiner() && m_btnOre.Contains(m_cursorX, m_cursorY))
					return OreProblem() ?? "Click for the next ore: " + (NextOre().Length == 0 ? "the nearest" : NextOre()) + ".";
				if (SelectedIsChef() && m_btnOre.Contains(m_cursorX, m_cursorY))
					return MealProblem() ?? "Click for the next meal: " + (NextMeal().Length == 0 ? "the menu" : NextMeal()) + ".";
				if (SelectedIsFarmer() && m_btnOre.Contains(m_cursorX, m_cursorY))
					return CropProblem() ?? "Click for the next crop: " + (NextCrop().Length == 0 ? "balanced" : NextCrop()) + ".";
				if (SelectedIsBroker() && m_btnOre.Contains(m_cursorX, m_cursorY))
					return TradeProblem() ?? TradeHint();
				if (SelectedIsBroker() && ListsAvailable && m_btnOrder.Contains(m_cursorX, m_cursorY))
					return TradeProblem() ?? "Opens the broker's wish list and sell list, to pick items and their stock.";
				if (SelectedOrders() && m_btnOrder.Contains(m_cursorX, m_cursorY))
					return OrderProblem() ?? OrderHint();
				if (SelectedIsPilot() && m_btnMarker.Contains(m_cursorX, m_cursorY))
					return m_markers.Count > 1 ? "Click for your next GPS marker." : m_message;
				if (m_btnDismiss.Contains(m_cursorX, m_cursorY))
					return DismissProblem() ?? m_message;
				if (m_btnApply.Contains(m_cursorX, m_cursorY))
					return AppearanceProblem() ?? m_message;
			}

			return m_message;
		}

		private Request Send(Request q, float now)
		{
			if (q.Kind != RequestKind.RosterQuery)
			{
				m_pending = true;
				m_pendingSince = now;
			}

			SetMessage(q.Kind == RequestKind.RosterQuery ? "Refreshing..." : "Sent. Waiting for the server...", false);
			return q;
		}

		private void Select(string id)
		{
			m_selectedId = id;
			m_confirmDismissId = null;
			LoadEditBuffer(Find(id));
		}

		/// <summary>The next model in <paramref name="direction"/> that the crew member's tier may wear.</summary>
		private void Step(CrewRecord r, int direction)
		{
			int n = m_models.Count;
			for (int i = 1; i <= n; i++)
			{
				int index = (((m_modelIndex + (direction * i)) % n) + n) % n;
				if (ModelFits(r, m_models[index]))
				{
					m_modelIndex = index;
					m_dirty = true;
					return;
				}
			}
		}

		private string Label(string model)
		{
			int health;
			string label = ModelLabel(model);
			return !string.IsNullOrEmpty(model) && m_health.TryGetValue(model, out health) ? label + " (" + health + ")" : label;
		}

		private void LoadEditBuffer(CrewRecord r)
		{
			m_dirty = false;
			m_watch = r == null ? 0 : r.Watch;
			if (r == null)
			{
				m_modelIndex = 0;
				m_hasColor = false;
				m_hsv[0] = 0f;
				m_hsv[1] = 0.6f;
				m_hsv[2] = 0.6f;
				return;
			}

			int index = m_models.IndexOf(r.Model ?? string.Empty);
			if (index < 0)
			{
				m_models.Add(r.Model);
				m_modelLabels.Add(Label(r.Model));
				index = m_models.Count - 1;
			}

			m_modelIndex = index;
			m_hasColor = r.HasColor;
			m_hsv[0] = r.HasColor ? r.Hue : 0f;
			m_hsv[1] = r.HasColor ? r.Saturation : 0.6f;
			m_hsv[2] = r.HasColor ? r.Value : 0.6f;
		}

		private void SetSlider(int i, float x)
		{
			var s = m_sliders[i];
			float v = (x - s.X) / s.W;
			m_hsv[i] = v < 0f ? 0f : (v > 1f ? 1f : v);
			m_dirty = true;
		}

		private CrewRecord Find(string id)
		{
			if (View == null || id == null)
				return null;
			foreach (var r in View.Records)
			{
				if (r.Id == id)
					return r;
			}

			return null;
		}

		private void ClampScroll()
		{
			int count = View == null ? 0 : View.Records.Count;
			float max = (count * RowHeight) - m_list.H;
			if (max < 0f)
				max = 0f;
			if (m_scroll > max)
				m_scroll = max;
			if (m_scroll < 0f)
				m_scroll = 0f;
		}

		private void Layout()
		{
			var p = Panel;
			const float pad = 0.018f;
			m_title = new Rect(p.X + pad, p.Y + pad, p.W - (2f * pad), 0.04f);
			m_status = new Rect(p.X + pad, p.Y + 0.062f, p.W - (2f * pad), 0.028f);
			float top = p.Y + 0.1f;
			float bottomBar = 0.085f;
			m_list = new Rect(p.X + pad, top, p.W * 0.42f, p.H - (top - p.Y) - bottomBar);
			float dx = m_list.Right + 0.022f;
			float dw = p.Right - pad - dx;
			m_detail = new Rect(dx, top, dw, m_list.H);

			float by = top + 0.13f;
			float bw = (dw - 0.02f) / 3f;
			m_btnAssign = new Rect(dx, by, bw, 0.04f);
			m_btnRecall = new Rect(dx + bw + 0.01f, by, bw, 0.04f);
			m_btnDismiss = new Rect(dx + (2f * (bw + 0.01f)), by, bw, 0.04f);
			m_btnWatch = new Rect(dx, by + 0.05f, bw, 0.04f);
			m_btnClearBed = new Rect(dx + bw + 0.01f, by + 0.05f, bw, 0.04f);
			m_btnSquad = new Rect(dx + (2f * (bw + 0.01f)), by + 0.05f, bw, 0.04f);
			m_btnEscort = new Rect(dx + (2f * (bw + 0.01f)), by + 0.1f, bw, 0.04f);
			m_btnMarker = new Rect(dx, by + 0.1f, bw, 0.04f);
			m_btnFly = new Rect(dx + bw + 0.01f, by + 0.1f, bw, 0.04f);
			m_btnOre = new Rect(dx, by + 0.1f, bw, 0.04f);
			m_btnOrder = new Rect(dx + bw + 0.01f, by + 0.1f, bw, 0.04f);

			m_appearanceHeader = new Rect(dx, by + 0.165f, dw, 0.03f);
			float my = by + 0.2f;
			m_btnModelPrev = new Rect(dx, my, 0.035f, 0.036f);
			m_btnModelNext = new Rect(dx + dw - 0.035f, my, 0.035f, 0.036f);
			m_modelLabel = new Rect(m_btnModelPrev.Right + 0.008f, my, m_btnModelNext.X - m_btnModelPrev.Right - 0.016f, 0.036f);
			m_btnFactionColor = new Rect(dx, my + 0.048f, dw, 0.036f);

			float sy = my + 0.098f;
			float sx = dx + 0.095f;
			float sw = dw - 0.095f - 0.1f;
			for (int i = 0; i < 3; i++)
				m_sliders[i] = new Rect(sx, sy + (i * 0.036f), sw, 0.024f);
			m_swatch = new Rect(sx + sw + 0.015f, sy, 0.085f, (2f * 0.036f) + 0.024f);
			m_btnApply = new Rect(dx, sy + (3f * 0.036f) + 0.01f, dw, 0.04f);

			m_messageRect = new Rect(p.X + pad, p.Bottom - bottomBar + 0.012f, p.W - (2f * pad), 0.028f);
			m_btnClose = new Rect(p.Right - pad - 0.1f, p.Bottom - 0.048f, 0.1f, 0.036f);
			m_btnRefresh = new Rect(m_btnClose.X - 0.11f, p.Bottom - 0.048f, 0.1f, 0.036f);
			m_btnLedger = new Rect(m_btnRefresh.X - 0.11f, p.Bottom - 0.048f, 0.1f, 0.036f);
			m_btnMemorial = new Rect(m_btnLedger.X - 0.15f, p.Bottom - 0.048f, 0.14f, 0.036f);
		}

		private void Button(List<DrawItem> items, Rect r, string label, bool enabled)
		{
			bool hover = enabled && m_hasCursor && r.Contains(m_cursorX, m_cursorY);
			Box(items, r, enabled ? (hover ? ButtonHover : ButtonBack) : ButtonDisabled);
			Text(items, r.Inset(0.004f, 0.006f), label, BodyScale, enabled ? TextColor : DimText, TextAlign.Center);
		}

		/// <summary>A pilot crews its vehicle in the viewer's escort (Phase 8); the server checks the vehicle.</summary>
		private string EscortVehicleProblem()
		{
			if (View == null)
				return "Loading roster...";
			if (m_pending)
				return "Waiting for the server...";
			var r = Selected;
			string other = r.InGroup ? View.LeaderName(r.GroupLeaderIdentityId) : null;
			int vehicles = 0;
			foreach (var e in View.Records)
			{
				if (e.IsEscortVehicle && e.VipIdentityId == View.ViewerIdentityId)
					vehicles++;
			}

			bool hasLeader = View.EscortLeader() != null;
			return Rules.EscortVehicleProblem(r, View.FactionId, View.CanManage, View.ViewerIdentityId, other, r.PostId != 0, hasLeader, vehicles, r.GridName, false, HelmDriver.RemoteControl);
		}
	}
}
