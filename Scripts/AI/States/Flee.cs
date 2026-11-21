using Godot;

// Breaks off to open the distance, then comes back
public partial class Flee : CombatState
{
    private float _fleeTimer = 0f;
    private const float MinFleeTime = 3f;
    private const float MaxFleeTime = 5f;
    private const float Throttle = 1.4f;

    public override void Enter()
    {
        _fleeTimer = (float)GD.RandRange(MinFleeTime, MaxFleeTime);
        if (Fighter == null) return;
        Fighter.HasFled = true;
        Fighter.TargetThrottle = Throttle;
        Fighter.SetLaserFiring(false);
    }

    public override void PhysicsUpdate(float delta)
    {
        if (Fighter == null || !Fighter.HasTarget()) return;

        _fleeTimer -= delta;
        if (_fleeTimer <= 0f)
        {
            Reengage();
            return;
        }

        Fighter.EvadePlayer(delta);
    }
}
