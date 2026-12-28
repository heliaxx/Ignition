using Godot;
using System;
using System.Collections.Generic;

public partial class ChunkedAsteroidField
{
    // The worker thread builds the chunk data, then the main thread creates Godot nodes from it.
    // The worker does not touch any Godot objects.
    private ChunkBuildResult ComputeChunkData(Vector3I coord, HashSet<ulong> destroyedSnapshot)
    {
        ulong chunkSeed = GenerateChunkSeed(coord);
        Vector3 regionSize = new Vector3(ChunkSize, ChunkSize, ChunkSize);
        var points = PoissonDiskSampler.GeneratePoints(regionSize, MinSpacing, chunkSeed);

        // Use System.Random (thread-safe) seeded deterministically from the chunk seed
        var rng = new Random((int)(chunkSeed ^ (chunkSeed >> 32)));

        List<AsteroidInstance> asteroids = new();
        Vector3 chunkOrigin = ChunkToWorld(coord);
        float radiusSq = SpawnExclusionRadius * SpawnExclusionRadius;
        int meshCount = _asteroidMeshes.Length;

        foreach (var localPos in points)
        {
            // Drawn for every point, kept or not, so skipping one cannot shift the rest.
            var rotation = new Vector3(
                (float)(rng.NextDouble() * Mathf.Tau),
                (float)(rng.NextDouble() * Mathf.Tau),
                (float)(rng.NextDouble() * Mathf.Tau)
            );
            float scale = MinScale + (float)(rng.NextDouble() * (MaxScale - MinScale));
            int meshVariant = meshCount > 0 ? rng.Next(0, meshCount) : 0;

            ulong asteroidId = GenerateAsteroidId(coord, localPos);
            if (destroyedSnapshot.Contains(asteroidId)) continue;

            Vector3 pos = chunkOrigin + localPos - regionSize * 0.5f; // field-local

            bool cleared = false;
            foreach (var cp in _clearancePoints)
            {
                if (pos.DistanceSquaredTo(cp) < radiusSq) { cleared = true; break; }
            }
            if (cleared) continue;

            float rockRadius = meshCount > 0 ? scale * _meshRadii[meshVariant] : 0f;
            if (TouchesClearanceBox(pos, rockRadius)) continue;

            asteroids.Add(new AsteroidInstance
            {
                Id          = asteroidId,
                Position    = pos,
                Rotation    = rotation,
                Scale       = scale,
                MeshVariant = meshVariant
            });
        }

        // Pre-compute Transform3D for each asteroid so ApplyChunkData only creates Godot nodes
        var transformsByVariant = new Dictionary<int, List<Transform3D>>();
        foreach (var a in asteroids)
        {
            if (!transformsByVariant.TryGetValue(a.MeshVariant, out var list))
                transformsByVariant[a.MeshVariant] = list = new List<Transform3D>();

            var localPos2 = a.Position - chunkOrigin;
            list.Add(new Transform3D(MakeBasis(a.Rotation, a.Scale), localPos2));
        }

        return new ChunkBuildResult
        {
            Coord              = coord,
            Asteroids          = asteroids,
            TransformsByVariant = transformsByVariant
        };
    }

    // Must run on the main thread — creates Godot nodes and calls AddChild.
    private void ApplyChunkData(ChunkBuildResult result)
    {
        var coord       = result.Coord;
        var asteroids   = result.Asteroids;
        Vector3 chunkOrigin = ChunkToWorld(coord);

        List<MultiMeshInstance3D> mmis = new();
        var mmiByVariant    = new Dictionary<int, MultiMeshInstance3D>();

        if (_asteroidMeshes.Length > 0 && asteroids.Count > 0)
        {
            for (int meshIndex = 0; meshIndex < _asteroidMeshes.Length; meshIndex++)
            {
                if (_asteroidMeshes[meshIndex] == null) continue;
                if (!result.TransformsByVariant.TryGetValue(meshIndex, out var transforms)) continue;
                if (transforms.Count == 0) continue;

                var multiMesh = new MultiMesh();
                multiMesh.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
                multiMesh.Mesh            = _asteroidMeshes[meshIndex];
                multiMesh.InstanceCount   = transforms.Count;

                for (int i = 0; i < transforms.Count; i++)
                    multiMesh.SetInstanceTransform(i, transforms[i]);

                var mmi = new MultiMeshInstance3D();
                mmi.Multimesh  = multiMesh;
                mmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
                mmi.LodBias    = LodBias;
                mmi.Position   = chunkOrigin;

                if (_asteroidMaterials != null && meshIndex < _asteroidMaterials.Length)
                    mmi.MaterialOverride = _asteroidMaterials[meshIndex];

                AddChild(mmi);
                mmis.Add(mmi);
                mmiByVariant[meshIndex] = mmi;
            }
        }

        var chunkData = new ChunkData
        {
            MultiMeshInstances = mmis,
            MmiByVariant       = mmiByVariant,
            Asteroids          = asteroids,
            CollisionBody      = null
        };

        var variantCounts = new int[Mathf.Max(_asteroidMeshes.Length, 1)];
        foreach (var a in asteroids)
        {
            int variantIndex = (a.MeshVariant >= 0 && a.MeshVariant < variantCounts.Length)
                ? variantCounts[a.MeshVariant]++
                : 0;
            _slots[a.Id] = new AsteroidSlot
            {
                Chunk = coord,
                MeshVariant = a.MeshVariant,
                VariantIndex = variantIndex,
            };
        }

        _loadedChunks[coord] = chunkData;

        // Destroyed since the build was dispatched, so the worker's snapshot missed it and it
        // is still in the mesh. CreateCollisionBody skips it either way.
        foreach (var a in asteroids)
            if (_destroyedAsteroids.Contains(a.Id))
                HideAsteroid(a.Id);
    }

    // Field-local, so an origin shift moves the field and the points together.
    private void SnapshotClearancePoints()
    {
        var points = new List<Vector3> { ToLocal(_player.GlobalPosition) };
        var boxes = new List<Aabb>();

        if (SpawnExclusionZones != null)
        {
            foreach (var zone in SpawnExclusionZones)
            {
                if (zone == null) continue;
                points.Add(ToLocal(zone.GlobalPosition));
                AddMeshBoxes(zone, boxes);
            }
        }

        _clearancePoints = points.ToArray();
        _clearanceBoxes = boxes.ToArray();
    }

    // A station spans past SpawnExclusionRadius, so each of its meshes
    // keeps rocks out of its own bounding box.
    private void AddMeshBoxes(Node node, List<Aabb> boxes)
    {
        if (node is MeshInstance3D mesh)
        {
            Transform3D meshToField = GlobalTransform.AffineInverse() * mesh.GlobalTransform;
            boxes.Add(meshToField * mesh.GetAabb());
        }

        foreach (Node child in node.GetChildren())
            AddMeshBoxes(child, boxes);
    }

    private bool TouchesClearanceBox(Vector3 pos, float rockRadius)
    {
        foreach (var box in _clearanceBoxes)
        {
            if (box.Grow(rockRadius).HasPoint(pos))
                return true;
        }
        return false;
    }

    // 21 bits per axis: ±1M chunks, far past anything reachable.
    private const ulong AxisMask = 0x1FFFFF;

    private ulong GenerateChunkSeed(Vector3I coord)
    {
        // Axes occupy disjoint bit ranges: two chunks sharing a seed would hold identical
        // rocks under identical ids.
        unchecked
        {
            ulong hash = (ulong)WorldSeed;
            hash ^= ((ulong)coord.X & AxisMask)
                  | (((ulong)coord.Y & AxisMask) << 21)
                  | (((ulong)coord.Z & AxisMask) << 42);

            // MurmurHash3 finalizer: avalanches the packed axes across all 64 bits.
            hash ^= hash >> 33;
            hash *= 0xff51afd7ed558ccdUL;
            hash ^= hash >> 33;
            hash *= 0xc4ceb9fe1a85ec53UL;
            hash ^= hash >> 33;
            return hash;
        }
    }

    private ulong GenerateAsteroidId(Vector3I chunk, Vector3 localPos)
    {
        // Create unique ID for persistence tracking
        unchecked
        {
            ulong id = GenerateChunkSeed(chunk);
            id ^= (ulong)(localPos.X * 12345.67f).GetHashCode();
            id ^= (ulong)(localPos.Y * 98765.43f).GetHashCode() << 16;
            id ^= (ulong)(localPos.Z * 54321.09f).GetHashCode() << 32;
            return id;
        }
    }

    // Builds a StaticBody3D with one shape per live asteroid in the chunk.
    // No-op if the chunk already has a collision body.
    private void CreateCollisionBody(ChunkData chunk)
    {
        if (_collisionShapes == null || _collisionShapes.Length == 0) return;
        if (chunk.CollisionBody != null) return;

        var collisionBody = new AsteroidBody { Field = this };

        foreach (var a in chunk.Asteroids)
        {
            // No collision shape needed for already-destroyed asteroids
            if (_destroyedAsteroids.Contains(a.Id))
                continue;

            Shape3D shape = null;
            if (a.MeshVariant >= 0 && a.MeshVariant < _collisionShapes.Length)
                shape = _collisionShapes[a.MeshVariant];
            if (shape == null && _collisionShapes.Length > 0)
                shape = _collisionShapes[0];
            if (shape == null)
                continue;

            var collisionShape = new CollisionShape3D();
            collisionShape.Shape = shape;
            collisionShape.Position = a.Position;
            collisionShape.Basis = MakeBasis(a.Rotation, 1f);
            collisionShape.Scale = new Vector3(a.Scale, a.Scale, a.Scale);
            collisionShape.SetMeta(AsteroidBody.IdMeta, (long)a.Id);
            collisionBody.AddChild(collisionShape);
        }

        // Add after all shapes - single physics-server notification
        AddChild(collisionBody);
        chunk.CollisionBody = collisionBody;
    }
}
