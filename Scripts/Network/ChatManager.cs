using System;
using System.Collections.Generic;
using Godot;

// Text chat for the lobby and the match. A client asks the host to post a message; the host
// checks it, adds the sender's name and team from its own records, and passes it on to everyone
// who should see it. Each machine keeps the recent messages of the current lobby or match, for a
// chat opened partway through it.
public partial class ChatManager : Node
{
	public const int MaxLength = 120;
	private const int HistoryLength = 50;

	// Spam guard: a sender gets this many messages within the window; the rest are dropped.
	private const int BurstMessages = 5;
	private const double BurstWindowSeconds = 5.0;

	public record Message(string Sender, int Team, string Text, bool TeamOnly);

	public static ChatManager Instance { get; private set; }

	// Raised on every machine that receives a message, after it is added to History.
	public event Action<Message> MessageReceived;

	private readonly List<Message> _history = new();
	public IReadOnlyList<Message> History => _history;

	// Host only: when each sender's recent messages arrived, oldest first.
	private readonly Dictionary<int, Queue<double>> _recentSends = new();

	public override void _Ready()
	{
		Instance = this;
		// A host change reconnects without closing the session, so the history survives it.
		NetworkManager.Instance.SessionClosed += OnSessionClosed;
	}

	// The team channel only exists in a team match, for a player who is on a side.
	public bool HasTeamChannel => TeamOf(NetworkManager.Instance.LocalPeerId) != Teams.None;

	public void Send(string text, bool teamOnly)
	{
		if (!NetworkManager.Instance.IsConnected) return;

		text = PlainText.OneLine(text, MaxLength);
		if (text.Length == 0) return;

		if (Multiplayer.IsServer())
			Post(NetworkManager.ServerPeerId, text, teamOnly);
		else
			RpcId(NetworkManager.ServerPeerId, MethodName.RequestMessage, text, teamOnly);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RequestMessage(string text, bool teamOnly)
	{
		if (!Multiplayer.IsServer()) return;

		// Cleaned again: a modified client could send anything.
		Post(Multiplayer.GetRemoteSenderId(), PlainText.OneLine(text, MaxLength), teamOnly);
	}

	// Host only.
	private void Post(int senderId, string text, bool teamOnly)
	{
		if (text.Length == 0 || !AcceptMessage(senderId)) return;

		string sender = NetworkManager.Instance.NameOf(senderId);
		int team = TeamOf(senderId);
		if (team == Teams.None) teamOnly = false;

		if (!teamOnly)
		{
			Rpc(MethodName.SyncMessage, sender, team, text, false);
			return;
		}

		foreach (int peerId in NetworkManager.Instance.Peers)
		{
			if (TeamOf(peerId) != team) continue;

			if (peerId == NetworkManager.Instance.LocalPeerId)
				SyncMessage(sender, team, text, true);
			else
				RpcId(peerId, MethodName.SyncMessage, sender, team, text, true);
		}
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void SyncMessage(string sender, int team, string text, bool teamOnly)
	{
		var message = new Message(sender, team, text, teamOnly);
		_history.Add(message);
		if (_history.Count > HistoryLength)
			_history.RemoveAt(0);

		MessageReceived?.Invoke(message);
	}

	// Lobby sides before the match, match sides during it; nobody has a side in a free-for-all.
	private static int TeamOf(int peerId)
	{
		MatchManager match = MatchManager.Instance;
		if (!match.IsTeamMatch) return Teams.None;
		if (match.InMatch) return match.TeamOf(peerId);
		return match.LobbyTeamOf(peerId);
	}

	// True if the sender has not sent too many messages in the last few seconds. Host only.
	private bool AcceptMessage(int senderId)
	{
		if (!_recentSends.TryGetValue(senderId, out Queue<double> sends))
		{
			sends = new Queue<double>();
			_recentSends[senderId] = sends;
		}

		double now = Time.GetTicksMsec() / 1000.0;
		while (sends.Count > 0 && now - sends.Peek() > BurstWindowSeconds)
			sends.Dequeue();

		if (sends.Count >= BurstMessages) return false;

		sends.Enqueue(now);
		return true;
	}

	// The lobby and each match have separate histories, so the chat is cleared when the session ends.
	public void ClearHistory()
	{
		_history.Clear();
	}

	private void OnSessionClosed()
	{
		ClearHistory();
		_recentSends.Clear();
	}
}
