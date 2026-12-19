using Godot;

// One cockpit instrument: a caption over a live value. Runs in the editor so every instance
// shows its own caption while it is being placed.
[Tool]
public partial class CockpitReadout : Node3D
{
	// A value too wide for MaxValueWidth shrinks down to this size, then is cut short with "…".
	private const int MinFitFontSize = 16;

	private string _title = "";
	private Label3D _value;
	private int _fullFontSize;
	private string _fullValue = "";

	// The widest the value may be drawn, in the label's own pixels. Zero leaves it unlimited.
	[Export] public float MaxValueWidth = 0.0f;
	private static readonly NodePath TitlePath = "Title";

	[Export]
	public string Title
	{
		get => _title;
		set
		{
			_title = value;
			if (GetNodeOrNull<Label3D>(TitlePath) is Label3D label)
				label.Text = value;
		}
	}

	public string Value
	{
		get => _fullValue;
		set
		{
			// Set every frame, so the text is only fitted again when it changes.
			if (_value == null || value == _fullValue) return;
			_fullValue = value;
			if (MaxValueWidth > 0.0f)
				ShowFitted(value);
			else
				_value.Text = value;
		}
	}

	public void SetValueColor(Color color)
	{
		if (_value != null) _value.Modulate = color;
	}

	public override void _Ready()
	{
		_value = GetNode<Label3D>("Value");
		_fullFontSize = _value.FontSize;
		_fullValue = _value.Text;
		// The scene's own root gets Title before its labels exist.
		Title = _title;
	}

	private void ShowFitted(string text)
	{
		int size = _fullFontSize;
		float width = TextWidth(text, size);
		if (width > MaxValueWidth)
			size = Mathf.Max(MinFitFontSize, Mathf.FloorToInt(size * MaxValueWidth / width));

		_value.FontSize = size;
		_value.Text = Shortened(text, size);
	}

	// Drops letters from the end until the rest and "…" fit.
	private string Shortened(string text, int size)
	{
		if (TextWidth(text, size) <= MaxValueWidth) return text;

		for (int length = text.Length - 1; length > 0; length--)
		{
			string cut = text.Substring(0, length).TrimEnd() + "…";
			if (TextWidth(cut, size) <= MaxValueWidth) return cut;
		}
		return "…";
	}

	private float TextWidth(string text, int size)
	{
		return _value.Font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
	}
}
