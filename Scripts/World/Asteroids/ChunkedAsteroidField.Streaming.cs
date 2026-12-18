using Godot;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;

public partial class ChunkedAsteroidField
{
    // Thread-safe queue: worker threads Enqueue, main thread TryDequeue
    private readonly ConcurrentQueue<ChunkBuildResult> _builtChunks = new();
    // Chunks currently being computed on a worker thread (main-thread only access)
    private readonly HashSet<Vector3I> _chunksBeingBuilt = new();
    // Built chunks waiting to be applied, re-prioritized by distance each frame
    private readonly List<ChunkBuildResult> _applyBuffer = new();

    private void UpdateChunks()
    {
        Vector3I playerChunk = _lastPlayerChunk;
        Vector3I loadCenter = GetLoadCenter();

        // Build the set of chunks that should be loaded: all coords within a spherical
        // radius of LoadRadius chunks around loadCenter, respecting optional Y clamping.
        HashSet<Vector3I> shouldBeLoaded = new();

        for (int x = -LoadRadius; x <= LoadRadius; x++)
        {
            for (int y = -LoadRadius; y <= LoadRadius; y++)
            {
                for (int z = -LoadRadius; z <= LoadRadius; z++)
                {
                    // Sphere check: skip corners of the cube that exceed LoadRadius
                    if (x * x + y * y + z * z <= LoadRadius * LoadRadius + 1)
                    {
                        int chunkY = loadCenter.Y + y;

                        // Vertical limits check: skip chunks exceeding upward/downward limits, if enabled
                        if (LimitUpward && chunkY > MaxChunksUp)
                            continue;
                        if (LimitDownward && chunkY < -MaxChunksDown)
                            continue;

                        shouldBeLoaded.Add(loadCenter + new Vector3I(x, y, z));
                    }
                }
            }
        }

        // Unload chunks that have gone beyond LoadRadius + UnloadBuffer from loadCenter.
        // Using loadCenter (not playerChunk) keeps unload consistent with the shifted load sphere.
        List<Vector3I> toUnload = new();
        int unloadDist = LoadRadius + UnloadBuffer;

        foreach (var kvp in _loadedChunks)
        {
            Vector3I diff = kvp.Key - loadCenter;
            if (Mathf.Abs(diff.X) > unloadDist ||
                Mathf.Abs(diff.Y) > unloadDist ||
                Mathf.Abs(diff.Z) > unloadDist)
            {
                toUnload.Add(kvp.Key);
            }
        }

        foreach (var coord in toUnload)
        {
            UnloadChunk(coord);
        }

        // Enqueue not-yet-loaded chunks, nearest first, so the area immediately
        // around the player always populates before distant chunks.
        // Skip chunks already being computed on a worker thread (_chunksBeingBuilt).
        _loadQueue.Clear();
        var pending = new List<Vector3I>();
        foreach (var coord in shouldBeLoaded)
        {
            if (!_loadedChunks.ContainsKey(coord) && !_chunksBeingBuilt.Contains(coord))
                pending.Add(coord);
        }
        pending.Sort((a, b) => ChunkDistanceSq(a, playerChunk).CompareTo(ChunkDistanceSq(b, playerChunk)));
        foreach (var coord in pending)
            _loadQueue.Enqueue(coord);

        DropFarCollisionBodies();
    }

    // Synchronous entry point used by _Ready for initial population.
    private void LoadChunk(Vector3I coord)
    {
        ApplyChunkData(ComputeChunkData(coord, new HashSet<ulong>(_destroyedAsteroids)));
    }

    // Load center, shifted ahead in the direction of travel (helps fast scenarios
    // like Rush). When LookAheadChunks > 0 the sphere is biased forward so the player
    // has more pre-loaded space in front and less behind.
    private Vector3I GetLoadCenter()
    {
        Vector3I lookAheadOffset = Vector3I.Zero;
        if (LookAheadChunks > 0 && _playerTravelDir.LengthSquared() > 0.1f)
        {
            lookAheadOffset = new Vector3I(
                Mathf.RoundToInt(_playerTravelDir.X * LookAheadChunks),
                Mathf.RoundToInt(_playerTravelDir.Y * LookAheadChunks),
                Mathf.RoundToInt(_playerTravelDir.Z * LookAheadChunks)
            );
        }
        return _lastPlayerChunk + lookAheadOffset;
    }

    // True if coord is still inside the unload-buffer zone around the current load center.
    private bool IsWithinLoadRange(Vector3I coord)
    {
        Vector3I diff = coord - GetLoadCenter();
        int d = LoadRadius + UnloadBuffer;
        return Mathf.Abs(diff.X) <= d && Mathf.Abs(diff.Y) <= d && Mathf.Abs(diff.Z) <= d;
    }

    private void UnloadChunk(Vector3I coord)
    {
        if (_loadedChunks.TryGetValue(coord, out var chunk))
        {
            foreach (var mmi in chunk.MultiMeshInstances)
                mmi?.QueueFree();

            chunk.CollisionBody?.QueueFree();
            if (chunk.Asteroids != null)
                foreach (var a in chunk.Asteroids)
                    _slots.Remove(a.Id);

            _loadedChunks.Remove(coord);
        }
    }

    private bool IsWithinCollisionRadius(Vector3I coord)
    {
        return ChunkDistanceSq(coord, _lastPlayerChunk) <= CollisionRadius * CollisionRadius;
    }

    private void DropFarCollisionBodies()
    {
        foreach (var kvp in _loadedChunks)
        {
            var chunk = kvp.Value;
            if (chunk.CollisionBody != null && !IsWithinCollisionRadius(kvp.Key))
            {
                chunk.CollisionBody.QueueFree();
                chunk.CollisionBody = null;
            }
        }
    }

    // Chunk offsets within CollisionRadius, nearest first.
    private Vector3I[] MakeCollisionOffsets()
    {
        var offsets = new List<Vector3I>();
        for (int x = -CollisionRadius; x <= CollisionRadius; x++)
        {
            for (int y = -CollisionRadius; y <= CollisionRadius; y++)
            {
                for (int z = -CollisionRadius; z <= CollisionRadius; z++)
                {
                    var offset = new Vector3I(x, y, z);
                    if (ChunkDistanceSq(offset, Vector3I.Zero) <= CollisionRadius * CollisionRadius)
                        offsets.Add(offset);
                }
            }
        }
        offsets.Sort((a, b) => ChunkDistanceSq(a, Vector3I.Zero).CompareTo(ChunkDistanceSq(b, Vector3I.Zero)));
        return offsets.ToArray();
    }

    // Build collision bodies for up to "budget" number of chunks nearest the player that don't already have one.
    private void BuildCollisionBodies(int budget)
    {
        foreach (Vector3I offset in _collisionOffsets)
        {
            if (budget == 0) return;
            if (!_loadedChunks.TryGetValue(_lastPlayerChunk + offset, out var chunk)) continue;
            if (chunk.CollisionBody != null) continue;

            CreateCollisionBody(chunk);
            budget--;
        }
    }

    // Per frame: apply up to AsyncApplyPerFrame finished chunks from the worker
    // queue, then dispatch the remaining queued coords to background tasks.
    private void ProcessChunkQueue()
    {
        // Collect finished builds into the apply buffer. Coords stay in
        // _chunksBeingBuilt until applied or discarded so they aren't re-dispatched.
        while (_builtChunks.TryDequeue(out var built))
            _applyBuffer.Add(built);

        // Drop chunks that got loaded by another path or fell out of range.
        _applyBuffer.RemoveAll(r =>
        {
            if (_loadedChunks.ContainsKey(r.Coord) || !IsWithinLoadRange(r.Coord))
            {
                _chunksBeingBuilt.Remove(r.Coord);
                return true;
            }
            return false;
        });

        // Apply the chunks nearest the (forward-shifted) load center first, so the
        // corridor ahead of the player populates before the wake behind them.
        // Applying is just node creation; the heavy sampling already ran off-thread.
        Vector3I center = GetLoadCenter();
        _applyBuffer.Sort((a, b) => ChunkDistanceSq(a.Coord, center).CompareTo(ChunkDistanceSq(b.Coord, center)));

        int applyCount = Mathf.Min(AsyncApplyPerFrame, _applyBuffer.Count);
        for (int i = 0; i < applyCount; i++)
        {
            var result = _applyBuffer[i];
            _chunksBeingBuilt.Remove(result.Coord);
            ApplyChunkData(result);
        }
        _applyBuffer.RemoveRange(0, applyCount);

        // Dispatch pending coords to worker threads. The workers only read the snapshot, so
        // one copy serves every chunk sent out this frame.
        if (_loadQueue.Count == 0) return;
        var destroyedSnap = new HashSet<ulong>(_destroyedAsteroids);
        while (_loadQueue.Count > 0)
        {
            var coord = _loadQueue.Dequeue();
            if (_loadedChunks.ContainsKey(coord) || _chunksBeingBuilt.Contains(coord))
                continue;

            _chunksBeingBuilt.Add(coord);

            Task.Run(() =>
            {
                var built = ComputeChunkData(coord, destroyedSnap);
                _builtChunks.Enqueue(built);
            });
        }
    }
}
