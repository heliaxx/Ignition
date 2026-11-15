using Godot;

// The cockpit's power distributor screen: a column of pips for systems, engines and weapons, a
// half pip lighting half a step, with a thin charge bar beside engines and weapons for their
// capacitors. Runs in the editor so it can be placed on its screen.
[Tool]
public partial class PowerDisplay : Node3D
{
	private static readonly Color StepColor = new Color(0.894118f, 0.717647f, 0.337255f);
	private static readonly Color ChargeColor = new Color(0.894118f, 0.717647f, 0.337255f);
	private const float TrackAlpha = 0.25f;
	private const int StepsPerColumn = 4; // one per pip
	private const float ColumnWidth = 0.32f;
	private const float StepHeight = 0.11f;
	private const float StepGap = 0.04f;
	private const float ColumnBottom = -0.3f;
	private const float ColumnSpacing = 0.6f;
	private const float ChargeWidth = 0.05f;
	private const float ChargeGap = 0.04f; // between a column's steps and its charge bar
	private const float ColumnHeight = StepsPerColumn * StepHeight + (StepsPerColumn - 1) * StepGap;
	private static readonly string[] Captions = { "SYS", "ENG", "WEP" };

	private readonly MeshInstance3D[,] _steps = new MeshInstance3D[3, StepsPerColumn];
	private MeshInstance3D _engineCharge;
	private MeshInstance3D _weaponCharge;

	public override void _Ready()
	{
		Font font = GD.Load<Font>("res://Imports/Fonts/Montserrat-Medium.ttf");
		for (int column = 0; column < 3; column++)
			BuildColumn(column, font);

		_engineCharge = BuildChargeBar(ChargeX((int)PowerSystem.Engines));
		_weaponCharge = BuildChargeBar(ChargeX((int)PowerSystem.Weapons));

		// Balanced and charged, so the editor shows what the pilot first sees.
		for (int column = 0; column < 3; column++)
			SetColumn(column, PowerDistributor.BalancedUnits);
		SetCharge(_engineCharge, 1.0f);
		SetCharge(_weaponCharge, 1.0f);
	}

	public void ShowPower(PowerDistributor power)
	{
		SetColumn((int)PowerSystem.Systems, power.UnitsIn(PowerSystem.Systems));
		SetColumn((int)PowerSystem.Engines, power.UnitsIn(PowerSystem.Engines));
		SetColumn((int)PowerSystem.Weapons, power.UnitsIn(PowerSystem.Weapons));
		SetCharge(_engineCharge, power.EngineEnergy / power.EngineCapacity);
		SetCharge(_weaponCharge, power.WeaponEnergy / power.WeaponCapacity);
	}

	private static float ColumnX(int column) => (column - 1) * ColumnSpacing;

	// Which edge of its column a capacitor's charge bar takes, -1 left or 1 right: the inner
	// ones, so engines and weapons keep theirs side by side. Systems doesn't have any.
	private static int ChargeSide(int column)
	{
		if (column == (int)PowerSystem.Engines) return 1;
		if (column == (int)PowerSystem.Weapons) return -1;
		return 0;
	}

	private static float ChargeX(int column) =>
		ColumnX(column) + ChargeSide(column) * (ColumnWidth - ChargeWidth) / 2.0f;

	private static float StepBottom(int step) => ColumnBottom + step * (StepHeight + StepGap);

	private void BuildColumn(int column, Font font)
	{
		float x = ColumnX(column);
		// A charge bar takes its room from the steps, so every column is equally wide.
		int side = ChargeSide(column);
		float chargeRoom = Mathf.Abs(side) * (ChargeWidth + ChargeGap);
		float stepsX = x - side * chargeRoom / 2.0f;
		Vector2 size = new Vector2(ColumnWidth - chargeRoom, StepHeight);
		for (int step = 0; step < StepsPerColumn; step++)
		{
			float middle = StepBottom(step) + StepHeight / 2.0f;
			AddQuad(new Vector3(stepsX, middle, 0.0f), size, WithAlpha(StepColor, TrackAlpha));
			_steps[column, step] = AddQuad(new Vector3(stepsX, middle, 0.002f), size, StepColor);
		}

		var caption = new Label3D
		{
			Text = Captions[column],
			Font = font,
			Modulate = StepColor,
			OutlineSize = 4,
			DoubleSided = false,
			Position = new Vector3(x, ColumnBottom - 0.15f, 0.0f),
		};
		AddChild(caption);
	}

	private MeshInstance3D BuildChargeBar(float x)
	{
		Vector2 size = new Vector2(ChargeWidth, ColumnHeight);
		Vector3 middle = new Vector3(x, ColumnBottom + ColumnHeight / 2.0f, 0.0f);
		AddQuad(middle, size, WithAlpha(ChargeColor, TrackAlpha));
		return AddQuad(middle + new Vector3(0.0f, 0.0f, 0.002f), size, ChargeColor);
	}

	// Lights the column's steps up to the given units, the last one only partly when the units
	// fall between steps.
	private void SetColumn(int column, float units)
	{
		float stepsLit = units / PowerDistributor.MaxUnits * StepsPerColumn;
		for (int step = 0; step < StepsPerColumn; step++)
		{
			float share = Mathf.Clamp(stepsLit - step, 0.0f, 1.0f);
			FillFromBottom(_steps[column, step], StepBottom(step), StepHeight, share);
		}
	}

	private static void SetCharge(MeshInstance3D bar, float share)
	{
		FillFromBottom(bar, ColumnBottom, ColumnHeight, Mathf.Clamp(share, 0.0f, 1.0f));
	}

	private static void FillFromBottom(MeshInstance3D fill, float bottom, float height, float share)
	{
		fill.Visible = share > 0.0f;
		fill.Scale = new Vector3(1.0f, Mathf.Max(share, 0.001f), 1.0f);
		fill.Position = new Vector3(fill.Position.X, bottom + share * height / 2.0f, fill.Position.Z);
	}

	// Built here rather than saved in the scene, so the layout lives in one place.
	private MeshInstance3D AddQuad(Vector3 position, Vector2 size, Color color)
	{
		var material = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = color,
		};
		if (color.A < 1.0f)
			material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;

		var quad = new MeshInstance3D
		{
			Mesh = new QuadMesh { Size = size, Material = material },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Position = position,
		};
		AddChild(quad);
		return quad;
	}

	private static Color WithAlpha(Color color, float alpha)
	{
		color.A = alpha;
		return color;
	}
}
