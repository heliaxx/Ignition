using Godot;

public partial class SplashScreen : Control
{
	[Export] private float fadeInSeconds = 0.4f;
	[Export] private float holdSeconds = 1.0f;
	[Export] private float fadeOutSeconds = 0.4f;
	[Export(PropertyHint.File, "*.tscn")] private string nextScenePath = "res://Scenes/UI/Menus/MainMenu.tscn";
	[Export] private NodePath[] fadeTargets =
	{
		new NodePath("CenterContainer/VBoxContainer/Logo"),
		new NodePath("CenterContainer/VBoxContainer/Title"),
		new NodePath("CenterContainer/VBoxContainer/Hint")
	};

	public override void _Ready()
	{
		fadeInSeconds = Mathf.Max(0.0f, fadeInSeconds);
		holdSeconds = Mathf.Max(0.0f, holdSeconds);
		fadeOutSeconds = Mathf.Max(0.0f, fadeOutSeconds);

		SetTargetsAlpha(0.0f);

		Tween tween = CreateTween();
		AddFade(tween, 1.0f, fadeInSeconds);
		tween.TweenInterval(holdSeconds);
		AddFade(tween, 0.0f, fadeOutSeconds);
		tween.TweenCallback(Callable.From(GoToNextScene));
	}

	// One step of the sequence: every target fades together.
	private void AddFade(Tween tween, float alpha, float duration)
	{
		bool firstTarget = true;
		foreach (var target in fadeTargets)
		{
			var canvasItem = GetNodeOrNull<CanvasItem>(target);
			if (canvasItem == null)
				continue;

			// The first starts after the previous step, the rest alongside it.
			if (!firstTarget)
				tween.Parallel();
			firstTarget = false;

			var targetColor = canvasItem.Modulate;
			targetColor.A = alpha;
			tween.TweenProperty(canvasItem, "modulate", targetColor, duration);
		}
	}

	private void GoToNextScene()
	{
		if (string.IsNullOrWhiteSpace(nextScenePath))
		{
			GD.PushError("SplashScreen: nextScenePath is empty.");
			return;
		}

		var error = GetTree().ChangeSceneToFile(nextScenePath);
		if (error != Error.Ok)
			GD.PushError($"SplashScreen: failed to change scene to '{nextScenePath}' with error {error}.");
	}

	private void SetTargetsAlpha(float alpha)
	{
		foreach (var target in fadeTargets)
		{
			var canvasItem = GetNodeOrNull<CanvasItem>(target);
			if (canvasItem == null)
				continue;

			var color = canvasItem.Modulate;
			color.A = alpha;
			canvasItem.Modulate = color;
		}
	}
}
