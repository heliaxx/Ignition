using Godot;

public partial class ConfigFileHandler
{
	public void SaveRushHighScore(long score)
	{
		SaveKey("scores", "rush_high_score", score);
	}

	public long LoadRushHighScore()
	{
		if (_config.HasSectionKey("scores", "rush_high_score"))
			return _config.GetValue("scores", "rush_high_score").AsInt64();
		return 0;
	}

	public void SaveWaveHighScore(long score)
	{
		SaveKey("scores", "wave_high_score", score);
	}

	public long LoadWaveHighScore()
	{
		if (_config.HasSectionKey("scores", "wave_high_score"))
			return _config.GetValue("scores", "wave_high_score").AsInt64();
		return 0;
	}

	public void SaveSkirmishBestTime(double seconds)
	{
		SaveKey("scores", "skirmish_best_time", seconds);
	}

	public double LoadSkirmishBestTime()
	{
		if (_config.HasSectionKey("scores", "skirmish_best_time"))
			return _config.GetValue("scores", "skirmish_best_time").AsDouble();
		return 0;
	}
}
