using System.Collections.Generic;
using Godot;

public partial class CockpitRadar : Node3D
{
	[Export] public float Range = 2000f;
	[Export] public float CenterMarkerStartDistance = 750f;
	[Export] public float CenterMarkerFullDistance = 4000f;

	// How flat the ship's plane is drawn, 1 being seen from straight above.
	private const float Flatten = 0.45f;
	private const float EdgeMargin = 14f;

	private static readonly Color Grid = new(0.9f, 0.7f, 0.3f, 0.6f);
	private static readonly Color Center = new(0.9f, 0.7f, 0.3f, 0.80f);
	private static readonly Color Enemy = GimbalTarget.EnemyColor;
	private static readonly Color Ally = GimbalTarget.AllyColor;
	private static readonly Color Missile = new(1f, 0.95f, 0.85f);
	private static readonly Color Locked = new(0.9f, 0.7f, 0.3f, 0.85f);
	private static readonly Color MapCenterMarker = GimbalTarget.AllyColor;

	private PlayerShip _ship;
	private BaseLevel _level;
	private Vector2 _centerDirection = new(0, -1);
	private SubViewport _viewport;
	private Control _display;
	// Refilled on every redraw rather than allocated anew.
	private readonly List<(Vector3 Local, Color Color, bool IsMissile, bool IsLocked)> _contacts = new();

	public override void _Ready()
	{
		_ship = GetParentOrNull<PlayerShip>();
		for (Node n = GetParent(); n != null && _level == null; n = n.GetParent())
			_level = n as BaseLevel;
		_viewport = GetNode<SubViewport>("Viewport");
		_display = GetNode<Control>("Viewport/Display");
		_display.Draw += DrawScanner;

		// Clear until the scanner is drawn into it, so the editor shows the bare monitor, not a white quad.
		var screen = (StandardMaterial3D)GetNode<MeshInstance3D>("Screen").MaterialOverride;
		screen.AlbedoTexture = _viewport.GetTexture();
		screen.AlbedoColor = Colors.White;

		VisibilityChanged += () => _viewport.RenderTargetUpdateMode =
			IsVisibleInTree() ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
	}

	public override void _Process(double delta)
	{
		if (IsVisibleInTree()) _display.QueueRedraw();
	}

	private void DrawScanner()
	{
		Vector2 size = _viewport.Size;
		Vector2 center = new(size.X / 2f, size.Y * 0.55f);
		float radius = size.X * 0.46f;

		DrawEllipse(center, radius, Grid);
		DrawEllipse(center, radius / 2f, Grid);
		_display.DrawLine(center + new Vector2(-radius, 0), center + new Vector2(radius, 0), Grid, 2f);
		_display.DrawLine(center + new Vector2(0, -radius * Flatten), center + new Vector2(0, radius * Flatten), Grid, 2f);
		_display.DrawColoredPolygon(new[]
		{
			center + new Vector2(0, -15), center + new Vector2(10, 7), center + new Vector2(-10, 7)
		}, Center);

		if (_ship == null) return;

		DrawMapCenterMarker(center, radius, size);

		_contacts.Clear();
		foreach (Node node in GetTree().GetNodesInGroup(GimbalTarget.Group))
		{
			if (node is not GimbalTarget gt || !gt.IsValid() || gt.TargetOwner == _ship) continue;
			_contacts.Add((ToShip(gt.GlobalPosition), gt.TargetType == GimbalTargetType.Ally ? Ally : Enemy,
				false, gt == _ship.LockedTarget));
		}
		foreach (Node node in GetTree().GetNodesInGroup(FlightModelMissile.Group))
		{
			if (node is not FlightModelMissile m || m.Exploded || m.Source == _ship) continue;
			_contacts.Add((ToShip(m.GlobalPosition), Missile, true, false));
		}

		// Farther contacts sit higher on the screen and are drawn first, so nearer ones cover them.
		_contacts.Sort((a, b) => a.Local.Z.CompareTo(b.Local.Z));
		foreach (var c in _contacts)
		{
			if (c.Local.Length() > Range) continue;

			// Square-root range: a dogfight a few hundred metres out gets a third of the screen
			// instead of a few pixels, while far contacts still fit. The half-radius ring is at a
			// quarter of Range.
			float distance = c.Local.Length();
			Vector3 p = distance > 0.01f ? c.Local * (radius * Mathf.Sqrt(distance / Range) / distance) : Vector3.Zero;
			Vector2 foot = center + new Vector2(p.X, p.Z * Flatten);
			Vector2 tip = KeepOnScreen(foot - new Vector2(0, p.Y), size);

			if (c.Local.Y >= 0) _display.DrawLine(foot, tip, c.Color, 4f);
			else _display.DrawDashedLine(foot, tip, c.Color, 4f, 6f);
			_display.DrawCircle(foot, 3f, c.Color);

			if (c.IsMissile)
				_display.DrawColoredPolygon(new[]
				{
					tip + new Vector2(0, -9), tip + new Vector2(7, 0), tip + new Vector2(0, 9), tip + new Vector2(-7, 0)
				}, c.Color);
			else
				_display.DrawRect(new Rect2(tip - new Vector2(7, 7), new Vector2(14, 14)), c.Color);

			if (c.IsLocked)
				_display.DrawRect(new Rect2(tip - new Vector2(13, 13), new Vector2(26, 26)), Locked, false, 3f);
		}
	}

	// Marker toward the the map centre, more opaque the farther it is.
	private void DrawMapCenterMarker(Vector2 center, float radius, Vector2 size)
	{
		if (_level == null || !_level.ShowMapCenterMarker) return;

		Vector3 local = ToShip(_level.MapCenter);
		float distance = local.Length();
		float fade = Mathf.InverseLerp(CenterMarkerStartDistance, CenterMarkerFullDistance, distance);
		if (fade <= 0f) return;

		Vector2 flat = new(local.X, local.Z);
		if (flat.Length() > 0.01f) _centerDirection = flat.Normalized();

		Color color = MapCenterMarker;
		color.A = Mathf.Clamp(fade, 0f, 1f);
		Vector2 foot = center + new Vector2(_centerDirection.X * radius, _centerDirection.Y * radius * Flatten);
		Vector2 tip = KeepOnScreen(foot - new Vector2(0, local.Y / distance * radius), size);
		if (local.Y >= 0) _display.DrawLine(foot, tip, color, 4f);
		else _display.DrawDashedLine(foot, tip, color, 4f, 6f);
		_display.DrawCircle(foot, 3f, color);
		DrawEllipse(tip, 10f, color);
	}

	private static Vector2 KeepOnScreen(Vector2 point, Vector2 size) =>
		point.Clamp(Vector2.One * EdgeMargin, size - Vector2.One * EdgeMargin);

	private Vector3 ToShip(Vector3 world) =>
		_ship.GlobalTransform.Basis.Inverse() * (world - _ship.GlobalPosition);

	private void DrawEllipse(Vector2 center, float radius, Color color)
	{
		var points = new Vector2[65];
		for (int i = 0; i < points.Length; i++)
		{
			float a = Mathf.Tau * i / (points.Length - 1);
			points[i] = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius * Flatten);
		}
		_display.DrawPolyline(points, color, 3f, true);
	}
}
