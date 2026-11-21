// What kind of damage a hit does, carried with every hit so shields and hull can eventually treat the
// kinds differently. For now every kind counts the same, except that nothing stops a self-destruct.
public enum DamageType
{
	Kinetic,
	Thermal,
	Explosive,
	Collision,
	SelfDestruct,
}
