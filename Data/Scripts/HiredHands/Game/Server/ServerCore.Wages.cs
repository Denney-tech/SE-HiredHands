using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Wages, morale, experience and promotion, the faction ledger and the memorial (Phase 15; user, 2026-12-06 and
	/// 2026-12-07). Each routine day starts with the payday, then the day's end for every crew member: morale, experience,
	/// the quitting check and a raise when earned; then the morning ledger summary on the radio.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>Silent plugin events: what a crew member ate ("cooked", "ration" or "treat") and what it bought for
		/// itself ("cost|item id|name").</summary>
		private const string MealEvent = "meal";

		private const string BoughtOwnEvent = "bought-own";

		/// <summary>Radio events of the payday and quitting.</summary>
		private const string LedgerSummaryEvent = "ledger-summary";

		private const string NoticeEvent = "giving-notice";

		private const string StayingEvent = "staying";

		private const string QuittingEvent = "quitting";

		/// <summary>The share of single banter lines that remember someone who died lately.</summary>
		private const double RememberShare = 0.3;

		/// <summary>How long a raise prompt stays open before it counts as unanswered (as the client's prompt).</summary>
		private const int RaiseAnswerTicks = (int)(DealPrompts.AnswerSeconds * 60);

		private readonly Ledger m_ledger = new Ledger();
		private readonly Memorial m_memorial = new Memorial();

		/// <summary>Today's counts per crew member, for the daily caps: drinks on a break, fights won, notable work, hunger.</summary>
		private readonly Dictionary<string, int> m_treatsToday = new Dictionary<string, int>();
		private readonly Dictionary<string, int> m_fightsToday = new Dictionary<string, int>();
		private readonly Dictionary<string, int> m_bonusToday = new Dictionary<string, int>();
		private readonly HashSet<string> m_hungryToday = new HashSet<string>();

		/// <summary>The last "bought-own" receipt taken off each crew member's balance (<see cref="Assignment.Settled"/>).</summary>
		private readonly Dictionary<string, long> m_settled = new Dictionary<string, long>();

		/// <summary>Crew asking for a raise, and the tick their prompt closes.</summary>
		private readonly Dictionary<string, int> m_raises = new Dictionary<string, int>();

		/// <summary>Days the scenario hook added to the routine clock ("newday").</summary>
		private long m_hookDays;

		private static void Bump(Dictionary<string, int> counts, string id, int by)
		{
			int n;
			counts.TryGetValue(id, out n);
			counts[id] = n + by;
		}

		private static int CountOf(Dictionary<string, int> counts, string id)
		{
			int n;
			return counts.TryGetValue(id, out n) ? n : 0;
		}

		private static long FactionBalance(IMyFaction faction)
		{
			long balance;
			return faction != null && faction.TryGetBalanceInfo(out balance) ? balance : 0;
		}

		/// <summary>The crew id a "bought-own" receipt names (its fourth field), or empty.</summary>
		private static string BoughtOwnCrewId(string detail)
		{
			var parts = (detail ?? string.Empty).Split('|');
			return parts.Length >= 4 ? parts[3] : string.Empty;
		}

		/// <summary>The routine day now (the payday's clock), plus any days the scenario hook added. When the clock is
		/// behind the saved day (a longer sun rotation), the saved day stamps are brought onto it first, so nothing is
		/// ever stamped on the new count and then shifted (<see cref="RebaseDays"/>).</summary>
		private long Today()
		{
			double dayMinutes = MyAPIGateway.Session.SessionSettings.SunRotationIntervalMinutes;
			if (dayMinutes <= 0)
				dayMinutes = DefaultDayMinutes;
			long today = Payroll.DayIndex(MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds, dayMinutes) + m_hookDays;
			if (today < m_ledger.Day)
				RebaseDays(today);
			return today;
		}

		/// <summary>The hire fee for an offer at <paramref name="price"/> (the whole price without wages).</summary>
		private int HireFee(int price)
		{
			return Payroll.HireFee(price, m_settings.Wages, m_settings.HireFeePercent);
		}

		/// <summary>Once a second: a new routine day starts the payday, and raise prompts nobody answered close.</summary>
		private void WagesTick()
		{
			long today = Today();
			if (m_ledger.Day < 0)
				m_ledger.Roll(today);
			else if (today > m_ledger.Day)
				NewDay(today);

			if (m_raises.Count == 0)
				return;
			foreach (var kv in new List<KeyValuePair<string, int>>(m_raises))
			{
				if (m_tick < kv.Value)
					continue;
				m_raises.Remove(kv.Key);
				var r = m_roster.Get(kv.Key);
				if (r != null)
				{
					r.RaiseAfterDay = today + 1;
					SendDealClosed(r, DealPrompts.RaiseKind);
				}
			}
		}

		/// <summary>The routine clock is behind the saved day (a longer sun rotation since the save, or changed in play):
		/// pay at the next boundary, not when the old count catches up, and bring day-stamped waits and deaths onto the
		/// new count. Runs from <see cref="Today"/>, before anything is stamped with the new day.</summary>
		private void RebaseDays(long today)
		{
			long old = m_ledger.Day;
			m_ledger.Rebase(today);
			m_memorial.Rebase(old - today);
			foreach (var r in m_roster.All)
				r.RaiseAfterDay = Promotion.RebaseRetry(r.RaiseAfterDay, old, today);
			Log.Info("The routine day moved back from " + old + " to " + today + " (a longer sun rotation).");
		}

		private void NewDay(long today)
		{
			m_ledger.Roll(today);
			m_treatsToday.Clear();
			m_fightsToday.Clear();
			m_bonusToday.Clear();
			m_hungryToday.Clear();
			if (!m_settings.Wages)
				return;

			var byFaction = new Dictionary<long, List<CrewRecord>>();
			foreach (var r in m_roster.All)
			{
				List<CrewRecord> list;
				if (!byFaction.TryGetValue(r.FactionId, out list))
					byFaction[r.FactionId] = list = new List<CrewRecord>();
				list.Add(r);
			}

			foreach (var kv in byFaction)
			{
				var faction = MyAPIGateway.Session.Factions.TryGetFactionById(kv.Key);
				if (faction == null)
					continue;
				var pay = Payroll.Pay(kv.Value, r => m_settings.WageOf(r.Role, r.Tier), FactionBalance(faction));
				if (pay.Paid > 0)
				{
					faction.RequestChangeBalance(-pay.Paid);
					m_ledger.Add(faction.FactionId, LedgerCategory.Wages, -pay.Paid);
				}

				long owed = 0;
				foreach (var r in kv.Value)
					owed += r.Owed;
				Log.Info("Payday for " + faction.Tag + ": paid " + pay.Paid + " SC to " + kv.Value.Count + " crew, owed " + owed + " SC.");

				foreach (var r in kv.Value)
					EndOfDay(r, faction, today);
				MorningSummary(faction);
			}
		}

		/// <summary>One crew member's day's end: morale, experience, the quitting check and, when earned, the raise.</summary>
		private void EndOfDay(CrewRecord r, IMyFaction faction, long today)
		{
			int wage = m_settings.WageOf(r.Role, r.Tier);
			r.Morale = Morale.Daily(r.Morale, Payroll.OwedDays(r.Owed, wage), r.IsAssigned, r.BedId != 0);
			if (r.IsAssigned)
				r.Experience += Promotion.PerDay;

			var step = Morale.Quitting(r.Morale, r.LowDays, r.Notice);
			r.LowDays = step.LowDays;
			r.Notice = step.Notice;
			if (step.Quits)
			{
				Quit(r, faction);
				return;
			}

			if (step.GivesNotice)
				SayOrNotify(r, NoticeEvent, r.Name + " has given notice: unhappy with the job, they'll leave tomorrow unless things improve.", true);
			else if (step.Withdrawn)
				SayOrNotify(r, StayingEvent, r.Name + " has taken back their notice.", true);

			AskForRaise(r, today);
			Publish(r);
		}

		/// <summary>Asks for the raise when experience and gear are there: a deal prompt for whoever answers for it.</summary>
		private void AskForRaise(CrewRecord r, long today)
		{
			if (m_raises.ContainsKey(r.Id) || r.Tier + 1 >= m_settings.TierCount(r.Role))
				return;
			var next = m_settings.Tier(r.Role, r.Tier + 1);
			int missing = Promotion.Missing(Promotion.NextGear(m_settings.Tier(r.Role, r.Tier), next), r.Gear).Count;
			if (!Promotion.Ready(r.Experience, m_settings.ExperienceFor(r.Role, r.Tier + 1), missing, today, r.RaiseAfterDay))
				return;
			m_raises[r.Id] = m_tick + RaiseAnswerTicks;
			string text = Promotion.AskText(next.Name, m_settings.WageOf(r.Role, r.Tier + 1), m_settings.WageOf(r.Role, r.Tier));
			SendDealPrompt(r, text, DealPrompts.RaiseKind);
			SayOrNotify(r, Promotion.AskEvent, r.Name + ": " + text + " Answer with the prompt or /hh deal yes|no.");
		}

		/// <summary>A raise prompt's answer, already checked as one who may answer for the crew member.</summary>
		private void AnswerRaise(ulong sender, CrewRecord r, bool yes)
		{
			m_raises.Remove(r.Id);
			SendDealClosed(r, DealPrompts.RaiseKind);
			if (!yes)
			{
				r.RaiseAfterDay = Today() + Promotion.RetryDays;
				r.Morale = Morale.Change(r.Morale, Morale.Refused);
				SayOrNotify(r, Promotion.RefusedEvent, r.Name + " didn't get the raise.");
				Reply(sender, r.Name + " stays " + TitleOf(r) + "; they'll ask again in " + Promotion.RetryDays + " days.");
				return;
			}

			r.Tier++;
			r.Gear = string.Empty;
			r.Morale = Morale.Change(r.Morale, Morale.Promoted);
			string title = TitleOf(r);
			SayOrNotify(r, Promotion.PromotedEvent, r.Name + " was promoted to " + title + ".");
			Reply(sender, r.Name + " is now " + title + " at " + m_settings.WageOf(r.Role, r.Tier) + " SC a day. A new suit comes with their next deployment.");
			Log.Info(r.Name + " was promoted to " + title + ".");
			Publish(r);
		}

		/// <summary>The crew member leaves: its notice ran out (as a dismissal; what it owes or is owed is forgotten).</summary>
		private void Quit(CrewRecord r, IMyFaction faction)
		{
			if (faction.Members.Count <= 1)
				return;
			SayOrNotify(r, QuittingEvent, r.Name + " has quit and left the faction.", true);
			m_raises.Remove(r.Id);
			var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			RemoveBody(body);
			FactionOps.Kick(faction, r.IdentityId);
			m_plugin.Forget(r.IdentityId);
			Forget(r);
			BroadcastPosts(faction.FactionId);
			Log.Info(r.Name + " (" + faction.Tag + ") quit.");
		}

		/// <summary>The morning summary of yesterday's ledger, from a broker, else a quartermaster, else the
		/// longest-serving deployed crew member.</summary>
		private void MorningSummary(IMyFaction faction)
		{
			string summary = m_ledger.Summary(faction.FactionId);
			if (summary == null)
				return;
			CrewRecord speaker = null;
			int rank = int.MaxValue;
			foreach (var r in m_roster.ForFaction(faction.FactionId))
			{
				if (r.State != CrewState.Deployed)
					continue;
				int k = r.Role == CrewRole.Broker ? 0 : r.Role == CrewRole.Quartermaster ? 1 : 2;
				if (k < rank || (k == rank && r.HiredAtSeconds < speaker.HiredAtSeconds))
				{
					speaker = r;
					rank = k;
				}
			}

			if (speaker == null)
			{
				NotifyFaction(faction.FactionId, "Crew ledger. " + summary);
				return;
			}

			string text = m_radioLines.Line(Speaker(speaker), LedgerSummaryEvent, summary, string.Empty, m_rng.NextDouble());
			SpeakAs(speaker, text ?? summary);
		}

		/// <summary>A crew member's line for the event when it is deployed and work reports are on, else the plain
		/// notice to the faction's online members. <paramref name="alwaysNotify"/>: the notice goes out as well, because
		/// the radio reaches only those near (notice and quitting must reach the faction's managers).</summary>
		private void SayOrNotify(CrewRecord r, string eventName, string notice, bool alwaysNotify = false)
		{
			string text = r.State == CrewState.Deployed && RadioLines.IsOn(m_settings, RadioKind.WorkReport)
				? m_radioLines.Line(Speaker(r), eventName, string.Empty, string.Empty, m_rng.NextDouble())
				: null;
			if (text != null)
				SpeakAs(r, text);
			if (text == null || alwaysNotify)
				NotifyFaction(r.FactionId, notice);
		}

		private string TitleOf(CrewRecord r)
		{
			return m_settings.Tier(r.Role, r.Tier).Name + " " + CrewRoles.DisplayName(r.Role);
		}

		/// <summary>
		/// A plugin event's part in wages: the ledger's amounts and what crew bought for themselves (both silent), and
		/// morale and experience from meals, hunger, fights and notable work. True when the event is silent.
		/// </summary>
		private bool OnWageEvent(PluginMessage e)
		{
			bool silent = e.EventName == Ledger.Event || e.EventName == MealEvent || e.EventName == BoughtOwnEvent;
			var r = m_roster.FindByIdentity(e.IdentityId);
			if (e.EventName == Ledger.Event)
			{
				// The faction comes with the amount: the crew member may be gone by now (a delivery after its death).
				LedgerCategory category;
				long amount;
				long factionId;
				if (Ledger.TryParse(e.Detail, out category, out amount, out factionId))
					m_ledger.Add(factionId != 0 ? factionId : r != null ? r.FactionId : 0, category, amount);
				return true;
			}

			// A receipt names its crew member: its identity may have changed (a recall) before the event was read.
			if (e.EventName == BoughtOwnEvent)
				r = m_roster.Get(BoughtOwnCrewId(e.Detail)) ?? r;
			if (r == null)
				return silent;

			if (!m_settings.Wages)
				return silent;
			if (e.EventName == BoughtOwnEvent)
			{
				BoughtOwn(r, e.Detail);
				return true;
			}

			if (e.EventName == MealEvent)
			{
				bool treat = e.Detail == "treat";
				if (!treat || CountOf(m_treatsToday, r.Id) < Morale.MaxTreatsPerDay)
					r.Morale = Morale.Change(r.Morale, Morale.MealDelta(treat, e.Detail == "cooked"));
				if (treat)
					Bump(m_treatsToday, r.Id, 1);
				return true;
			}

			if ((e.EventName == SurvivalRules.HungryEvent || e.EventName == SurvivalRules.StarvingEvent) && m_hungryToday.Add(r.Id))
				r.Morale = Morale.Change(r.Morale, Morale.Hungry);
			if (e.EventName == "target-down" && CountOf(m_fightsToday, r.Id) < Morale.MaxFightsPerDay)
			{
				Bump(m_fightsToday, r.Id, 1);
				r.Morale = Morale.Change(r.Morale, Morale.TargetDown);
			}

			if (Promotion.IsNotable(e.EventName))
			{
				int bonus = Promotion.Bonus(CountOf(m_bonusToday, r.Id));
				r.Experience += bonus;
				Bump(m_bonusToday, r.Id, bonus);
			}

			return false;
		}

		/// <summary>The number of the last receipt taken off the crew member's balance (<see cref="Assignment.Settled"/>).</summary>
		private long SettledOf(string crewId)
		{
			long n;
			return m_settled.TryGetValue(crewId, out n) ? n : 0;
		}

		/// <summary>"cost|item id|name|crew id|receipt": the crew member paid for something delivered to it; next-tier gear
		/// is noted, and the receipt acknowledged in its next assignment.</summary>
		private void BoughtOwn(CrewRecord r, string detail)
		{
			var parts = (detail ?? string.Empty).Split('|');
			long cost;
			if (parts.Length < 3 || !long.TryParse(parts[0], out cost) || cost < 0)
				return;
			r.Balance = Math.Max(0, r.Balance - cost);
			long receipt;
			if (parts.Length >= 5 && long.TryParse(parts[4], out receipt) && receipt > SettledOf(r.Id))
				m_settled[r.Id] = receipt;
			if (r.Tier + 1 < m_settings.TierCount(r.Role)
				&& Promotion.NextGear(m_settings.Tier(r.Role, r.Tier), m_settings.Tier(r.Role, r.Tier + 1)).Contains(parts[1]))
			{
				r.Gear = Promotion.AddTo(r.Gear, parts[1]);
			}

			SayEvent(r, BoughtOwnEvent, parts[2]);
			Publish(r);
		}

		/// <summary>A crew member was killed: the memorial, crewmates' morale, and one near it says so.</summary>
		private void Remember(CrewRecord dead, IMyFaction faction)
		{
			long today = Today();
			m_raises.Remove(dead.Id);
			m_memorial.Add(new Fallen { FactionId = dead.FactionId, Name = dead.Name, Title = TitleOf(dead), Day = today, Place = dead.GridName ?? string.Empty });
			if (!m_settings.Wages)
				return;
			CrewRecord sayer = null;
			foreach (var r in m_roster.ForFaction(dead.FactionId))
			{
				if (r.Id == dead.Id)
					continue;
				bool near = dead.InGroup ? r.GroupLeaderIdentityId == dead.GroupLeaderIdentityId : !r.InGroup && r.GridId == dead.GridId && r.GridId != 0;
				r.Morale = Morale.Change(r.Morale, near ? Morale.DeathNear : Morale.DeathFaction);
				if (near && sayer == null && r.State == CrewState.Deployed)
					sayer = r;
			}

			if (sayer != null)
				SayEvent(sayer, Memorial.LostEvent, FirstName(dead.Name));
		}

		/// <summary>A banter line remembering someone who died in the last few days, now and then; null otherwise.</summary>
		private string RememberLine(CrewRecord speaker)
		{
			if (!m_settings.Wages || m_rng.NextDouble() >= RememberShare)
				return null;
			var names = m_memorial.Mentioned(speaker.FactionId, Today());
			if (names.Count == 0)
				return null;
			return m_radioLines.Line(Speaker(speaker), Memorial.RememberEvent, FirstName(names[m_rng.Next(names.Count)]), string.Empty, m_rng.NextDouble());
		}

		/// <summary>The crew screen's ledger and memorial pages.</summary>
		private void AddWageLines(RosterView view, IMyFaction faction)
		{
			view.LedgerLines.AddRange(m_ledger.Lines(faction.FactionId));
			long today = Today();
			foreach (var f in m_memorial.Of(faction.FactionId))
				view.MemorialLines.Add(Memorial.Line(f, today));
		}

		/// <summary><c>/hh ledger</c>: today's and yesterday's sums, the wages and what is owed.</summary>
		private void SendLedger(ulong sender, IMyFaction faction)
		{
			long wages = 0;
			long owed = 0;
			foreach (var r in m_roster.ForFaction(faction.FactionId))
			{
				wages += m_settings.WageOf(r.Role, r.Tier);
				owed += r.Owed;
			}

			var page = new TextPage { Title = "Crew ledger: " + faction.Tag };
			page.Lines.AddRange(m_ledger.Lines(faction.FactionId));
			if (m_settings.Wages)
				page.Lines.Add("Wages: " + Ledger.Credits(wages).TrimStart('+') + " SC a day; owed " + Ledger.Credits(owed).TrimStart('+') + " SC.");
			else
				page.Lines.Add("Wages are off in this world (Settings.xml Wages).");

			// A page the client shows as the crew screen's Ledger button does; the log keeps it for a sender without a client.
			if (sender == 0)
				Log.Info("Reply: Crew ledger for " + faction.Tag + ": " + string.Join(" | ", page.Lines));
			else
				Net.SendToClient(sender, MessageCodec.EncodePage(page));
		}
	}
}
