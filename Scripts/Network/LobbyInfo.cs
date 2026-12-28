using System;
using System.Collections.Generic;
using System.Linq;

// What a lobby tells the people browsing for it: who hosts it, who is in, what the match will
// be and whether it is already running. The host keeps it current as plain strings in the
// Steam lobby data or the EOS lobby attributes, so it can be read before joining.
// An invite-only EOS lobby is still searchable, so it carries its join code instead and the
// browser leaves out every lobby that has one.
public record LobbyInfo(string Host, IReadOnlyList<LobbyInfo.Member> Members, int KillLimit,
	int TimeLimitMinutes, bool InMatch, string Code, MatchMode Mode, string Arena, string Background)
{
	public enum MemberState { Host, Ready, Waiting }

	// PeerId is only known inside the session; read from lobby data it is 0.
	public record Member(string Name, MemberState State, int PeerId = 0, int Team = Teams.None);
	private const string HostKey = "HOST";
	private const string PlayersKey = "PLAYERS";
	private const string KillsKey = "KILLS";
	private const string MinutesKey = "MINUTES";
	private const string StateKey = "STATE";
	private const string ModeKey = "MODE";
	private const string ArenaKey = "ARENA";
	private const string BackgroundKey = "BACKGROUND";
	private const string MatchState = "match";
	public const string CodeKey = "CODE";

	public bool InviteOnly => Code.Length > 0;

	// The lobby this machine is in, as the session currently knows it.
	public static LobbyInfo Current()
	{
		NetworkManager net = NetworkManager.Instance;
		MatchManager match = MatchManager.Instance;
		var members = new List<Member>();
		foreach (int peerId in net.Peers.OrderBy(id => id))
		{
			members.Add(new Member(net.NameOf(peerId), MemberStateOf(peerId), peerId, match.LobbyTeamOf(peerId)));
		}

		string code = EosManager.Instance.InLobby ? EosManager.Instance.LobbyCode : "";
		return new LobbyInfo(net.NameOf(NetworkManager.ServerPeerId), members, match.KillLimit, match.TimeLimitMinutes,
			match.InMatch, code, match.Mode, match.ArenaId, match.BackgroundId);
	}

	private static MemberState MemberStateOf(int peerId)
	{
		if (peerId == NetworkManager.ServerPeerId) return MemberState.Host;
		if (MatchManager.Instance.IsReady(peerId)) return MemberState.Ready;
		return MemberState.Waiting;
	}

	public Dictionary<string, string> ToData() => new()
	{
		[HostKey] = Clean(Host),
		[PlayersKey] = string.Join("\n", Members.Select(m => $"{Clean(m.Name)}\t{(int)m.State}\t{m.Team}")),
		[KillsKey] = KillLimit.ToString(),
		[MinutesKey] = TimeLimitMinutes.ToString(),
		[StateKey] = InMatch ? MatchState : "lobby",
		[ModeKey] = ((int)Mode).ToString(),
		[ArenaKey] = Arena,
		[BackgroundKey] = Background,
		[CodeKey] = Code,
	};

	// Anything missing or unreadable comes out empty or zero instead of failing: the lobby may
	// have been opened by an older build. Null for a lobby nobody has published into: its owner
	// is not hosting, and joining it would wait on an answer that never comes.
	public static LobbyInfo FromData(Func<string, string> read)
	{
		string host = read(HostKey);
		if (string.IsNullOrEmpty(host)) return null;

		var members = new List<Member>();
		foreach (string line in (read(PlayersKey) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = line.Split('\t');
			MemberState state = parts.Length > 1 && int.TryParse(parts[1], out int s) && Enum.IsDefined(typeof(MemberState), s)
				? (MemberState)s
				: MemberState.Waiting;
			int team = parts.Length > 2 && int.TryParse(parts[2], out int t) ? t : Teams.None;
			members.Add(new Member(parts[0], state, Team: team));
		}

		return new LobbyInfo(host, members,
			int.TryParse(read(KillsKey), out int kills) ? kills : 0,
			int.TryParse(read(MinutesKey), out int minutes) ? minutes : 0,
			read(StateKey) == MatchState,
			read(CodeKey) ?? "",
			int.TryParse(read(ModeKey), out int mode) && Enum.IsDefined(typeof(MatchMode), mode)
				? (MatchMode)mode
				: MatchMode.Deathmatch,
			read(ArenaKey) ?? "",
			read(BackgroundKey) ?? "");
	}

	// Tabs and line breaks separate the members and their states.
	private static string Clean(string name) => name.Replace('\t', ' ').Replace('\n', ' ');
}
