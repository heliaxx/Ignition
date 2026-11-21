using System.Globalization;
using Godot;

public partial class LevelSkirmish : BaseLevel
{
	[Export] public int SpawnCount = 8;

	// Seconds between portals, so the ships do not all arrive in the same frame.
	private const float PortalStagger = 0.15f;
	private const float EndScreenDelay = 2.5f;

	private PackedScene _enemyShip = GD.Load<PackedScene>("res://Scenes/Ships/BengalFighter.tscn");
	private PackedScene _portalScene = GD.Load<PackedScene>("res://Scenes/World/Portal.tscn");

	private int _killsRemaining;
	private Label _killLabel;
	private Label _timeLabel;
	private Label _bestTimeLabel;
	private double _bestTime;
	private ColorRect _endScreen;
	private Label _resultLabel;
	private Button _freeRoamButton;
	private Button _restartButton;
	private bool _over;

	private double _elapsed;
	private AudioStreamPlayer _clickSound;

	public override void _Ready()
	{
		base._Ready();

		_killLabel = GetNodeOrNull<Label>("ScoreHUD/KillLabel");
		_timeLabel = GetNodeOrNull<Label>("ScoreHUD/TimeLabel");
		_bestTimeLabel = GetNodeOrNull<Label>("ScoreHUD/BestTimeLabel");
		_killsRemaining = SpawnCount;
		_bestTime = ConfigFileHandler.Instance.LoadSkirmishBestTime();
		UpdateKillHUD();
		UpdateTimeHUD();
		UpdateBestTimeHUD();

		// Setup click sound
		_clickSound = new AudioStreamPlayer();
		_clickSound.Bus = "SFX";
		AddChild(_clickSound);
		_clickSound.Stream = (AudioStream)GD.Load("res://Imports/Sounds/click_sound_menu2.mp3");

		// Setup end screen buttons
		_endScreen = GetNode<ColorRect>("EndScreenLayer/EndScreen");
		var mainMenuButton = _endScreen.GetNode<Button>("VBoxContainer/MainMenuButton");
		var freeRoamButton = _endScreen.GetNode<Button>("VBoxContainer/FreeRoamButton");
		_resultLabel = _endScreen.GetNode<Label>("VBoxContainer/CompletionLabel");
		_freeRoamButton = freeRoamButton;
		_restartButton = _endScreen.GetNode<Button>("VBoxContainer/RestartButton");
		_restartButton.Pressed += () =>
		{
			_clickSound.Play();
			GetTree().Paused = false;
			GetTree().ReloadCurrentScene();
		};
		_restartButton.MouseEntered += () => _clickSound.Play();

		mainMenuButton.Pressed += () => { _clickSound.Play(); GetTree().ChangeSceneToFile("res://Scenes/UI/Menus/MainMenu.tscn"); };
		mainMenuButton.MouseEntered += () => _clickSound.Play();

		freeRoamButton.Pressed += () => 
		{ 
			_clickSound.Play();
			_endScreen.Visible = false;
			GetTree().Paused = false;
			Input.MouseMode = Input.MouseModeEnum.Captured;
		};
		freeRoamButton.MouseEntered += () => _clickSound.Play();

		SpawnEnemies();
	}

	private void SpawnEnemies()
	{
		var spawnArea = GetNodeOrNull<Area3D>("SpawnArea");
		var spawnShape = GetNodeOrNull<CollisionShape3D>("SpawnArea/CollisionShape3D");
		CylinderShape3D cylinder = null;
		if (spawnShape != null) cylinder = spawnShape.Shape as CylinderShape3D;
		float radius = cylinder?.Radius ?? 600f;
		float halfHeight = (cylinder?.Height ?? 0f) / 2f;

		for (int i = 0; i < SpawnCount; i++)
		{
			float angle = Mathf.Tau / SpawnCount * i;
			float y = (float)GD.RandRange(-halfHeight, halfHeight);
			Vector3 localPos = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
			Vector3 pos = spawnArea.GlobalTransform * localPos;
			GetTree().CreateTimer(i * PortalStagger).Timeout += () => SpawnViaPortal(pos);
		}
	}

	private void SpawnViaPortal(Vector3 pos)
	{
		if (!IsInstanceValid(this)) return;

		var portal = _portalScene.Instantiate<Portal>();
		NavigationRegion.AddChild(portal);
		portal.GlobalPosition = pos;
		if (Player != null)
		{
			Vector3 toPlayer = (Player.GlobalPosition - pos).Normalized();
			Vector3 up = Mathf.Abs(toPlayer.Dot(Vector3.Up)) < 0.99f ? Vector3.Up : Vector3.Forward;
			portal.LookAt(Player.GlobalPosition, up);
		}

		portal.OpenThenClose(() =>
		{
			var enemy = _enemyShip.Instantiate<Fighter>();
			// Placed before it enters the tree: a body moved after joining the physics world pays
			// for it with a very slow first collision query.
			enemy.Position = NavigationRegion.ToLocal(pos);
			NavigationRegion.AddChild(enemy);
			enemy.Died += () =>
			{
				OnEnemyKilled();
				enemy.QueueFree();
			};

			var returnToCenter = enemy.GetNodeOrNull<ReturnToCenter>("StateMachine/ReturnToCenter");
			if (returnToCenter != null)
				returnToCenter.CenterPoint = pos;
		});
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		if (_killsRemaining > 0)
		{
			_elapsed += delta;
			UpdateTimeHUD();
		}

		// Out of ammo with targets left is a lost mission, once nothing already fired can still hit.
		if (!_over && _killsRemaining > 0 && PlayerShip != null && PlayerShip.OutOfAmmo && !IsMissileStillFlying())
			EndMission();
	}

	private bool IsMissileStillFlying()
	{
		foreach (Node child in GetChildren())
		{
			if (child is FlightModelMissile missile && !missile.IsSpent) return true;
		}
		return false;
	}

	private void OnEnemyKilled()
	{
		_killsRemaining--;
		UpdateKillHUD();

		if (_killsRemaining <= 0)
			EndMission();
	}

	// The outcome is read only when the screen comes up, so a bullet still in the air when the
	// ammo ran out can yet win the mission.
	private void EndMission()
	{
		if (_over) return;
		_over = true;
		GetTree().CreateTimer(EndScreenDelay).Timeout += ShowEndScreen;
	}

	private string ClearedText()
	{
		double best = ConfigFileHandler.Instance.LoadSkirmishBestTime();
		bool record = best <= 0 || _elapsed < best;
		if (record)
		{
			ConfigFileHandler.Instance.SaveSkirmishBestTime(_elapsed);
			_bestTime = _elapsed;
			UpdateBestTimeHUD();
		}

		return $"LEVEL COMPLETE!\nTIME {FormatTime(_elapsed)}\n"
			+ (record ? "NEW TOP SCORE" : $"TOP SCORE {FormatTime(best)}");
	}

	public static string FormatTime(double seconds) =>
		$"{(int)(seconds / 60)}:{(seconds % 60).ToString("00.0", CultureInfo.InvariantCulture)}";

	private void UpdateKillHUD()
	{
		if (_killLabel != null)
			_killLabel.Text = $"Remaining Targets: {_killsRemaining}";
	}

	private void UpdateTimeHUD()
	{
		if (_timeLabel != null)
			_timeLabel.Text = $"Current time: {FormatTime(_elapsed)}";
	}

	private void UpdateBestTimeHUD()
	{
		if (_bestTimeLabel != null)
			_bestTimeLabel.Text = $"Best time: {(_bestTime > 0 ? FormatTime(_bestTime) : "--")}";
	}

	private void ShowEndScreen()
	{
		bool won = _killsRemaining <= 0;
		_resultLabel.Text = won ? ClearedText() : "MISSION FAILED\nOUT OF AMMO";
		_freeRoamButton.Visible = won;
		_restartButton.Visible = !won;

		GetTree().Paused = true;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		_endScreen.Visible = true;
	}
}
