using Godot;

// A cockpit screen: whatever is under its Viewport is drawn onto the Screen quad.
// Hidden, as on another player's ship or a wreck, it doesn't render or process.
public partial class CockpitMonitor : Node3D
{
	// If any other node is covering the monitor, this one is hidden.
	[Export] public Node3D CoveredBy;

	protected SubViewport Display { get; private set; }
	private MeshInstance3D _screen;

	public override void _Ready()
	{
		Display = GetNode<SubViewport>("Viewport");
		_screen = GetNode<MeshInstance3D>("Screen");
		var material = (StandardMaterial3D)_screen.MaterialOverride;
		material.AlbedoTexture = Display.GetTexture();

		VisibilityChanged += OnVisibilityChanged;
		if (CoveredBy != null) CoveredBy.VisibilityChanged += ShowScreen;
		OnVisibilityChanged();
		ShowScreen();
	}

	private void OnVisibilityChanged()
	{
		bool shown = IsVisibleInTree();
		Display.RenderTargetUpdateMode = shown ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
		ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
	}

	private void ShowScreen()
	{
		_screen.Visible = CoveredBy == null || !CoveredBy.Visible;
	}
}
