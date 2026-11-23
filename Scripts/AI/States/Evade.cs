using Godot;

public partial class Evade : CombatState
{
    private float _evadeTimer = 0f;
    private const float MinEvadeTime = 2f;
    private const float MaxEvadeTime = 3.5f;
    private const float Throttle = 1.3f;

    public override void Enter()
    {
        _evadeTimer = (float)GD.RandRange(MinEvadeTime, MaxEvadeTime);
        if (Fighter == null) return;
        Fighter.TargetThrottle = Throttle;
        Fighter.SetLaserFiring(false);
    }

    public override void Exit()
    {
        Fighter?.HoldEvade();
    }

    public override void PhysicsUpdate(float delta)
    {
        if (Fighter == null || !Fighter.HasTarget()) return;

        // Flee check - even while evading, if health is critical, flee
        if (Fighter.ShouldFlee)
        {
            stateMachine.TransitionTo(nameof(Flee));
            return;
        }

        _evadeTimer -= delta;

        if (_evadeTimer <= 0f)
        {
            Reengage();
            return;
        }

        Fighter.EvadePlayer(delta);
    }
}
