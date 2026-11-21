using Godot;
using System;

public partial class Audio : Control
{
    private Slider _generalVolumeSlider;
    private Slider _musicVolumeSlider;
    private Slider _sfxVolumeSlider;
    private Label _generalVolumeValue;
    private Label _musicVolumeValue;
    private Label _sfxVolumeValue;

    public override void _Ready()
    {
        _generalVolumeSlider = GetNode<Slider>("%VolGeneralSlider");
        _musicVolumeSlider = GetNode<Slider>("%VolMusicSlider");
        _sfxVolumeSlider = GetNode<Slider>("%VolSFXSlider");
        _generalVolumeValue = GetNode<Label>("%VolGeneralValue");
        _musicVolumeValue = GetNode<Label>("%VolMusicValue");
        _sfxVolumeValue = GetNode<Label>("%VolSFXValue");

        LoadSettingsIntoUi();

        _generalVolumeSlider.ValueChanged += value => OnVolumeChanged("general_volume", value);
        _musicVolumeSlider.ValueChanged += value => OnVolumeChanged("music_volume", value);
        _sfxVolumeSlider.ValueChanged += value => OnVolumeChanged("sfx_volume", value);

        MenuUtils.AttachButtonSounds(this);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed("menu"))
        {
            GetViewport().SetInputAsHandled();
            _on_back_btn_pressed();
        }
    }

    private void LoadSettingsIntoUi()
    {
        var audioSettings = ConfigFileHandler.Instance.LoadAudioSettings();

        if (audioSettings.TryGetValue("general_volume", out Variant generalVol))
            _generalVolumeSlider.Value = Math.Min(generalVol.As<float>(), 1.0f) * 100.0f;
        if (audioSettings.TryGetValue("music_volume", out Variant musicVol))
            _musicVolumeSlider.Value = Math.Min(musicVol.As<float>(), 1.0f) * 100.0f;
        if (audioSettings.TryGetValue("sfx_volume", out Variant sfxVol))
            _sfxVolumeSlider.Value = Math.Min(sfxVol.As<float>(), 1.0f) * 100.0f;
        ShowVolumes();
    }

    private void ShowVolumes()
    {
        _generalVolumeValue.Text = $"{_generalVolumeSlider.Value:0}%";
        _musicVolumeValue.Text = $"{_musicVolumeSlider.Value:0}%";
        _sfxVolumeValue.Text = $"{_sfxVolumeSlider.Value:0}%";
    }

    private void OnVolumeChanged(string key, double sliderValue)
    {
        ConfigFileHandler.Instance.SaveAudioSettings(key, (float)(sliderValue / 100.0));
        EventBus.EmitAudioSettingsChanged();
        ShowVolumes();
    }

    private void _on_back_btn_pressed()
    {
        GetParent<OptionsMenu>().Close();
    }

    private void _on_reset_btn_pressed()
    {
        ConfigFileHandler.Instance.ResetAudioSettings();
        LoadSettingsIntoUi();
        EventBus.EmitAudioSettingsChanged();
    }
}
