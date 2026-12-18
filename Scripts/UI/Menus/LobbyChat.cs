using Godot;

// The lobby chat: recent messages are shown in a scrollable list, and a line at the bottom lets the player type one.
// The team channel only exists in a team match, for players on one side.
public partial class LobbyChat : VBoxContainer
{
	private ScrollContainer _scroll;
	private FadingLines _lines;
	private Button _channel;
	private LineEdit _edit;

	public override void _Ready()
	{
		_scroll = GetNode<ScrollContainer>("ChatScroll");
		_lines = GetNode<FadingLines>("ChatScroll/Lines");
		_channel = GetNode<Button>("ChatRow/ChannelButton");
		_edit = GetNode<LineEdit>("ChatRow/ChatEdit");

		_lines.Pinned = true;
		_edit.MaxLength = ChatManager.MaxLength;
		_edit.KeepEditingOnTextSubmit = true;
		_edit.TextSubmitted += OnSubmitted;
		_channel.Toggled += _ => ShowChannel();
		// The newest message is at the bottom, so the view follows it as the list grows.
		_scroll.GetVScrollBar().Changed += ScrollToEnd;

		foreach (ChatManager.Message message in ChatManager.Instance.History)
			ShowMessage(message);
		ChatManager.Instance.MessageReceived += ShowMessage;
		NetworkManager.Instance.SessionClosed += OnSessionClosed;
		ShowChannel();
	}

	// ChatManager and NetworkManager outlive the menu.
	public override void _ExitTree()
	{
		ChatManager.Instance.MessageReceived -= ShowMessage;
		NetworkManager.Instance.SessionClosed -= OnSessionClosed;
	}

	// The lobby calls this whenever the mode or the sides change.
	public void Refresh()
	{
		_channel.Visible = ChatManager.Instance.HasTeamChannel;
		if (!_channel.Visible) _channel.SetPressedNoSignal(false);
		ShowChannel();
	}

	private void ShowChannel()
	{
		_channel.Text = _channel.ButtonPressed ? "TEAM" : "ALL";
	}

	private void OnSubmitted(string text)
	{
		ChatManager.Instance.Send(text, _channel.ButtonPressed);
		_edit.Clear();
	}

	private void ShowMessage(ChatManager.Message message)
	{
		_lines.Add(ChatFormat.Line(message), HudColors.Gold);
	}

	private void OnSessionClosed()
	{
		_lines.Clear();
	}

	private void ScrollToEnd()
	{
		_scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
	}
}
