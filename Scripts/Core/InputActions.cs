using Godot;

// Input action names read every frame or on every input event. Kept as StringNames because
// passing a plain string to Input creates a new StringName on each call, filing up GC.
public static class InputActions
{
	public static readonly StringName ThrustForward = "thrust_forward";
	public static readonly StringName ThrustBackward = "thrust_backward";
	public static readonly StringName StrafeLeft = "strafe_left";
	public static readonly StringName StrafeRight = "strafe_right";
	public static readonly StringName StrafeUp = "strafe_up";
	public static readonly StringName StrafeDown = "strafe_down";
	public static readonly StringName RollLeft = "roll_left";
	public static readonly StringName RollRight = "roll_right";
	public static readonly StringName YawLeft = "yaw_left";
	public static readonly StringName YawRight = "yaw_right";
	public static readonly StringName PitchUp = "pitch_up";
	public static readonly StringName PitchDown = "pitch_down";
	public static readonly StringName Stop = "stop";
	public static readonly StringName Boost = "boost";
	public static readonly StringName PrimaryFire = "primary_fire";
	public static readonly StringName SecondaryFire = "secondary_fire";
	public static readonly StringName FlightAssist = "flight_assist";
	public static readonly StringName PowerFillSystems = "power_fill_systems";
	public static readonly StringName PowerFillEngines = "power_fill_engines";
	public static readonly StringName PowerFillWeapons = "power_fill_weapons";
	public static readonly StringName PowerBalance = "power_balance";
	public static readonly StringName Light = "light";
	public static readonly StringName CameraSwitch = "camera_switch";
	public static readonly StringName RelativeMouse = "relative_mouse";
	public static readonly StringName TargetCycle = "target_cycle";
	public static readonly StringName TargetCycleAll = "target_cycle_all";
	public static readonly StringName FreeLook = "free_look";
	public static readonly StringName Scoreboard = "scoreboard";
	public static readonly StringName ChatAll = "chat_all";
	public static readonly StringName ChatTeam = "chat_team";
	public static readonly StringName Menu = "menu";
}
