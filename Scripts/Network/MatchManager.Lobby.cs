using System.Collections.Generic;
using System.Linq;
using Godot;

// Before a match: who is ready, which side they are on, and the limits the host set.
public partial class MatchManager
{
	// Lobby state, owned by the server and mirrored to everyone: who has readied up and what
	// the host set the limits to.
	private readonly HashSet<int> _ready = new();

	public int KillLimit { get; private set; } = DefaultKillLimit;
	public int TimeLimitMinutes { get; private set; } = DefaultTimeLimitMinutes;
	public MatchMode Mode { get; private set; } = MatchMode.Deathmatch;
	public string ArenaId { get; private set; } = DeathmatchArenas[0];
	public string BackgroundId { get; private set; } = DefaultBackground;

	// What the host starts from; the lobby offers a few values around them.
	private const int DefaultKillLimit = 15;
	private const int DefaultTimeLimitMinutes = 10;

	// Lobby sides, mirrored like readiness. The server puts each arrival on the smaller side, the
	// host can move anyone to the other side and every client can move themselves.
	private readonly Dictionary<int, int> _lobbyTeams = new();

	public int LobbyTeamOf(int peerId)
	{
		if (_lobbyTeams.TryGetValue(peerId, out int team)) return team;
		return Teams.None;
	}

	[Signal] public delegate void LobbyChangedEventHandler();

	public bool IsReady(int peerId) => _ready.Contains(peerId);

	// Advertised to the lobby browser, which cannot join a match already running.
	public bool InMatch => GetTree().CurrentScene is LevelDeathmatch;

	// Two ships make a match, and the host waits until the others say they are ready. 
	// TDM needs somebody on each side.
	public bool CanStart
	{
		get
		{
			if (!NetworkManager.Instance.IsActive) return true;
			if (NetworkManager.Instance.Peers.Count < 2) return false;

			foreach (int peerId in NetworkManager.Instance.Peers)
			{
				if (peerId != NetworkManager.ServerPeerId && !_ready.Contains(peerId)) return false;
			}
			return Mode != MatchMode.TeamDeathmatch || BothSidesManned;
		}
	}

	public bool BothSidesManned
	{
		get
		{
			foreach (int team in Teams.Both)
			{
				if (!LobbySideHasPlayer(team)) return false;
			}
			return true;
		}
	}

	private bool LobbySideHasPlayer(int team)
	{
		foreach (int peerId in NetworkManager.Instance.Peers)
		{
			if (LobbyTeamOf(peerId) == team) return true;
		}
		return false;
	}

	// Client -> server. The server stamps the sender, so nobody readies up for somebody else.
	public void SetLocalReady(bool ready)
	{
		if (!NetworkManager.Instance.IsConnected) return;

		if (NetworkManager.Instance.IsServer)
			ApplyReady(NetworkManager.Instance.LocalPeerId, ready);
		else
			RpcId(NetworkManager.ServerPeerId, MethodName.RequestReady, ready);
	}

	// Host only; on anyone else the server simply never hears about it.
	public void SetLimits(int kills, int minutes)
	{
		if (!NetworkManager.Instance.IsServer) return;

		KillLimit = kills;
		TimeLimitMinutes = minutes;
		BroadcastLobby();
	}

	// Host only, like the limits.
	public void SetMode(MatchMode mode)
	{
		if (!NetworkManager.Instance.IsServer) return;

		Mode = mode;
		BroadcastLobby();
	}

	// Host only, like the limits.
	public void SetWorld(string arenaId, string backgroundId)
	{
		if (!NetworkManager.Instance.IsServer) return;

		ArenaId = arenaId;
		BackgroundId = backgroundId;
		BroadcastLobby();
	}

	// Host only: each player goes to the side they are not on, so picks from both sides swap.
	public void SwitchTeams(IEnumerable<int> peerIds)
	{
		if (!NetworkManager.Instance.IsServer) return;

		foreach (int peerId in peerIds)
			if (_lobbyTeams.TryGetValue(peerId, out int team))
				_lobbyTeams[peerId] = Teams.Other(team);
		BroadcastLobby();
	}

	// Client -> server, like readiness: the server stamps the sender, so a player can only move
	// themselves.
	public void SwitchLocalTeam()
	{
		if (!NetworkManager.Instance.IsConnected) return;

		if (NetworkManager.Instance.IsServer)
			SwitchTeams(new[] { NetworkManager.Instance.LocalPeerId });
		else
			RpcId(NetworkManager.ServerPeerId, MethodName.RequestTeamSwitch);
	}

	// Sides are fixed once the match starts, and only mean anything in a team match.
	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RequestTeamSwitch()
	{
		if (InMatch || Mode != MatchMode.TeamDeathmatch) return;
		SwitchTeams(new[] { Multiplayer.GetRemoteSenderId() });
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RequestReady(bool ready) => ApplyReady(Multiplayer.GetRemoteSenderId(), ready);

	private void ApplyReady(int peerId, bool ready)
	{
		if (ready) _ready.Add(peerId);
		else _ready.Remove(peerId);
		BroadcastLobby();
	}

	private void BroadcastLobby()
	{
		if (!NetworkManager.Instance.IsActive)
		{
			EmitSignal(SignalName.LobbyChanged);
			return;
		}

		AssignTeams();
		int[] teamPeers = _lobbyTeams.Keys.ToArray();
		int[] teamSides = new int[teamPeers.Length];
		for (int i = 0; i < teamPeers.Length; i++)
			teamSides[i] = _lobbyTeams[teamPeers[i]];

		Rpc(MethodName.SyncLobby, _ready.ToArray(), KillLimit, TimeLimitMinutes, (int)Mode, ArenaId, BackgroundId,
			teamPeers, teamSides);
	}

	// Server: whoever left gives up their side, and whoever has none joins the smaller one.
	private void AssignTeams()
	{
		// A copy of the keys, because the loop removes from the dictionary.
		foreach (int peerId in _lobbyTeams.Keys.ToList())
		{
			if (!NetworkManager.Instance.Peers.Contains(peerId))
				_lobbyTeams.Remove(peerId);
		}

		foreach (int peerId in NetworkManager.Instance.Peers.OrderBy(id => id))
		{
			if (_lobbyTeams.ContainsKey(peerId)) continue;
			int ones = _lobbyTeams.Values.Count(team => team == Teams.One);
			_lobbyTeams[peerId] = ones <= _lobbyTeams.Count - ones ? Teams.One : Teams.Two;
		}
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void SyncLobby(int[] ready, int killLimit, int timeLimitMinutes, int mode, string arenaId,
		string backgroundId, int[] teamPeers, int[] teamSides)
	{
		_ready.Clear();
		foreach (int peerId in ready) _ready.Add(peerId);
		KillLimit = killLimit;
		TimeLimitMinutes = timeLimitMinutes;
		Mode = (MatchMode)mode;
		ArenaId = arenaId;
		BackgroundId = backgroundId;
		_lobbyTeams.Clear();
		for (int i = 0; i < teamPeers.Length; i++) _lobbyTeams[teamPeers[i]] = teamSides[i];
		EmitSignal(SignalName.LobbyChanged);
	}

	// A new arrival knows nothing about the lobby until the server tells it.
	private void OnPeerJoined(int peerId)
	{
		if (NetworkManager.Instance.IsServer) BroadcastLobby();
	}
}
