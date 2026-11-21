using Godot;
using System;

public partial class MainMenu : Control
{
	[ExportGroup("Node References")]
	[Export] private Button optionsButton;
	[Export] private Button pveChallengesButton;
	[Export] private Button multiplayerButton;
	[Export] private Button exitButton;

	private AudioStreamPlayer _hoverSound;
	private AudioStreamPlayer _clickSound;
	private MenuStack _menuStack;

	public override void _Ready()
	{
		GetTree().Paused = false;
		// Gameplay captures the cursor, and not every way back here releases it first.
		Input.MouseMode = Input.MouseModeEnum.Visible;
		EventBus.ClearAll();

		// Found by name, not by path: the menu gets rearranged in the editor often, and a
		// stale path silently leaves the rest of _Ready unwired.
		optionsButton ??= FindChild("OptionsButton") as Button;
		exitButton ??= FindChild("ExitButton") as Button;
		pveChallengesButton ??= FindChild("PveChallengesButton") as Button;
		multiplayerButton ??= FindChild("MultiplayerButton") as Button;

		_hoverSound = new AudioStreamPlayer();
		_clickSound = new AudioStreamPlayer();
		_hoverSound.Bus = "SFX";
		_clickSound.Bus = "SFX";

		AddChild(_hoverSound);
		AddChild(_clickSound);

		_hoverSound.Stream = (AudioStream)GD.Load("res://Imports/Sounds/hover_menu_sound.mp3");
		_clickSound.Stream = (AudioStream)GD.Load("res://Imports/Sounds/click_sound_menu2.mp3");

		var musicManager = GetNode<MusicManager>("/root/MusicManager");
		var music = GD.Load<AudioStream>("res://Imports/Sounds/supernova_loop.mp3");
		if (!musicManager.IsPlaying())
			musicManager.PlayMusic(music);

		_menuStack = new MenuStack { Name = "MenuStack" };
		AddChild(_menuStack);
		_menuStack.CoveredChanged += FadeMenu;

		pveChallengesButton.Pressed += OnPveChallengesPressed;
		multiplayerButton.Pressed += OnMultiplayerPressed;
		exitButton.Pressed += OnExitButtonPressed;
		optionsButton.Pressed += OnOptionsPressed;

		// Back from a match: the lobby, or why the session ended without this player leaving it.
		if (NetworkManager.Instance.IsActive || MatchManager.Instance.HasLeaveReason)
			OnMultiplayerPressed();

		pveChallengesButton.MouseEntered += OnButtonHovered;
		multiplayerButton.MouseEntered += OnButtonHovered;
		exitButton.MouseEntered += OnButtonHovered;
		optionsButton.MouseEntered += OnButtonHovered;
	}

	private void OnPveChallengesPressed()
	{
		_menuStack.Push(GD.Load<PackedScene>("res://Scenes/UI/Menus/PveChallenges.tscn"));
	}

	private void OnMultiplayerPressed()
	{
		_menuStack.Push(GD.Load<PackedScene>("res://Scenes/UI/Menus/MultiplayerPanel.tscn"));
	}

	private void OnExitButtonPressed()
	{
		GetTree().Quit();
	}

	// The menu steps aside behind the options, as it does behind its other panels.
	private void OnOptionsPressed()
	{
		FadeMenu(true);
		OptionsMenu.Open(this).TreeExiting += () => FadeMenu(false);
	}

	private void OnButtonHovered()
	{
		_clickSound.Play();
	}

	// The menu's own text would otherwise show through the blur behind an open panel.
	private void FadeMenu(bool covered)
	{
		Tween tween = CreateTween().SetParallel(true);
		foreach (Control part in new[] { pveChallengesButton.GetParent<Control>(), (Control)FindChild("Label") })
			tween.TweenProperty(part, "modulate:a", covered ? 0.0f : 1.0f, _menuStack.FadeTime);
	}
}
