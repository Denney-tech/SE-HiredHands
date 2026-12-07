using System;
using System.Collections.Generic;
using System.Globalization;
using HiredHands.Core;
using RichHudFramework.UI;
using RichHudFramework.UI.Client;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// The broker's item window (user, 2026-12-06): its wish list or sell list, a search over every item the world
	/// knows, and for each row the stock with − and + and Add or Remove. Each change goes to the server as the chat
	/// command would (<see cref="ItemListModel"/>), and the window keeps its own copy of the list in step.
	/// </summary>
	public class ItemWindow : WindowBase
	{
		private const int Rows = 12;
		private const int NewWishStock = 10;

		private readonly Action<string, string> m_send;
		private readonly HudChain m_layout;
		private readonly LabelBoxButton m_wantsTab;
		private readonly LabelBoxButton m_sellsTab;
		private readonly TextField m_search;
		private readonly Label m_hint;
		private readonly HudChain m_rows;
		private readonly List<KeyValuePair<string, string>> m_known = new List<KeyValuePair<string, string>>();
		private Dictionary<string, int> m_wants = new Dictionary<string, int>();
		private Dictionary<string, int> m_sells = new Dictionary<string, int>();
		private ItemListKind m_kind;
		private string m_brokerId = string.Empty;
		private string m_lastSearch;

		/// <param name="send">Sends a broker request: the broker's crew id and the command words.</param>
		public ItemWindow(HudParentBase parent, Action<string, string> send)
			: base(parent)
		{
			m_send = send;
			Size = new Vector2(620f, 640f);
			MinimumSize = new Vector2(520f, 420f);
			header.Color = new Color(42, 54, 66, 240);
			windowBg.Color = new Color(20, 26, 34, 235);
			BorderColor = new Color(70, 110, 140, 255);
			Visible = false;

			m_layout = new HudChain(true, body)
			{
				ParentAlignment = ParentAlignments.InnerTop,
				DimAlignment = DimAlignments.UnpaddedWidth,
				SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainAlignAxis,
				Spacing = 6f,
				Padding = new Vector2(12f, 10f),
			};
			var tabs = new HudChain(false) { SizingMode = HudChainSizingModes.FitChainBoth, Spacing = 8f };
			m_wantsTab = Button("Wish list", 140f);
			m_sellsTab = Button("Sell list", 140f);
			m_wantsTab.MouseInput.LeftClicked += (s, a) => Show(ItemListKind.Wants);
			m_sellsTab.MouseInput.LeftClicked += (s, a) => Show(ItemListKind.Sells);
			var close = Button("Close", 100f);
			close.MouseInput.LeftClicked += (s, a) => Close();
			tabs.Add(m_wantsTab);
			tabs.Add(m_sellsTab);
			tabs.Add(close);
			m_search = new TextField { Height = 30f, Format = GlyphFormat.White };
			m_hint = new Label { Format = GlyphFormat.Blueish.WithSize(0.85f), AutoResize = true };
			m_rows = new HudChain(true) { SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainAlignAxis, Spacing = 3f };
			m_layout.Add(tabs);
			m_layout.Add(m_search);
			m_layout.Add(m_hint);
			m_layout.Add(m_rows);
		}

		public bool IsOpen
		{
			get { return Visible; }
		}

		private Dictionary<string, int> List
		{
			get { return m_kind == ItemListKind.Wants ? m_wants : m_sells; }
		}

		/// <summary>Opens on the broker's wish list, from its record as the roster last showed it.</summary>
		public void Open(CrewRecord broker, IList<KeyValuePair<string, string>> known)
		{
			m_brokerId = broker.Id;
			m_wants = TradeLists.ParseWants(broker.Wants);
			m_sells = TradeLists.ParseSells(broker.Sells);
			m_known.Clear();
			if (known != null)
				m_known.AddRange(known);
			HeaderText = broker.Name + ": trade lists";
			m_search.Text = string.Empty;
			Visible = true;
			GetWindowFocus();
			Show(ItemListKind.Wants);
		}

		public void Close()
		{
			Visible = false;
		}

		/// <summary>Every frame while open: lists again when the search text changed.</summary>
		public void Update()
		{
			if (!Visible)
				return;
			string s = m_search.Text.ToString();
			if (s != m_lastSearch)
				Refresh();
		}

		private static LabelBoxButton Button(string text, float width)
		{
			return new LabelBoxButton
			{
				Text = text,
				Format = GlyphFormat.Blueish.WithAlignment(TextAlignment.Center),
				AutoResize = false,
				Size = new Vector2(width, 28f),
				Color = new Color(42, 54, 66, 230),
				HighlightColor = new Color(70, 110, 140, 240),
			};
		}

		private void Show(ItemListKind kind)
		{
			m_kind = kind;
			m_wantsTab.Color = kind == ItemListKind.Wants ? new Color(70, 110, 140, 240) : new Color(42, 54, 66, 230);
			m_sellsTab.Color = kind == ItemListKind.Sells ? new Color(70, 110, 140, 240) : new Color(42, 54, 66, 230);
			Refresh();
		}

		private void Refresh()
		{
			m_lastSearch = m_search.Text.ToString();
			var matches = ItemListModel.Matches(m_known, m_lastSearch, List);
			m_rows.Clear();
			int shown = Math.Min(Rows, matches.Count);
			for (int i = 0; i < shown; i++)
				m_rows.Add(MakeRow(matches[i].Key, matches[i].Value));
			string what = m_kind == ItemListKind.Wants ? "The broker keeps this many in stock (0: buys only on away teams)." : "The broker sells all but this many.";
			if (m_lastSearch.Trim().Length == 0)
				m_hint.Text = (matches.Count == 0 ? "The list is empty. Type part of an item's name above to find one. " : "Type above to find more items. ") + what;
			else
				m_hint.Text = (matches.Count > shown ? "Showing " + shown + " of " + matches.Count + ": type more to narrow it. " : string.Empty) + what;
		}

		private HudChain MakeRow(string id, string name)
		{
			var row = new HudChain(false) { SizingMode = HudChainSizingModes.FitChainBoth, Spacing = 6f };
			var label = new Label { Format = GlyphFormat.White, AutoResize = false, Size = new Vector2(300f, 28f), Text = name };
			row.Add(label);
			int keep;
			if (List.TryGetValue(id, out keep))
			{
				var count = new Label { Format = GlyphFormat.Blueish, AutoResize = false, Size = new Vector2(90f, 28f), Text = "keep " + keep.ToString("N0", CultureInfo.InvariantCulture) };
				var down = Button("-", 32f);
				var up = Button("+", 32f);
				var remove = Button("Remove", 90f);
				down.MouseInput.LeftClicked += (s, a) => Set(id, ItemListModel.Step(keep, false));
				up.MouseInput.LeftClicked += (s, a) => Set(id, ItemListModel.Step(keep, true));
				remove.MouseInput.LeftClicked += (s, a) => Remove(id);
				row.Add(count);
				row.Add(down);
				row.Add(up);
				row.Add(remove);
			}
			else
			{
				var add = Button("Add", 90f);
				add.MouseInput.LeftClicked += (s, a) => Set(id, m_kind == ItemListKind.Wants ? NewWishStock : 0);
				row.Add(add);
			}

			return row;
		}

		private void Set(string id, int keep)
		{
			List[id] = keep;
			m_send(m_brokerId, ItemListModel.SetCommand(m_kind, id, keep));
			Refresh();
		}

		private void Remove(string id)
		{
			List.Remove(id);
			m_send(m_brokerId, ItemListModel.RemoveCommand(m_kind, id));
			Refresh();
		}
	}
}
