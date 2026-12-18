using System.Collections.Generic;
using Godot;

// Lines of text, newest at the bottom, each older one fainter than the one below. 
// Used for the chat window and match log.
public partial class FadingLines : VBoxContainer
{
	[Export] public int MaxLines = 8;
	[Export] public int FontSize = 18;
	[Export] public HorizontalAlignment TextAlignment = HorizontalAlignment.Left;

	// How much of the oldest kept line still shows.
	private const float OldestAlpha = 0.4f;
	private const int OutlineSize = 4;

	private readonly List<Label> _lines = new();
	private bool _pinned;

	public bool Pinned
	{
		get => _pinned;
		set
		{
			_pinned = value;
			UpdateFade();
		}
	}

	public void Add(string text, Color color)
	{
		var label = new Label
		{
			Text = text,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = TextAlignment,
		};
		label.AddThemeColorOverride("font_color", color);
		label.AddThemeFontSizeOverride("font_size", FontSize);
		label.AddThemeColorOverride("font_outline_color", Colors.Black);
		label.AddThemeConstantOverride("outline_size", OutlineSize);
		AddChild(label);
		_lines.Add(label);

		if (_lines.Count > MaxLines)
		{
			_lines[0].QueueFree();
			_lines.RemoveAt(0);
		}
		UpdateFade();
	}

	public void Clear()
	{
		foreach (Label line in _lines)
			line.QueueFree();
		_lines.Clear();
	}

	private void UpdateFade()
	{
		int newest = _lines.Count - 1;
		for (int i = 0; i <= newest; i++)
		{
			float alpha = 1.0f;
			if (!_pinned)
			{
				int age = newest - i;
				alpha = Mathf.Lerp(1.0f, OldestAlpha, (float)age / (MaxLines - 1));
			}
			_lines[i].Modulate = new Color(1.0f, 1.0f, 1.0f, alpha);
		}
	}
}
