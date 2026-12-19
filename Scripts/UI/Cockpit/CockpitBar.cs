using Godot;

// A cockpit instrument that shows a share as a bar under its caption, or "---" when there is
// nothing to show. Runs in the editor so every instance shows its own caption while placed.
[Tool]
public partial class CockpitBar : Node3D
{
	private string _title = "";
	private HorizontalAlignment _titleAlignment = HorizontalAlignment.Center;
	private float _titleDrop = 0f;
	private float _titleShift = 0f;
	private float _barWidth = 1.25f;
	private const float TextOverhang = 0.15f;

	private MeshInstance3D _track;
	private MeshInstance3D _fill;
	private MeshInstance3D _marker;
	private Label3D _empty;
	private Label3D _value;
	private string _valueText;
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

	[Export]
	public HorizontalAlignment TitleAlignment
	{
		get => _titleAlignment;
		set
		{
			_titleAlignment = value;
			var label = GetNodeOrNull<Label3D>(TitlePath);
			var track = GetNodeOrNull<MeshInstance3D>("Track");
			if (label == null || track == null) return;

			label.HorizontalAlignment = value;
			float titleX = 0f;
			if (value == HorizontalAlignment.Left) titleX = -_barWidth / 2f - TextOverhang;
			else if (value == HorizontalAlignment.Right) titleX = _barWidth / 2f + TextOverhang;
			label.Position = new Vector3(titleX + _titleShift, label.Position.Y, label.Position.Z);
		}
	}

	// Moves the caption along the bar from where its alignment puts it, e.g. to hold a caption's
	// end still beside a reading.
	[Export]
	public float TitleShift
	{
		get => _titleShift;
		set
		{
			_titleShift = value;
			TitleAlignment = _titleAlignment;
		}
	}

	// How far the caption sits below its usual place, for a panel short on room.
	[Export]
	public float TitleDrop
	{
		get => _titleDrop;
		set
		{
			_titleDrop = value;
			if (GetNodeOrNull<Label3D>(TitlePath) is Label3D label)
				label.Position = new Vector3(label.Position.X, -value, label.Position.Z);
			PlaceValue();
		}
	}

	// A reading on the caption's line, held to the bar's right end so a changing number grows
	// to the left. The bar is hidden when there is no reading, and the caption moves to the bar's center.
	public string ValueText
	{
		set
		{
			// Set every frame, so the label is only touched when the reading changes.
			if (_value == null || value == _valueText) return;
			_valueText = value;
			_value.Text = value;
		}
	}

	// How long the bar is, in the instrument's own units, so each can be fitted to its screen.
	[Export]
	public float BarWidth
	{
		get => _barWidth;
		set
		{
			_barWidth = value;
			if (GetNodeOrNull<MeshInstance3D>("Track") is MeshInstance3D track)
				track.Scale = new Vector3(value / ((QuadMesh)track.Mesh).Size.X, 1f, 1f);
			TitleAlignment = _titleAlignment;
			PlaceValue();
		}
	}

	private void PlaceValue()
	{
		if (GetNodeOrNull<Label3D>("Value") is Label3D label)
			label.Position = new Vector3(_barWidth / 2f + TextOverhang, -_titleDrop, label.Position.Z);
	}

	public override void _Ready()
	{
		// SetFraction runs every frame, so its parts are looked up once.
		_track = GetNodeOrNull<MeshInstance3D>("Track");
		_fill = GetNodeOrNull<MeshInstance3D>("Fill");
		_marker = GetNodeOrNull<MeshInstance3D>("Marker");
		_empty = GetNodeOrNull<Label3D>("Empty");
		_value = GetNodeOrNull<Label3D>("Value");

		// The scene's own root gets Title before its labels exist.
		Title = _title;
		BarWidth = _barWidth;
		TitleDrop = _titleDrop;
		SetFraction(null);
	}

	// Colours this bar only: the materials are shared by every cockpit bar.
	public void SetBarColor(Color color)
	{
		Tint(GetNode<MeshInstance3D>("Track"), color);
		Tint(GetNode<MeshInstance3D>("Fill"), color);
	}

	private static void Tint(MeshInstance3D part, Color color)
	{
		var material = (StandardMaterial3D)part.Mesh.SurfaceGetMaterial(0).Duplicate();
		// The track is see-through and the fill solid - each keeps its own transparency.
		color.A = material.AlbedoColor.A;
		material.AlbedoColor = color;
		part.SetSurfaceOverrideMaterial(0, material);
	}

	// From 0 (empty) to 1 (full), or null for no reading.
	public void SetFraction(float? fraction)
	{
		if (_track == null || _fill == null || _empty == null) return;

		_track.Visible = fraction.HasValue;
		_empty.Visible = !fraction.HasValue;
		float share = Mathf.Clamp(fraction ?? 0f, 0f, 1f);
		_fill.Visible = share > 0f;

		// Shrunk from the right, so the bar drains towards its left end.
		float meshWidth = ((QuadMesh)_fill.Mesh).Size.X;
		_fill.Scale = new Vector3(Mathf.Max(share, 0.001f) * _barWidth / meshWidth, 1f, 1f);
		_fill.Position = new Vector3(-(1f - share) * _barWidth / 2f, _track.Position.Y, _fill.Position.Z);
	}

	// A tick across the bar at a set point, from 0 (left end) to 1 (right end), or null for none.
	public void SetMarker(float? fraction)
	{
		if (_track == null || _marker == null) return;

		_marker.Visible = fraction.HasValue;
		if (!fraction.HasValue) return;

		float share = Mathf.Clamp(fraction.Value, 0f, 1f);
		_marker.Position = new Vector3((share - 0.5f) * _barWidth, _track.Position.Y, _marker.Position.Z);
	}
}
