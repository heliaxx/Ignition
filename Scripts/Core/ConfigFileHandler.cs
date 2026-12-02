using Godot;
using System.Collections.Generic;

public partial class ConfigFileHandler : Node
{
	private ConfigFile _config = new ConfigFile();
	private const string SettingsFilePath = "user://settings.ini";

	public static ConfigFileHandler Instance;

	public override void _Ready()
	{
		if (FileAccess.FileExists(SettingsFilePath))
			_config.Load(SettingsFilePath);

		// A first run, or a file from an older build, gets every missing setting at its default.
		EnsureVideoDefaults();
		EnsureAudioDefaults();
		EnsureControlDefaults();
		_config.Save(SettingsFilePath);

		Instance = this;
		GetTree().NodeAdded += OnNodeAdded;
		Input.JoyConnectionChanged += OnJoyConnectionChanged;
		ApplyVideoSettings();
		ApplyKeybindings();
	}

	private void AddMissing(string section, string key, Variant value)
	{
		if (!_config.HasSectionKey(section, key))
			_config.SetValue(section, key, value);
	}

	// For a reset: only the defaults come back, so keys no current build writes are dropped too.
	private void ClearSection(string section)
	{
		if (_config.HasSection(section))
			_config.EraseSection(section);
	}

	private Dictionary<string, Variant> LoadSection(string section)
	{
		Dictionary<string, Variant> result = new();
		if (!_config.HasSection(section))
			return result;

		foreach (string key in _config.GetSectionKeys(section))
			result[key] = _config.GetValue(section, key);

		return result;
	}

	private void SaveKey(string section, string key, Variant value)
	{
		_config.SetValue(section, key, value);
		_config.Save(SettingsFilePath);
	}
}
