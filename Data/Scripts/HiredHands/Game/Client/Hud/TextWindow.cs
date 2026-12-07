using System;
using System.Collections.Generic;
using RichHudFramework.UI;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// Pages of lines with Previous, Next and Close (Phase 15): the crew screen's ledger and memorial. Each page holds
	/// <see cref="PerPage"/> lines, which fit the window at its starting and its smallest size, so every line can be
	/// read whatever the list's length.
	/// </summary>
	public class TextWindow : WindowBase
	{
		private const int PerPage = 15;

		private readonly HudChain m_lines;
		private readonly Label m_pageLabel;
		private readonly LabelBoxButton m_prev;
		private readonly LabelBoxButton m_next;
		private readonly List<string> m_all = new List<string>();
		private int m_page;

		public TextWindow(HudParentBase parent)
			: base(parent)
		{
			Size = new Vector2(680f, 520f);
			MinimumSize = new Vector2(560f, 520f);
			header.Color = new Color(42, 54, 66, 240);
			windowBg.Color = new Color(20, 26, 34, 235);
			BorderColor = new Color(70, 110, 140, 255);
			Visible = false;

			var layout = new HudChain(true, body)
			{
				ParentAlignment = ParentAlignments.InnerTop,
				DimAlignment = DimAlignments.UnpaddedWidth,
				SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainAlignAxis,
				Spacing = 6f,
				Padding = new Vector2(12f, 10f),
			};
			var bar = new HudChain(false) { SizingMode = HudChainSizingModes.FitChainBoth, Spacing = 8f };
			m_prev = Button("< Previous");
			m_next = Button("Next >");
			var close = Button("Close");
			m_prev.MouseInput.LeftClicked += (s, a) => Turn(-1);
			m_next.MouseInput.LeftClicked += (s, a) => Turn(1);
			close.MouseInput.LeftClicked += (s, a) => Close();
			m_pageLabel = new Label { Format = GlyphFormat.Blueish.WithSize(0.85f), AutoResize = true };
			bar.Add(m_prev);
			bar.Add(m_next);
			bar.Add(close);
			bar.Add(m_pageLabel);
			m_lines = new HudChain(true) { SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainAlignAxis, Spacing = 2f };
			layout.Add(bar);
			layout.Add(m_lines);
		}

		public bool IsOpen
		{
			get { return Visible; }
		}

		private int Pages
		{
			get { return Math.Max(1, (m_all.Count + PerPage - 1) / PerPage); }
		}

		public void Open(string title, IList<string> lines)
		{
			HeaderText = title;
			m_all.Clear();
			if (lines != null)
				m_all.AddRange(lines);
			if (m_all.Count == 0)
				m_all.Add("Nothing yet.");
			m_page = 0;
			ShowPage();
			Visible = true;
			GetWindowFocus();
		}

		public void Close()
		{
			Visible = false;
		}

		private static LabelBoxButton Button(string text)
		{
			return new LabelBoxButton
			{
				Text = text,
				Format = GlyphFormat.Blueish.WithAlignment(TextAlignment.Center),
				AutoResize = false,
				Size = new Vector2(110f, 28f),
				Color = new Color(42, 54, 66, 230),
				HighlightColor = new Color(70, 110, 140, 240),
			};
		}

		private static Label Line(string text)
		{
			return new Label { Text = text, Format = GlyphFormat.White.WithSize(0.9f), AutoResize = true };
		}

		private void Turn(int by)
		{
			int page = Math.Max(0, Math.Min(Pages - 1, m_page + by));
			if (page == m_page)
				return;
			m_page = page;
			ShowPage();
		}

		private void ShowPage()
		{
			m_lines.Clear();
			for (int i = m_page * PerPage; i < m_all.Count && i < (m_page + 1) * PerPage; i++)
				m_lines.Add(Line(m_all[i]));
			m_pageLabel.Text = "Page " + (m_page + 1) + " of " + Pages;
			m_prev.Visible = m_page > 0;
			m_next.Visible = m_page < Pages - 1;
		}
	}
}
