using System.Collections.Generic;
using RichHudFramework.UI;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// A page of lines with a Close button (Phase 15): the crew screen's ledger and memorial. At most
	/// <see cref="MaxLines"/> lines show; the rest are counted.
	/// </summary>
	public class TextWindow : WindowBase
	{
		private const int MaxLines = 24;

		private readonly HudChain m_lines;

		public TextWindow(HudParentBase parent)
			: base(parent)
		{
			Size = new Vector2(560f, 520f);
			MinimumSize = new Vector2(420f, 300f);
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
			var close = new LabelBoxButton
			{
				Text = "Close",
				Format = GlyphFormat.Blueish.WithAlignment(TextAlignment.Center),
				AutoResize = false,
				Size = new Vector2(100f, 28f),
				Color = new Color(42, 54, 66, 230),
				HighlightColor = new Color(70, 110, 140, 240),
			};
			close.MouseInput.LeftClicked += (s, a) => Close();
			m_lines = new HudChain(true) { SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainAlignAxis, Spacing = 2f };
			layout.Add(close);
			layout.Add(m_lines);
		}

		public bool IsOpen
		{
			get { return Visible; }
		}

		public void Open(string title, IList<string> lines)
		{
			HeaderText = title;
			m_lines.Clear();
			int shown = 0;
			foreach (string line in lines)
			{
				if (shown == MaxLines)
				{
					m_lines.Add(Line("... and " + (lines.Count - MaxLines) + " more."));
					break;
				}

				m_lines.Add(Line(line));
				shown++;
			}

			if (lines.Count == 0)
				m_lines.Add(Line("Nothing yet."));
			Visible = true;
			GetWindowFocus();
		}

		public void Close()
		{
			Visible = false;
		}

		private static Label Line(string text)
		{
			return new Label { Text = text, Format = GlyphFormat.White.WithSize(0.9f), AutoResize = true };
		}
	}
}
