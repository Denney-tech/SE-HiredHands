namespace HiredHands.Core
{
	/// <summary>The server's per-member decision table. Pure, so the harness covers every branch.</summary>
	public static class Reconciler
	{
		public static Decision Decide(CrewRecord r, Observation o)
		{
			if (!o.FactionExists)
				return Decision.FactionGone;
			switch (r.State)
			{
				case CrewState.Deployed:
					if (o.BodyDied)
						return Decision.Died;
					if (!o.BodyAlive && r.InGroup)
						return o.LeaderInFaction ? Decision.BodyLostToStandby : Decision.SquadStandDown;
					if (!o.BodyAlive)
						return o.PostUsable && o.GridExists ? Decision.BodyLostToStandby : Decision.BodyLostToReserve;
					if (!o.InGrace && o.IdentityExists && !o.IdentityIsMember)
						return Decision.KickedByFaction;
					if (o.RecallRequested)
						return Decision.RecallBody;
					if (r.InGroup)
						return Squad(r, o);
					if (!o.PostUsable || !o.GridExists)
						return Decision.PostGone;
					return o.BedGone ? Decision.BedGone : Decision.Keep;

				case CrewState.Standby:
					if (!o.InGrace && r.IdentityId != 0 && o.IdentityExists && !o.IdentityIsMember)
						return Decision.KickedByFaction;
					if (r.InGroup && !o.LeaderInFaction)
						return Decision.SquadStandDown;
					if (r.InGroup)
					{
						if (!o.InGrace && (r.IdentityId == 0 || !o.IdentityExists))
							return Decision.CreatePlaceholder;
						return o.LeaderPresent && o.SpawnNearLeader ? Decision.Redeploy : Decision.Keep;
					}

					if (!o.PostUsable || !o.GridExists)
						return Decision.PostGone;
					if (!o.InGrace && (r.IdentityId == 0 || !o.IdentityExists))
						return Decision.CreatePlaceholder;
					if (o.BedGone)
						return Decision.BedGone;
					return o.PlayerNear ? Decision.Redeploy : Decision.Keep;

				default:
					if (!o.InGrace && r.IdentityId != 0 && o.IdentityExists && !o.IdentityIsMember)
						return Decision.KickedByFaction;
					if (!o.InGrace && (r.IdentityId == 0 || !o.IdentityExists))
						return Decision.CreatePlaceholder;
					return Decision.Keep;
			}
		}

		/// <summary>A deployed squad member: no post to check (it may keep one to go back to); it waits while its leader
		/// is gone and follows again when the leader is back (user, 2026-11-27).</summary>
		private static Decision Squad(CrewRecord r, Observation o)
		{
			if (!o.LeaderInFaction)
				return Decision.SquadStandDown;
			if (!o.LeaderPresent && !r.Waiting && SquadRules.Effective(r.Order, r.ResumeOrder, false) != SquadOrder.Hold)
				return Decision.SquadWait;
			if (o.LeaderPresent && r.Waiting)
				return Decision.SquadResume;
			return o.BedGone ? Decision.BedGone : Decision.Keep;
		}
	}
}
