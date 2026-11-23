using Godot;
using System;

public partial class Portal : Node3D
{
	[Export] public float OpenDuration = 2f;
	[Export] public float BeforeSpawnDuration = 0.5f;
	[Export] public float AfterSpawnDuration = 1f;
	[Export] public float CloseDuration = 1f;

	// Opens at position with its face toward lookAt, and runs onOpened once it is open.
	// The portal must already be in the tree.
	public void OpenAt(Vector3 position, Vector3 lookAt, Action onOpened)
	{
		GlobalPosition = position;
		// The surface quad faces +Z.
		LookAt(lookAt, SafeUp(lookAt - position), useModelFront: true);
		OpenThenClose(onOpened);
	}

	// LookAt fails with an up vector along the look direction, so a near-vertical look uses another.
	public static Vector3 SafeUp(Vector3 direction)
	{
		if (Mathf.Abs(direction.Normalized().Dot(Vector3.Up)) < 0.99f)
			return Vector3.Up;
		return Vector3.Forward;
	}

	private void OpenThenClose(Action onOpened)
	{
		Scale = Vector3.Zero;

		var tween = CreateTween();
		tween.TweenProperty(this, "scale", Vector3.One, OpenDuration)
			 .SetTrans(Tween.TransitionType.Expo)
			 .SetEase(Tween.EaseType.In);
		tween.TweenInterval(BeforeSpawnDuration);
		tween.TweenCallback(Callable.From(() => onOpened?.Invoke()));
		tween.TweenInterval(AfterSpawnDuration);
		tween.TweenProperty(this, "scale", Vector3.Zero, CloseDuration)
			 .SetTrans(Tween.TransitionType.Cubic)
			 .SetEase(Tween.EaseType.In);
		tween.TweenCallback(Callable.From(QueueFree));
	}
}
