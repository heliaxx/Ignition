using Godot;

public partial class ChunkedAsteroidField
{
    private const string BurstScenePath = "res://Scenes/Effects/AsteroidBurst.tscn";
    private const double BurstLifetime = 5.0;
    private PackedScene _burstScene;

    // Records an asteroid as destroyed so it stays gone across chunk reloads.
    public void MarkAsteroidDestroyed(ulong asteroidId)
    {
        _destroyedAsteroids.Add(asteroidId);
    }

    // Reports whether the damage killed the rock; the caller owns the destruction, so only
    // one machine decides it. Networked, that is the server.
    public bool DamageAsteroid(ulong asteroidId, int damage)
    {
        if (!AsteroidsDestroyable) return false;
        if (_destroyedAsteroids.Contains(asteroidId)) return false;

        if (!_asteroidHealth.TryGetValue(asteroidId, out int hp))
            hp = FullHealthOf(asteroidId);

        hp -= damage;

        if (hp > 0)
        {
            _asteroidHealth[asteroidId] = hp;
            return false;
        }

        _asteroidHealth.Remove(asteroidId);
        return true;
    }

    // Collision is rebuilt rather than switched off shape by shape: CreateCollisionBody skips
    // everything in _destroyedAsteroids, so the body cannot drift out of step with the record.
    // Safe to call for a rock whose chunk this machine has not built.
    public void DestroyAsteroid(ulong asteroidId)
    {
        MarkAsteroidDestroyed(asteroidId);

        if (_slots.TryGetValue(asteroidId, out AsteroidSlot slot)
            && _loadedChunks.TryGetValue(slot.Chunk, out ChunkData chunk)
            && chunk.CollisionBody != null)
        {
            chunk.CollisionBody.QueueFree();
            chunk.CollisionBody = null;
            CreateCollisionBody(chunk);
        }

        SpawnBurst(asteroidId);
        HideAsteroid(asteroidId);
    }

    // A flash and a cloud of dust. The effect is built for a rock of radius 1 and scaled to each individual one.
    private void SpawnBurst(ulong asteroidId)
    {
        if (!TryGetRock(asteroidId, out AsteroidInstance rock)) return;

        _burstScene ??= GD.Load<PackedScene>(BurstScenePath);
        var burst = _burstScene.Instantiate<Node3D>();
        AddChild(burst);
        burst.Position = rock.Position;
        burst.Scale = Vector3.One * rock.Scale * _meshRadii[rock.MeshVariant];
        
        foreach (Node child in burst.GetChildren())
            if (child is GpuParticles3D particles) particles.Restart();
        GetTree().CreateTimer(BurstLifetime).Timeout += () =>
        {
            if (IsInstanceValid(burst)) burst.QueueFree();
        };
    }

    private int FullHealthOf(ulong asteroidId)
    {
        if (!TryGetRock(asteroidId, out AsteroidInstance rock)) return AsteroidHP;
        float averageScale = (MinScale + MaxScale) * 0.5f;
        return Mathf.Max(1, Mathf.RoundToInt(AsteroidHP * rock.Scale / averageScale));
    }

    private bool TryGetRock(ulong asteroidId, out AsteroidInstance rock)
    {
        rock = default;
        if (!_slots.TryGetValue(asteroidId, out AsteroidSlot slot)) return false;
        if (!_loadedChunks.TryGetValue(slot.Chunk, out ChunkData chunk)) return false;
        int index = chunk.Asteroids.FindIndex(a => a.Id == asteroidId);
        if (index < 0) return false;
        rock = chunk.Asteroids[index];
        return true;
    }

    // Collapses the rock's instance in whichever chunk this machine built it into.
    private void HideAsteroid(ulong asteroidId)
    {
        if (!_slots.TryGetValue(asteroidId, out AsteroidSlot slot)) return;
        if (!_loadedChunks.TryGetValue(slot.Chunk, out ChunkData chunk)) return;

        if (chunk.MmiByVariant.TryGetValue(slot.MeshVariant, out var mmi))
        {
            var t = mmi.Multimesh.GetInstanceTransform(slot.VariantIndex);
            t.Basis = Basis.Identity.Scaled(Vector3.Zero);
            mmi.Multimesh.SetInstanceTransform(slot.VariantIndex, t);
        }
    }
}
