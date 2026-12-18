using System.Collections.Generic;
using Godot;

// Kills, and players joining or leaving, on a cockpit monitor during a match. Nothing here is
// networked: every machine already hears about each kill, and the roster the host sends to
// everyone shows who joined or left.
public partial class EventLog : FadingLines
{
	// While the session moves to a new host, everyone reconnects under a new peer id. The
	// roster settles within this, and the churn is not reported as people leaving and joining.
	private const double MoveSettleSeconds = 10.0;
	private static readonly Color Grey = new(0.7f, 0.7f, 0.7f);

	// Who was here at the last roster change, by peer id.
	private readonly Dictionary<int, string> _known = new();
	private double _quietUntil;

	private PlayerShip LocalShip => (GetTree().CurrentScene as BaseLevel)?.LocalShip;

	public override void _Ready()
	{
		RememberRoster();
		NetworkManager.Instance.PeerJoined += OnRosterChanged;
		NetworkManager.Instance.PeerLeft += OnRosterChanged;
		NetworkManager.Instance.SessionMoving += OnSessionMoving;
		// The roster settles after a host change, so the join/leave messages are suppressed until then.
		Callable.From(Start).CallDeferred();
	}

	// Online matches only: the roster is not relevant in the lobby or in a single-player level.
	private void Start()
	{
		Visible = GetTree().CurrentScene is LevelDeathmatch;
		if (Visible) EventBus.Killed += OnKilled;
	}

	// NetworkManager and EventBus outlive the level.
	public override void _ExitTree()
	{
		NetworkManager.Instance.PeerJoined -= OnRosterChanged;
		NetworkManager.Instance.PeerLeft -= OnRosterChanged;
		NetworkManager.Instance.SessionMoving -= OnSessionMoving;
		EventBus.Killed -= OnKilled;
	}

	private void OnKilled(int victim, int killer)
	{
		string victimName = Participants.NameOf(victim);
		bool hasKiller = killer != Participants.None && killer != victim;
		string text;
		if (hasKiller)
			text = $"{Participants.NameOf(killer)} destroyed {victimName}";
		else
			text = $"{victimName} was destroyed";

		Add(text, KillColor(victim, killer, hasKiller));
	}

	// Red for the pilot's own death, gold for their kills.
	private Color KillColor(int victim, int killer, bool hasKiller)
	{
		int self = Participants.IdOf(LocalShip);
		if (self != Participants.None)
		{
			if (victim == self) return GimbalTarget.EnemyColor;
			if (killer == self) return HudColors.Gold;
		}

		if (!hasKiller) return Grey;
		return Colors.White;
	}

	private void OnSessionMoving()
	{
		_quietUntil = Time.GetTicksMsec() / 1000.0 + MoveSettleSeconds;
	}

	private void OnRosterChanged(int peerId)
	{
		if (Time.GetTicksMsec() / 1000.0 < _quietUntil)
		{
			RememberRoster();
			return;
		}

		NetworkManager net = NetworkManager.Instance;
		foreach (int id in net.Peers)
		{
			string name = net.NameOf(id);
			if (name == NetworkManager.PendingName) continue;

			if (!_known.ContainsKey(id))
				Add($"{name} joined", Grey);
			_known[id] = name;
		}

		var gone = new List<int>();
		foreach (int id in _known.Keys)
		{
			if (!IsPeer(id)) gone.Add(id);
		}
		foreach (int id in gone)
		{
			Add($"{_known[id]} left", Grey);
			_known.Remove(id);
		}
	}

	private void RememberRoster()
	{
		_known.Clear();
		foreach (int id in NetworkManager.Instance.Peers)
		{
			string name = NetworkManager.Instance.NameOf(id);
			if (name != NetworkManager.PendingName)
				_known[id] = name;
		}
	}

	private static bool IsPeer(int id)
	{
		foreach (int peerId in NetworkManager.Instance.Peers)
		{
			if (peerId == id) return true;
		}
		return false;
	}
}
