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
		ClearSection("audio");
		EnsureAudioDefaults();
		_config.Save(SettingsFilePath);
	}

	private void EnsureAudioDefaults()
	{
		AddMissing("audio", "general_volume", DefaultGeneralVolume);
		AddMissing("audio", "music_volume", DefaultMusicVolume);
		AddMissing("audio", "sfx_volume", DefaultSfxVolume);
	}
}
