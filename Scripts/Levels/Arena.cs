using Godot;

// The playable space a level takes place in.
public partial class Arena : Node3D
{
	// A sphere around the arena's origin that player/s must stay within in a match; 0 leaves it unbounded.
	[Export] public float BoundsRadius = 0f;

	// How far from the camera fog is drawn. Far enough that the fog patches show up as distinct
	// clouds before you reach them, whatever the background.
	[Export] public float VolumetricFogLength = 1200f;
}
