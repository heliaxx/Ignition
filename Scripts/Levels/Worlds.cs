using Godot;

// Any level is composed of playable arena and a background.
// Arena is the space the player/s fly in, and the background is purely visual and unreachable.
// An id is the scene's file name, and is what a match start sends over the network.
public static class Worlds
{
	public record Entry(string Id, string Name);

	public static readonly Entry[] Arenas =
	{
		new("DenseAsteroids", "DENSE ASTEROIDS"),
		new("Asteroids", "ASTEROIDS"),
		new("HomeBase", "HOME BASE"),
		new("Outpost", "OUTPOST"),
		new("CloseQuarters", "CLOSE QUARTERS"),
		new("OpenSpace", "OPEN SPACE"),
		new("AsteroidBelt", "ASTEROID BELT"),
	};

	// Not a scene: whatever starts a level swaps it for a real one with ResolveBackground.
	public const string RandomBackground = "Random";

	public static readonly Entry[] Backgrounds =
	{
		new(RandomBackground, "RANDOM"),
		new("DeepVoid", "DEEP VOID"),
		new("DyingBinary", "DYING BINARY"),
		new("FrozenReaches", "FROZEN REACHES"),
		new("GalacticCore", "GALACTIC CORE"),
		new("RingedDawn", "RINGED DAWN"),
		new("TealNebula", "TEAL NEBULA"),
	};

	// What the next level loads in place of the arena and background saved in its scene; null
	// keeps the saved one. Set by whatever starts a level, and kept when the level restarts.
	public static string ChosenArena;
	public static string ChosenBackground;

	public static string ArenaScene(string id) => $"res://Scenes/Arenas/{id}.tscn";
	public static string BackgroundScene(string id) => $"res://Scenes/Backgrounds/{id}.tscn";

	// -1 for an id that is not in the list.
	public static int IndexOf(Entry[] entries, string id)
	{
		for (int i = 0; i < entries.Length; i++)
		{
			if (entries[i].Id == id) return i;
		}
		return -1;
	}

	// Picks a real background for Random. Done once where a level starts, so every player and
	// every restart of that level gets the same one.
	public static string ResolveBackground(string id)
	{
		if (id != RandomBackground) return id;

		// Index 0 is Random itself.
		int index = System.Random.Shared.Next(1, Backgrounds.Length);
		return Backgrounds[index].Id;
	}

	public static string NameOf(Entry[] entries, string id)
	{
		int index = IndexOf(entries, id);
		if (index < 0) return id;
		return entries[index].Name;
	}

	// Turns a background's light to shine from its sky's sun. background must be in the tree.
	public static void AimSunlight(Node background)
	{
		var worldEnv = background.GetNode<WorldEnvironment>("WorldEnvironment");
		var light = background.GetNode<DirectionalLight3D>("DirectionalLight3D");

		Godot.Environment environment = worldEnv.Environment;
		if (environment == null || environment.Sky == null) return;
		if (environment.Sky.SkyMaterial is not ShaderMaterial skyMat) return;

		// The sky draws its sun towards -star_pos in sky space, which the sky rotation turns
		// into the world.
		Vector3 lightFrom = -(Vector3)skyMat.GetShaderParameter("star_pos");

		// A sunless black hole sky is lit by its accretion disk instead.
		bool hasBlackHole = (bool)skyMat.GetShaderParameter("black_hole_enabled");
		bool hasSun = (bool)skyMat.GetShaderParameter("star_enabled");
		if (hasBlackHole && !hasSun)
			lightFrom = (Vector3)skyMat.GetShaderParameter("black_hole_direction");

		Vector3 sunDir = Basis.FromEuler(environment.SkyRotation) * lightFrom.Normalized();
		light.LookAtFromPosition(Vector3.Zero, -sunDir, Vector3.Up);
	}
}
