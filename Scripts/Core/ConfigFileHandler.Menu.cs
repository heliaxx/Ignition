using Godot;

public partial class ConfigFileHandler
{
	private const string DefaultMenuBackground = "RingedDawn";

	// A background id from Worlds.Backgrounds, possibly Random.
	public string LoadMenuBackground()
	{
		string id = _config.GetValue("menu", "background", DefaultMenuBackground).AsString();
		// A background removed since the setting was saved falls back to the default.
		if (Worlds.IndexOf(Worlds.Backgrounds, id) < 0)
			return DefaultMenuBackground;
		return id;
	}

	public void SaveMenuBackground(string id)
	{
		SaveKey("menu", "background", id);
	}
}
