using System;
using System.Collections.Generic;
using HiredHands.Core;
using HiredHands.Core.Ui;
using Sandbox.ModAPI;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Game.Client
{
	/// <summary>
	/// The crew screen as a game screen (Warfare 3's MyModScreen). It only paints and forwards input; layout,
	/// state and rules live in <see cref="CrewScreenModel"/>.
	/// </summary>
	public class CrewScreen : MyModScreen
	{
		private const string Font = "White";
		private static readonly MyStringId Square = MyStringId.GetOrCompute("Square");
		private static readonly Vector2 PanelCenter = new Vector2(0.5f, 0.5f);
		private static readonly Vector2 PanelSize = new Vector2(0.8f, 0.84f);

		public CrewScreen(List<string> models)
			: base("HiredHandsCrew", PanelCenter, PanelSize, Vector4.One, null, false)
		{
			Model = new CrewScreenModel(new Rect(PanelCenter.X - (PanelSize.X / 2f), PanelCenter.Y - (PanelSize.Y / 2f), PanelSize.X, PanelSize.Y), models, ModelCatalog.Healths(models));
			Model.Helmetless = ModelCatalog.Helmetless(models);
			CloseOnEscape = true;
			CloseButtonEnabled = false;
			EnabledBackgroundFade = true;
			PausesGameInSinglePlayer = false;
		}

		public CrewScreenModel Model { get; private set; }

		/// <summary>Opens the broker's item window (Rich HUD); null when it can't.</summary>
		public Action<CrewRecord> OpenLists { get; set; }

		/// <summary>Shows a page of lines: the ledger and the memorial (Phase 15).</summary>
		public Action<string, List<string>> OpenText { get; set; }

		protected override void OnHandleInput()
		{
			Vector2 cursor;
			bool hasCursor = MyScreenSpace.TryGetCursorPosition(out cursor);
			var input = MyAPIGateway.Input;
			int wheel = input.DeltaMouseScrollWheelValue() / 120;
			var request = Model.HandleInput(cursor.X, cursor.Y, hasCursor, input.IsNewLeftMousePressed(), input.IsLeftMousePressed(), wheel, ClientCore.Now());
			if (request != null)
				ClientCore.Send(request);
			if (Model.ListsRequested != null)
			{
				var broker = Model.ListsRequested;
				Model.ListsRequested = null;
				if (OpenLists != null)
				{
					Close();
					OpenLists(broker);
					return;
				}
			}

			if ((Model.LedgerRequested || Model.MemorialRequested) && OpenText != null && Model.View != null)
			{
				bool ledger = Model.LedgerRequested;
				Model.LedgerRequested = Model.MemorialRequested = false;
				var view = Model.View;
				Close();
				if (ledger)
					OpenText("Crew ledger: " + view.FactionTag, view.LedgerLines);
				else
					OpenText("Memorial: " + view.FactionTag, view.MemorialLines);
				return;
			}

			if (Model.CloseRequested)
				Close();
		}

		protected override void OnDraw(float transitionAlpha)
		{
			foreach (var item in Model.BuildDrawList(ClientCore.Now()))
			{
				if (item.Clip.W > 0f)
				{
					using (MyScreenSpace.UsingScissorRectangle(new RectangleF(item.Clip.X, item.Clip.Y, item.Clip.W, item.Clip.H)))
						Paint(item, transitionAlpha);
				}
				else
				{
					Paint(item, transitionAlpha);
				}
			}
		}

		private static void Paint(DrawItem item, float alpha)
		{
			var color = new Color(item.Color.R, item.Color.G, item.Color.B, item.Color.A) * alpha;
			var r = item.Rect;
			if (item.Kind == DrawKind.Box)
			{
				MyScreenSpaceSprite.Draw(Square, new Vector2(r.X, r.Y), new Vector2(r.W, r.H), color);
				return;
			}

			Vector2 at;
			MyGuiDrawAlignEnum align;
			switch (item.Align)
			{
				case TextAlign.Center:
					at = new Vector2(r.CenterX, r.CenterY);
					align = MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER;
					break;
				case TextAlign.Right:
					at = new Vector2(r.Right, r.CenterY);
					align = MyGuiDrawAlignEnum.HORISONTAL_RIGHT_AND_VERTICAL_CENTER;
					break;
				default:
					at = new Vector2(r.X, r.CenterY);
					align = MyGuiDrawAlignEnum.HORISONTAL_LEFT_AND_VERTICAL_CENTER;
					break;
			}

			MyScreenSpaceText.Draw(Font, item.Text, at, item.Scale, color, align, r.W);
		}
	}
}
