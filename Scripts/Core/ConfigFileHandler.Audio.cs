using Godot;
using System.Collections.Generic;

public partial class ConfigFileHandler
{
	private const float DefaultGeneralVolume = 0.4f;
	private const float DefaultMusicVolume   = 0.2f;
	private const float DefaultSfxVolume     = 0.4f;

	public void SaveAudioSettings(string key, Variant value)
	{
		SaveKey("audio", key, value);
	}

	public Dictionary<string, Variant> LoadAudioSettings()
	{
		return LoadSection("audio");
	}

	public void ResetAudioSettings()
	{
		_config.SetValue("audio", "general_volume", DefaultGeneralVolume);
		_config.SetValue("audio", "music_volume",   DefaultMusicVolume);
		_config.SetValue("audio", "sfx_volume",     DefaultSfxVolume);
		_config.Save(SETTINGS_FILE_PATH);
	}

	private void EnsureAudioDefaults()
	{
		bool changed = false;
		void Ensure(string key, Variant value)
		{
			if (_config.HasSectionKey("audio", key)) return;
			_config.SetValue("audio", key, value);
			changed = true;
		}
		Ensure("general_volume", DefaultGeneralVolume);
		Ensure("music_volume",   DefaultMusicVolume);
		Ensure("sfx_volume",     DefaultSfxVolume);
		if (changed) _config.Save(SETTINGS_FILE_PATH);
	}
}
