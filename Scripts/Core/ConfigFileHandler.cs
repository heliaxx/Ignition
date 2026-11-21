using Godot;
using System.Collections.Generic;

public partial class ConfigFileHandler : Node
{
	private ConfigFile _config = new ConfigFile();
	private const string SETTINGS_FILE_PATH = "user://settings.ini";

	public static ConfigFileHandler Instance;

	public override void _Ready()
	{
		if (!FileAccess.FileExists(SETTINGS_FILE_PATH))
		{
			SetDefaultKeybindings();
			SetDefaultVideoSettings();
			SetDefaultAudioSettings();
			SetDefaultControlSettings();
			_config.Save(SETTINGS_FILE_PATH);
		}
		else
		{
			_config.Load(SETTINGS_FILE_PATH);
		}

		EnsureVideoDefaults();
		EnsureAudioDefaults();
		EnsureControlDefaults();
		Instance = this;
		GetTree().NodeAdded += OnNodeAdded;
		ApplyVideoSettings();
		ApplyKeybindings();
	}

	private void SetDefaultKeybindings()
	{
		foreach (var kvp in DefaultKeybindings)
			_config.SetValue("keybinding", kvp.Key, kvp.Value);
	}

	private void SetDefaultVideoSettings()
	{
		_config.SetValue("video", "fps",             DefaultFps);
		_config.SetValue("video", "mode",            DefaultMode);
		_config.SetValue("video", "vsync",           DefaultVsync);
		_config.SetValue("video", "fxaa",            DefaultFxaa);
		_config.SetValue("video", "taa",             DefaultTaa);
		_config.SetValue("video", "msaa",            DefaultMsaa);
		_config.SetValue("video", "resolution",      DefaultResolution);
		_config.SetValue("video", "render_scale",    DefaultRenderScale);
		_config.SetValue("video", "upscaler",        DefaultUpscaler);
		_config.SetValue("video", "show_fps_meter",  DefaultShowFpsMeter);
		_config.SetValue("video", "show_ship_model", DefaultShowShipModel);
		_config.SetValue("video", "cockpit_fov",     DefaultCockpitFov);
		_config.SetValue("video", "ssao",            DefaultSsao);
		_config.SetValue("video", "volumetric_fog",  DefaultVolumetricFog);
	}

	private void SetDefaultAudioSettings()
	{
		_config.SetValue("audio", "general_volume", DefaultGeneralVolume);
		_config.SetValue("audio", "music_volume",   DefaultMusicVolume);
		_config.SetValue("audio", "sfx_volume",     DefaultSfxVolume);
	}

	private void SetDefaultControlSettings()
	{
		_config.SetValue("controls", "relative_mouse",    DefaultRelativeMouse);
		_config.SetValue("controls", "aim_sensitivity",   DefaultAimSensitivity);
		_config.SetValue("controls", "aim_power_curve",   DefaultAimPowerCurve);
		_config.SetValue("controls", "aim_deadzone",      DefaultAimDeadzone);
		_config.SetValue("controls", "auto_center_speed", DefaultAutoCenterSpeed);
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
		_config.Save(SETTINGS_FILE_PATH);
	}
}
