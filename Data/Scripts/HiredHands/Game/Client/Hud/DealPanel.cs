using System;
using System.Collections.Generic;
using HiredHands.Core;
using RichHudFramework.UI;
using RichHudFramework.UI.Client;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// The deal prompts (user, 2026-12-06: answered by clicking): each open deal at the screen's right edge with its
	/// crew member, the proposal, the time left and Yes and No buttons. Clicking needs the cursor, which shows while
	/// chat is open, so each prompt says to press Enter.
	/// </summary>
	public class DealPanel
	{
		private const float PromptWidth = 460f;

		private readonly HudChain m_chain;
		private readonly List<Row> m_rows = new List<Row>();
		private readonly Action<DealPrompt, bool> m_answered;

		public DealPanel(HudParentBase parent, Action<DealPrompt, bool> answered)
		{
			m_answered = answered;
			m_chain = new HudChain(true, parent)
			{
				ParentAlignment = ParentAlignments.InnerRight,
				Offset = new Vector2(-24f, 120f),
				SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainBoth,
				Spacing = 8f,
			};
		}

		/// <summary>Shows exactly the open prompts, with their time left.</summary>
		public void Show(IList<DealPrompt> open, float now)
		{
			bool same = open.Count == m_rows.Count;
			for (int i = 0; same && i < open.Count; i++)
				same = m_rows[i].Prompt == open[i];
			if (!same)
				Rebuild(open);
			foreach (var row in m_rows)
				row.Footer.Text = DealPrompts.TimeLeft(row.Prompt, now) + " left. Press Enter, then click.";
		}

		private static LabelBoxButton Button(string label)
		{
			return new LabelBoxButton
			{
				Text = label,
				Format = GlyphFormat.Blueish.WithAlignment(TextAlignment.Center),
				AutoResize = false,
				Size = new Vector2(90f, 30f),
				Color = new Color(42, 54, 66, 230),
				HighlightColor = new Color(70, 110, 140, 240),
			};
		}

		private void Rebuild(IList<DealPrompt> open)
		{
			foreach (var row in m_rows)
				m_chain.Remove(x => x.Element == row.Box);
			m_rows.Clear();
			foreach (var p in open)
				m_rows.Add(MakeRow(p));
		}

		private Row MakeRow(DealPrompt p)
		{
			var box = new HudChain(true)
			{
				SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainBoth,
				Spacing = 4f,
				Padding = new Vector2(10f, 8f),
			};
			var back = new TexturedBox(box) { Color = new Color(20, 26, 34, 215), DimAlignment = DimAlignments.Size, ZOffset = -1 };
			var text = new Label
			{
				Format = GlyphFormat.White,
				BuilderMode = TextBuilderModes.Wrapped,
				AutoResize = true,
				LineWrapWidth = PromptWidth,
				Text = p.Name + ": " + p.Text,
			};
			var buttons = new HudChain(false) { SizingMode = HudChainSizingModes.FitChainBoth, Spacing = 8f };
			var yes = Button("Yes");
			var no = Button("No");
			yes.MouseInput.LeftClicked += (sender, args) => Answer(p, true);
			no.MouseInput.LeftClicked += (sender, args) => Answer(p, false);
			buttons.Add(yes);
			buttons.Add(no);
			var footer = new Label { Format = GlyphFormat.Blueish.WithSize(0.85f), AutoResize = true };
			box.Add(text);
			box.Add(buttons);
			box.Add(footer);
			m_chain.Add(box);
			return new Row { Prompt = p, Box = box, Back = back, Footer = footer };
		}

		private void Answer(DealPrompt p, bool yes)
		{
			if (m_answered != null)
				m_answered(p, yes);
		}

		private sealed class Row
		{
			public DealPrompt Prompt;
			public HudChain Box;
			public TexturedBox Back;
			public Label Footer;
		}
	}
}
