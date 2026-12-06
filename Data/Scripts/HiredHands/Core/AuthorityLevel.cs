namespace HiredHands.Core
{
	/// <summary>How far a broker may go in a category: nothing, propose and wait for the leader's yes, or act alone
	/// within the cap.</summary>
	public enum AuthorityLevel
	{
		Off = 0,
		Ask = 1,
		Auto = 2,
	}
}
