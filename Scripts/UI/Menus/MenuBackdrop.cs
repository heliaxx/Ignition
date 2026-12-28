using Godot;

// The live 3D scene behind the main menu. Its sky and light come from one of the level backgrounds.
public partial class MenuBackdrop : Node3D
{
	// Far enough for the fog streaks around the drifting camera.
	private const float FogLength = 200f;

	// id must be a real background, not Random.
	public void ShowBackground(string id)
	{
		string path = Worlds.BackgroundScene(id);
		Node current = GetNode("Background");
		Node3D shown = current as Node3D;

		if (current.SceneFilePath != path)
		{
			shown = GD.Load<PackedScene>(path).Instantiate<Node3D>();
			shown.Name = "Background";
			int index = current.GetIndex();
			// Out of the tree before the new one goes in, so only one WorldEnvironment is ever active.
			RemoveChild(current);
			current.QueueFree();
			AddChild(shown);
			MoveChild(shown, index);
		}

		var worldEnvironment = shown.GetNode<WorldEnvironment>("WorldEnvironment");
		worldEnvironment.Environment.VolumetricFogLength = FogLength;
		Worlds.AimSunlight(shown);
	}
}
