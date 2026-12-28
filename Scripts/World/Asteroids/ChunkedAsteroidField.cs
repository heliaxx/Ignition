using Godot;
using System;
using System.Collections.Generic;

// Streaming asteroid field built from Poisson-disk-sampled chunks, instanced
// on the GPU via MultiMeshInstance3D.
public partial class ChunkedAsteroidField : Node3D
{
    private static readonly string[] AsteroidScenePaths =
    {
        "res://Scenes/World/Asteroids/AsteroidA.tscn",
        "res://Scenes/World/Asteroids/AsteroidB.tscn"
    };

    [ExportGroup("Chunk Settings")]
    [Export]
    public float ChunkSize = 800f;

    [Export]
    public int LoadRadius = 10; // Chunks loaded around player in each direction

    [Export]
    public int UnloadBuffer = 1; // Extra distance before unloading

    [Export]
    public int CollisionRadius = 5; // Radius of chunks with collision shapes (should be <= LoadRadius)

    [ExportSubgroup("Vertical Limits")]
    [Export]
    public bool LimitUpward = false; // Limit chunk generation above Y=0

    [Export]
    public int MaxChunksUp = 2; // Max chunks above Y=0 (if LimitUpward is true)

    [Export]
    public bool LimitDownward = false; // Limit chunk generation below Y=0

    [Export]
    public int MaxChunksDown = 2; // Max chunks below Y=0 (if LimitDownward is true)

    [ExportGroup("Asteroid Settings")]
    [Export(PropertyHint.Range, "25,2000,25")]
    public float MinSpacing = 400f; // Minimum distance between asteroids for Poisson sampling

    [Export(PropertyHint.Range, "5,200,5")]
    public float MinScale = 25f; // Minimum asteroid scale

    [Export(PropertyHint.Range, "5,200,5")]
    public float MaxScale = 50f; // Maximum asteroid scale

    [Export]
    public bool AsteroidsDestroyable = true;

    [Export(PropertyHint.Range, "10,500,10")]
    public int AsteroidHP = 30; // for an average-sized asteroid. Scaled linearly with individual size

    [ExportGroup("Spawn Clearance")]
    [Export]
    public Node3D[] SpawnExclusionZones; // Asteroids will not spawn within SpawnExclusionRadius of these nodes, or touching their meshes

    [Export]
    public float SpawnExclusionRadius = 200f; // Minimum spawn distance from exclusion zones

    [ExportGroup("Performance")]
    [Export(PropertyHint.Range, "0.0,50.0,1.0")]
    public float LodBias = 15.0f; // Higher = more detail at distance

    [Export]
    public long WorldSeed = 0;

    [Export(PropertyHint.Range, "0,10,1")]
    public int LookAheadChunks = 3; // Shift load center N chunks ahead in travel direction (helps fast-moving scenarios like Rush)

    [Export(PropertyHint.Range, "1,32,1")]
    public int AsyncApplyPerFrame = 6; // Max pre-computed chunks applied to scene per frame (higher = faster fill, more CPU on apply)

    private Mesh[] _asteroidMeshes;
    private Material[] _asteroidMaterials;
    private Shape3D[] _collisionShapes;
    private float[] _meshRadii; // rough radius per variant at scale 1

    // Loaded chunks: key = chunk coordinate hash
    private Dictionary<Vector3I, ChunkData> _loadedChunks = new();

    // Queue of chunk coords waiting to be loaded (processed gradually in _Process)
    private Queue<Vector3I> _loadQueue = new();

    // Destroyed asteroids: persisted across chunk reloads
    private HashSet<ulong> _destroyedAsteroids = new();

    // Current HP per asteroid (only tracked while above 0 and below max)
    private Dictionary<ulong, int> _asteroidHealth = new();
    // Where a rock sits in the chunk this machine built for it. Per-machine: a chunk drops
    // rocks already destroyed when it was built, so the index differs between machines.
    private struct AsteroidSlot
    {
        public Vector3I Chunk;
        public int MeshVariant;
        public int VariantIndex;
    }

    private readonly Dictionary<ulong, AsteroidSlot> _slots = new();

    private Node3D _player;
    private Vector3I _lastPlayerChunk;

    private const int CollisionBuildsPerFrame = 2;
    private Vector3I[] _collisionOffsets;

    // Field-local points kept clear of asteroids, captured once in _Ready: a clearance point
    // that moved would re-roll a chunk every time it reloaded.
    private Vector3[] _clearancePoints = Array.Empty<Vector3>();
    private Aabb[] _clearanceBoxes = Array.Empty<Aabb>(); // field-local mesh bounds of the exclusion zones

    // Forward look-ahead: smoothed travel direction tracked from per-frame position delta
    private Vector3 _playerTravelDir = Vector3.Zero;
    private Vector3 _playerPrevPos;

    private class ChunkData
    {
        public List<MultiMeshInstance3D> MultiMeshInstances = new();
        public Dictionary<int, MultiMeshInstance3D> MmiByVariant = new();
        public List<AsteroidInstance> Asteroids;
        public AsteroidBody CollisionBody;
    }

    private struct AsteroidInstance
    {
        public ulong Id;
        public Vector3 Position;
        public Vector3 Rotation;
        public float Scale;
        public int MeshVariant;
    }

    // Pre-computed chunk data produced on a worker thread, applied on the main thread.
    private class ChunkBuildResult
    {
        public Vector3I Coord;
        public List<AsteroidInstance> Asteroids;
        // Per mesh-variant: ordered list of pre-computed instance transforms
        public Dictionary<int, List<Transform3D>> TransformsByVariant;
    }

    public override void _Ready()
    {
        if (WorldSeed == 0)
        {
            GD.Randomize();
            WorldSeed = (long)((ulong)GD.Randi() << 32 | GD.Randi());
        }
        
        AddToGroup("asteroid_field");
        LoadAsteroidMeshes();

        _player = GetTree().GetFirstNodeInGroup("Player") as Node3D;
        if (_player == null)
        {
            GD.PrintErr("ChunkedAsteroidField: No player found in 'Player' group");
            return;
        }

        _lastPlayerChunk = WorldToChunk(_player.GlobalPosition);
        _playerPrevPos = _player.GlobalPosition;
        _collisionOffsets = MakeCollisionOffsets();
        SnapshotClearancePoints();
        UpdateChunks();

        // Pre-load all initial chunks synchronously so the level starts fully populated
        while (_loadQueue.Count > 0)
        {
            var coord = _loadQueue.Dequeue();
            if (!_loadedChunks.ContainsKey(coord))
                LoadChunk(coord);
        }
        BuildCollisionBodies(int.MaxValue);
    }

    public override void _Process(double delta)
    {
        if (_player == null) return;

        // Track smoothed travel direction from position delta (no Godot velocity access needed).
        // Cap at ChunkSize to ignore large jumps caused by floating-point origin rebasing
        // (BaseLevel._Process runs before children, so an origin shift produces a huge
        // apparent delta of ~OriginShiftThreshold in this same frame).
        Vector3 posDelta = _player.GlobalPosition - _playerPrevPos;
        float deltaSq = posDelta.LengthSquared();
        if (deltaSq > 1f && deltaSq < ChunkSize * ChunkSize)
            _playerTravelDir = posDelta.Normalized();
        _playerPrevPos = _player.GlobalPosition;

        Vector3I currentChunk = WorldToChunk(_player.GlobalPosition);

        // Only update when player crosses chunk boundary
        if (currentChunk != _lastPlayerChunk)
        {
            _lastPlayerChunk = currentChunk;
            UpdateChunks();
        }

        // Gradually load queued chunks to avoid frame spikes
        ProcessChunkQueue();
        BuildCollisionBodies(CollisionBuildsPerFrame);
    }

    private void LoadAsteroidMeshes()
    {
        var meshes = new List<Mesh>();
        var materials = new List<Material>();
        var collisionShapes = new List<Shape3D>();
        var meshRadii = new List<float>();

        foreach (var scenePath in AsteroidScenePaths)
        {
            var asteroidScene = GD.Load<PackedScene>(scenePath);
            if (asteroidScene == null)
            {
                GD.PrintErr($"ChunkedAsteroidField: Could not load asteroid scene '{scenePath}'");
                continue;
            }

            var instance = asteroidScene.Instantiate<Node3D>();
            var meshInstance = FindMeshInstance(instance);

            if (meshInstance?.Mesh != null)
            {
                meshes.Add(meshInstance.Mesh);
                Aabb aabb = meshInstance.Mesh.GetAabb();
                // Largest half-extent: the rocks are roundish, so the box corner would overstate them.
                meshRadii.Add(aabb.GetLongestAxisSize() * 0.5f);

                Material material = meshInstance.GetActiveMaterial(0);
                if (material == null)
                {
                    material = meshInstance.Mesh.SurfaceGetMaterial(0);
                }
                materials.Add(material);

                var collisionShape = FindCollisionShape(instance);
                if (collisionShape?.Shape != null)
                {
                    collisionShapes.Add(collisionShape.Shape);
                }
                else
                {
                    collisionShapes.Add(null);
                    GD.PrintErr($"ChunkedAsteroidField: No collision shape found in '{scenePath}'");
                }
            }
            else
            {
                GD.PrintErr($"ChunkedAsteroidField: Could not extract mesh from asteroid scene '{scenePath}'");
            }

            instance.QueueFree();
        }

        _asteroidMeshes = meshes.ToArray();
        _asteroidMaterials = materials.ToArray();
        _collisionShapes = collisionShapes.ToArray();
        _meshRadii = meshRadii.ToArray();

        if (_asteroidMeshes.Length == 0)
        {
            GD.PrintErr("ChunkedAsteroidField: No asteroid meshes loaded");
        }

        if (_collisionShapes.Length == 0)
        {
            GD.PrintErr("ChunkedAsteroidField: No collision shapes loaded!");
        }
    }

    private MeshInstance3D FindMeshInstance(Node node)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
            return mi;

        foreach (var child in node.GetChildren())
        {
            var result = FindMeshInstance(child);
            if (result != null) return result;
        }
        return null;
    }

    private CollisionShape3D FindCollisionShape(Node node)
    {
        if (node is CollisionShape3D cs && cs.Shape != null)
            return cs;

        foreach (var child in node.GetChildren())
        {
            var result = FindCollisionShape(child);
            if (result != null) return result;
        }
        return null;
    }

    private Vector3I WorldToChunk(Vector3 worldPos)
    {
        // Convert to field-local space so chunk selection is correct
        // regardless of the field node's world position (supports origin rebasing).
        Vector3 local = worldPos - GlobalPosition;
        return new Vector3I(
            Mathf.FloorToInt(local.X / ChunkSize),
            Mathf.FloorToInt(local.Y / ChunkSize),
            Mathf.FloorToInt(local.Z / ChunkSize)
        );
    }

    private Vector3 ChunkToWorld(Vector3I chunkCoord) => (Vector3)chunkCoord * ChunkSize;

    // Squared, in chunks: enough to compare which of two chunks is nearer.
    private static int ChunkDistanceSq(Vector3I a, Vector3I b)
    {
        Vector3I diff = a - b;
        return diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
    }

    // Builds an asteroid basis from per-axis rotation (radians) and uniform scale.
    private static Basis MakeBasis(Vector3 rotation, float scale)
    {
        var basis = Basis.Identity;
        basis = basis.Rotated(Vector3.Right,   rotation.X);
        basis = basis.Rotated(Vector3.Up,      rotation.Y);
        basis = basis.Rotated(Vector3.Forward, rotation.Z);
        return scale == 1f ? basis : basis.Scaled(new Vector3(scale, scale, scale));
    }

    // Open space around a point: distance to the nearest rock's surface among loaded chunks.
    public float ClearanceAt(Vector3 globalPoint)
    {
        Vector3 local = globalPoint - GlobalPosition;
        // A chunk's rocks lie within half a chunk of its coord * ChunkSize.
        var home = new Vector3I(
            Mathf.RoundToInt(local.X / ChunkSize),
            Mathf.RoundToInt(local.Y / ChunkSize),
            Mathf.RoundToInt(local.Z / ChunkSize)
        );

        float clearance = float.MaxValue;
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if (!_loadedChunks.TryGetValue(home + new Vector3I(x, y, z), out var chunk)) continue;
                    foreach (var a in chunk.Asteroids)
                    {
                        if (_destroyedAsteroids.Contains(a.Id)) continue;
                        float radius = a.Scale * _meshRadii[a.MeshVariant];
                        clearance = Mathf.Min(clearance, local.DistanceTo(a.Position) - radius);
                    }
                }
            }
        }
        return clearance;
    }
}
