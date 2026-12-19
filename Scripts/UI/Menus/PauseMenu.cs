using Godot;

public partial class PauseMenu : ColorRect
{
	[ExportGroup("Node References")]
	[Export] private AnimationPlayer animator;
	[Export] private Button continueButton;
	[Export] private Button optionsButton;
	[Export] private Button quitButton;
	[Export] private Button mainMenuButton;

	private PlayerShip LocalShip => (GetTree().CurrentScene as BaseLevel)?.LocalShip;

	public override void _Ready()
	{
		animator ??= GetNode<AnimationPlayer>("AnimationPlayer");
		continueButton ??= FindChild("ContinueButton") as Button;
		optionsButton ??= FindChild("OptionsButton") as Button;
		quitButton ??= FindChild("QuitButton") as Button;
		mainMenuButton ??= FindChild("MainMenuButton") as Button;

		if (continueButton == null || optionsButton == null || quitButton == null || mainMenuButton == null)
		{
			GD.PrintErr("PauseMenu: one or more buttons not found!");
			return;
		}

		MenuUtils.AttachButtonSounds(this);

		continueButton.Pressed += () => Unpause();
		optionsButton.Pressed += () =>
		{
			FadePanel(false);
			OptionsMenu.Open(this).TreeExiting += () => FadePanel(true);
		};
		quitButton.Pressed += () => GetTree().Quit();
		mainMenuButton.Pressed += () => OnMainMenuButtonPressed();

		Unpause();
	}

	public void Unpause()
	{
		animator.Play("Unpause");
		GetTree().Paused = false;
		if (LocalShip != null) LocalShip.InputSuspended = false;
		// A ship parked at the end of a match stays suspended and leaves the cursor to the scoreboard.
		bool stillSuspended = LocalShip != null && LocalShip.InputSuspended;
		Input.MouseMode = stillSuspended ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
		SetProcess(false);
		Visible = false;
	}

	public void Pause()
	{
		animator.Play("Pause");
		// A match goes on for everyone else, so there the menu only takes the controls away.
		if (NetworkManager.Instance.IsActive)
		{
			if (LocalShip != null) LocalShip.InputSuspended = true;
		}
		else
		{
			GetTree().Paused = true;
		}
		Input.MouseMode = Input.MouseModeEnum.Visible;
		SetProcess(true);
		Visible = true;
	}

	private const float PanelFadeSeconds = 0.2f;

	private void FadePanel(bool shown) =>
		CreateTween().TweenProperty(GetNode<Control>("CenterContainer"), "modulate:a", shown ? 1f : 0f, PanelFadeSeconds);

	private void OnMainMenuButtonPressed()
	{
		GetTree().Paused = false;
		MatchManager.Instance.LeaveMatch();
	}

	public override void _Input(InputEvent @event)
	{
		// Esc closes the chat line first.
		if (ChatBox.IsTyping) return;

		if (@event.IsActionPressed(InputActions.Menu))
		{
			if (Visible)
				Unpause();
			else
				Pause();
		}
	}
}
