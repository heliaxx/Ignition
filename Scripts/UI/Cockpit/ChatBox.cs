using Godot;

// The match chat on a cockpit monitor: recent messages fade on the screen, and a chat key opens
// a line to type one. While typing, the keyboard belongs to the line, and the ship hears about it
// through TypingChanged.
public partial class ChatBox : CockpitMonitor
{
	public static bool IsTyping { get; private set; }

	[Signal] public delegate void TypingChangedEventHandler(bool typing);

	private Control _chat;
	private FadingLines _lines;
	private Control _inputRow;
	private Label _channel;
	private LineEdit _input;
	private bool _teamOnly;

	public override void _Ready()
	{
		base._Ready();
		_chat = GetNode<Control>("Viewport/Chat");
		_lines = GetNode<FadingLines>("Viewport/Chat/Lines");
		_inputRow = GetNode<Control>("Viewport/Chat/InputRow");
		_channel = GetNode<Label>("Viewport/Chat/InputRow/Channel");
		_input = GetNode<LineEdit>("Viewport/Chat/InputRow/Input");
		_input.MaxLength = ChatManager.MaxLength;
		_input.TextSubmitted += OnSubmitted;
		_inputRow.Visible = false;

		// Offline there is nobody to talk to.
		_chat.Visible = NetworkManager.Instance.IsActive;

		foreach (ChatManager.Message message in ChatManager.Instance.History)
			ShowMessage(message);
		ChatManager.Instance.MessageReceived += ShowMessage;
	}

	// ChatManager outlives the ship.
	public override void _ExitTree()
	{
		ChatManager.Instance.MessageReceived -= ShowMessage;
		if (_inputRow.Visible) Close();
	}

	// The monitor stops when the ship hides, as when it is destroyed mid-sentence.
	public override void _Notification(int what)
	{
		if (what == NotificationDisabled && _inputRow != null && _inputRow.Visible) Close();
	}

	public override void _Input(InputEvent @event)
	{
		if (!_chat.Visible) return;

		if (IsTyping && @event.IsActionPressed(InputActions.Menu))
		{
			Close();
			GetViewport().SetInputAsHandled();
			return;
		}

		bool all = @event.IsActionPressed(InputActions.ChatAll);
		bool team = @event.IsActionPressed(InputActions.ChatTeam) && ChatManager.Instance.HasTeamChannel;
		if (!all && !team)
		{
			if (IsTyping && @event is InputEventKey)
			{
				Display.PushInput(@event);
				GetViewport().SetInputAsHandled();
			}
			return;
		}

		// The key of the open channel closes the line; the other one switches to it and keeps
		// what has been typed so far.
		if (!IsTyping)
			Open(teamOnly: team);
		else if (team == _teamOnly)
			Close();
		else
			ShowChannel(team);

		// The line being typed in sits in the monitor's own viewport, which hears only what is passed on to it.
		GetViewport().SetInputAsHandled();
	}

	private void Open(bool teamOnly)
	{
		IsTyping = true;
		ShowChannel(teamOnly);
		_inputRow.Visible = true;
		_input.GrabFocus();
		_lines.Pinned = true;

		EmitSignal(SignalName.TypingChanged, true);
	}

	private void Close()
	{
		IsTyping = false;
		_input.Text = "";
		_input.ReleaseFocus();
		_inputRow.Visible = false;
		_lines.Pinned = false;

		EmitSignal(SignalName.TypingChanged, false);
	}

	private void ShowChannel(bool teamOnly)
	{
		_teamOnly = teamOnly;
		_channel.Text = teamOnly ? "[TEAM]" : "[ALL]";
	}

	private void OnSubmitted(string text)
	{
		ChatManager.Instance.Send(text, _teamOnly);
		Close();
	}

	private void ShowMessage(ChatManager.Message message)
	{
		_lines.Add(ChatFormat.Line(message), HudColors.Gold);
	}
}
