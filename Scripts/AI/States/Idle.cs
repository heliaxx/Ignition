using Godot;

public partial class Idle : CombatState
{
    [Export] public float MaxWanderRadius = 1000f;

    private float _detectionRangeSquared;
    private float _maxWanderRadiusSquared;
    private ReturnToCenter _returnToCenter;
    private const float Throttle = 0.6f;

    public override void Enter()
    {
        if (Fighter != null) Fighter.TargetThrottle = Throttle;
        float range = Fighter?.DetectionRange ?? 600f;
        _detectionRangeSquared = range * range;
        _maxWanderRadiusSquared = MaxWanderRadius * MaxWanderRadius;
        _returnToCenter = stateMachine.GetNodeOrNull<ReturnToCenter>(nameof(ReturnToCenter));
        Fighter?.SetLaserFiring(false);
    }

    public override void PhysicsUpdate(float delta)
    {
        if (Fighter == null || !Fighter.HasTarget()) return;

        Fighter.Wander(delta);

        // A hit from beyond detection range engages it too, coming at the shooter rather than dodging.
        if (Fighter.TookRecentDamage)
        {
            Fighter.HoldEvade();
            stateMachine.TransitionTo(nameof(Pursue));
            return;
        }

        if (_returnToCenter != null)
        {
            float distSquared = Fighter.GlobalPosition.DistanceSquaredTo(_returnToCenter.CenterPoint);
            if (distSquared > _maxWanderRadiusSquared)
            {
                stateMachine.TransitionTo(nameof(ReturnToCenter));
                return;
            }
        }

        if (Fighter.DistanceSquaredToPlayer() < _detectionRangeSquared)
            stateMachine.TransitionTo(nameof(Pursue));
    }
}
