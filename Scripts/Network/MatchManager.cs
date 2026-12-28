using Godot;

// What a death means for the participant: back shortly, out for good, or the match itself
// is already over and something else is showing the result.
public enum DeathOutcome { Respawning, RunOver, MatchOver }

// Owns match lifecycle: which level everyone loads and who spawns where. Sits above
// NetworkManager, which knows only about connections and nothing about a match.
public partial class MatchManager : Node
{
	public const string DeathmatchLevel = "res://Scenes/Levels/LevelDeathmatch.tscn";
	public const string MenuScene = "res://Scenes/UI/Menus/MainMenu.tscn";

	// Each needs spawn points for a full roster. The first is where a new lobby starts.
	public static readonly string[] DeathmatchArenas = { "Outpost", "CloseQuarters", "OpenSpace", "AsteroidBelt" };
	private const string DefaultBackground = Worlds.RandomBackground;

	public static MatchManager Instance { get; private set; }

	public override void _Ready()
	{
		Instance = this;
		NetworkManager.Instance.PeerJoined += OnPeerJoined;
		NetworkManager.Instance.PeerLeft += OnPeerLeft;
		NetworkManager.Instance.LeftServer += OnLeftServer;
		// Everyone comes back under a new peer id, readies up again for the new host and is put
		// back on a side by it.
		NetworkManager.Instance.SessionMoving += () =>
		{
			_ready.Clear();
			_lobbyTeams.Clear();
			EmitSignal(SignalName.LobbyChanged);
		};
	}
}
