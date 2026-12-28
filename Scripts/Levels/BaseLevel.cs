using Godot;

public partial class BaseLevel : Node3D
{
	protected Node3D Player;
	protected PlayerShip PlayerShip;
	public PlayerShip LocalShip => PlayerShip;
	protected MusicManager MusicManager;

	[Export] public float OriginShiftThreshold = 5000f;

	// Shifting rebases the world on the local player, so two machines would disagree about
	// every world coordinate. Networked levels keep a fixed origin and stay bounded instead.
	[Export] public bool ShiftOrigin = true;

	private float _originShiftThresholdSq;

	// Off where there is no reason to steer back to center
	[Export] public bool ShowMapCenterMarker = true;

	// Where the level's own origin is now. Origin shifts move it along with the rest of the world.
	public Vector3 MapCenter { get; private set; } = Vector3.Zero;

	protected Arena Arena { get; private set; }

	// A sphere around MapCenter that ships must stay within; 0 leaves the level unbounded.
	public float BoundsRadius { get; private set; }

	// Only matches keep ships inside the arena; the PVE modes do not use bounds.
	protected virtual bool UsesArenaBounds => false;

	public bool IsOutOfBounds(Vector3 point) =>
		BoundsRadius > 0f && point.DistanceSquaredTo(MapCenter) > BoundsRadius * BoundsRadius;

	// Id for the ship this machine flies. None lets Participants assign from its local
	// counter, which is right offline; a networked level overrides it with the peer id so
	// both machines name the same ship the same way.
	protected virtual int LocalParticipantId => Participants.None;

	// Null offline, where the node name will do.
	protected virtual string LocalParticipantName => null;

	private static readonly (string Path, float Scale)[] PrewarmScenes =
	{
		("res://Scenes/Weapons/Bullet.tscn", 1f),
		("res://Scenes/Weapons/FlightModelMissile.tscn", 1f),
		("res://Scenes/Effects/BigExplosionSpace.tscn", 1f),
		("res://Scenes/Weapons/LaserWeapon.tscn", 1f),
		("res://Scenes/Ships/Bengal.tscn", 0.01f),
	};

	// Before _Ready: the asteroid field builds its first chunks around the player in its own
	// _Ready, which runs before the level's, so the player must already be at the start.
	public override void _EnterTree()
	{
		if (Worlds.ChosenArena != null) SwapIn("Arena", Worlds.ArenaScene(Worlds.ChosenArena));
		if (Worlds.ChosenBackground != null) SwapIn("Background", Worlds.BackgroundScene(Worlds.ChosenBackground));
		Arena = GetNode<Arena>("Arena");
		BoundsRadius = UsesArenaBounds ? Arena.BoundsRadius : 0f;
		var start = Arena.GetNode<Node3D>("PlayerStart");
		GetNode<Node3D>("Player").Transform = Arena.Transform * start.Transform;
	}

	// Replaces the child saved in the level's scene with the chosen scene, in the same place among
	// the children. Godot lets _EnterTree add children: they still get _Ready with the rest.
	private void SwapIn(string childName, string scenePath)
	{
		Node saved = GetNode(childName);
		if (saved.SceneFilePath == scenePath) return;

		Node chosen = GD.Load<PackedScene>(scenePath).Instantiate();
		chosen.Name = childName;
		int index = saved.GetIndex();
		RemoveChild(saved);
		saved.QueueFree();
		AddChild(chosen);
		MoveChild(chosen, index);
	}

	public override void _Ready()
	{
		EventBus.ClearAll();
		Participants.Reset();
		MatchStats.Reset();
		Player = GetNode<Node3D>("Player");
		PlayerShip = Player as PlayerShip;
		// Ships register themselves in _Ready, but children run before the level does,
		// so the player would have been wiped by the reset above. Registering the id first
		// means the MatchStats call below finds it rather than assigning a local one.
		Participants.Register(PlayerShip, LocalParticipantId, LocalParticipantName);
		MatchStats.Register(PlayerShip);
		FollowPilotHud();
		MusicManager = GetNode<MusicManager>("/root/MusicManager");
		MusicManager.StopMusic();
		SyncDirectionalLight();
		_originShiftThresholdSq = OriginShiftThreshold * OriginShiftThreshold;
		PrewarmEffectShaders();
	}

	// A level's own score HUD shows and hides with the pilot's HUD, which is cockpit view only.
	private void FollowPilotHud()
	{
		var scoreHud = GetNodeOrNull<CanvasLayer>("ScoreHUD");
		if (scoreHud == null || PlayerShip == null) return;

		scoreHud.Visible = PlayerShip.IsHudVisible;
		PlayerShip.HudVisibilityChanged += visible => scoreHud.Visible = visible;
	}

	private void PrewarmEffectShaders()
	{
		var cam = GetViewport()?.GetCamera3D();
		Vector3 basePos = cam != null
			? cam.GlobalPosition - cam.GlobalTransform.Basis.Z * 20f
			: Player.GlobalPosition;

		foreach ((string path, float scale) in PrewarmScenes)
		{
			var scene = GD.Load<PackedScene>(path);
			if (scene == null) continue;

			var inst = scene.Instantiate();
			AddChild(inst);
			if (inst is Node3D n3d)
			{
				n3d.GlobalPosition = basePos;
				n3d.Scale = Vector3.One * scale;
			}
			FreezeSubtree(inst);
			ForceParticlesOn(inst);
			_prewarmInstances.Add(inst);
		}
	}

	private readonly System.Collections.Generic.List<Node> _prewarmInstances = new();
	private int _prewarmFramesLeft = 2;

	private void TickPrewarmCleanup()
	{
		if (_prewarmInstances.Count == 0) return;

		if (--_prewarmFramesLeft > 0) return;

		foreach (Node inst in _prewarmInstances)
			if (GodotObject.IsInstanceValid(inst))
				inst.QueueFree();
		_prewarmInstances.Clear();
	}

	private static void FreezeSubtree(Node node)
	{
		node.ProcessMode = Node.ProcessModeEnum.Disabled;
		foreach (Node child in node.GetChildren())
			FreezeSubtree(child);
	}

	private static void ForceParticlesOn(Node node)
	{
		if (node is GpuParticles3D p)
		{
			p.ProcessMode = Node.ProcessModeEnum.Inherit;
			p.Emitting = true;
		}
		if (node is Node3D vis)
			vis.Visible = true;
		foreach (Node child in node.GetChildren())
			ForceParticlesOn(child);
	}

	public override void _Process(double delta)
	{
		TickPrewarmCleanup();

		if (ShiftOrigin && Player != null && Player.GlobalPosition.LengthSquared() > _originShiftThresholdSq)
			ShiftWorldOrigin();
	}

	private void ShiftWorldOrigin()
	{
		Vector3 offset = Player.GlobalPosition;

		foreach (Node child in GetChildren())
		{
			if (child is Node3D node && child != Player)
				node.GlobalPosition -= offset;
		}

		Player.GlobalPosition = Vector3.Zero;
		MapCenter -= offset;
	}

	protected void SyncDirectionalLight()
	{
		var worldEnv = GetNode<WorldEnvironment>("Background/WorldEnvironment");
		Godot.Environment environment = worldEnv.Environment;
		if (environment == null) return;
		environment.VolumetricFogLength = Arena.VolumetricFogLength;
		Worlds.AimSunlight(GetNode("Background"));
	}

	protected void WirePlayerDeath(System.Action onDied)
	{
		if (PlayerShip != null)
		{
			var health = PlayerShip.GetNode<HullComponent>("HullComponent");
			health.Died += () => onDied();
		}
	}
}
