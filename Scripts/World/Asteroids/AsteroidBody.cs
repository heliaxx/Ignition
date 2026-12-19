using Godot;

public partial class AsteroidBody : StaticBody3D, IDamageable
{
	// Set on each rock's CollisionShape3D: one body holds every rock in a chunk, so the shape
	// a hit lands on is what says which rock it was.
	public static readonly StringName IdMeta = "asteroid_id";

	public ChunkedAsteroidField Field { get; set; }

	// Which rock a hit shape belongs to; 0 when the shape carries no asteroid.
	public static ulong IdOf(CollisionShape3D hitShape)
	{
		if (hitShape == null || !hitShape.HasMeta(IdMeta)) return 0UL;
		return (ulong)(long)hitShape.GetMeta(IdMeta);
	}

	// The shape a ray or contact struck, from the index the physics engine reports. Null for
	// anything but a static body, which is what an asteroid chunk is.
	public static CollisionShape3D HitShape(GodotObject collider, long shapeIndex)
	{
		if (collider is not StaticBody3D body) return null;

		uint owner = body.ShapeFindOwner((int)shapeIndex);
		return body.ShapeOwnerGetOwner(owner) as CollisionShape3D;
	}

	public void TakeDamage(float amount, CollisionShape3D hitShape = null, Node3D source = null)
	{
		ulong asteroidId = IdOf(hitShape);
		if (Field == null || asteroidId == 0UL) return;

		if (Field.DamageAsteroid(asteroidId, (int)amount))
			Field.DestroyAsteroid(asteroidId);
	}
}
