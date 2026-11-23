using Godot;
using System;
using System.Collections.Generic;

public class EnemySpawner
{
	public PackedScene EnemyScene { get; set; }
	public PackedScene PortalScene { get; set; }
	public int PoolSize { get; set; } = 10;

	public static bool UsePooling = true;

	public event Action<Fighter> EnemyDied;

	private readonly Queue<Fighter> _pool = new();
	private Node3D _spawnParent;

	public void Initialize(Node3D spawnParent)
	{
		_spawnParent = spawnParent;
		for (int i = 0; i < PoolSize; i++)
		{
			var enemy = CreateEnemy();
			Deactivate(enemy);
			_pool.Enqueue(enemy);
		}
	}

	public Fighter SpawnAt(Vector3 position)
	{
		var enemy = GetOrCreate();
		enemy.GlobalPosition = position;
		Activate(enemy);
		return enemy;
	}

	public void SpawnViaPortal(Vector3 pos, Node3D faceToward)
	{
		if (PortalScene == null) { SpawnAt(pos); return; }

		var portal = PortalScene.Instantiate<Portal>();
		_spawnParent.AddChild(portal);

		var enemy = GetOrCreate();
		portal.OpenAt(pos, faceToward.GlobalPosition, () =>
		{
			enemy.GlobalPosition = pos;
			Activate(enemy);
			Vector3 lookAt = faceToward.GlobalPosition;
			enemy.LookAt(lookAt, Portal.SafeUp(lookAt - pos));
		});
	}

	public void Recycle(Fighter enemy)
	{
		Deactivate(enemy);
		_pool.Enqueue(enemy);
	}

	private Fighter GetOrCreate()
	{
		if (UsePooling && _pool.Count > 0)
			return _pool.Dequeue();
		return CreateEnemy();
	}

	private Fighter CreateEnemy()
	{
		var enemy = EnemyScene.Instantiate<Fighter>();
		_spawnParent.AddChild(enemy);
		Fighter captured = enemy;
		enemy.Died += () => EnemyDied?.Invoke(captured);
		return enemy;
	}

	private static void Activate(Fighter enemy)
	{
		enemy.Reset();
		enemy.Visible = true;
		enemy.CollisionLayer = 1;
		enemy.CollisionMask = 1;
		enemy.ProcessMode = Node.ProcessModeEnum.Inherit;
		enemy.SetPhysicsProcess(true);
		enemy.SetProcess(true);
	}

	private static void Deactivate(Fighter enemy)
	{
		enemy.Visible = false;
		enemy.CollisionLayer = 0;
		enemy.CollisionMask = 0;
		enemy.SetPhysicsProcess(false);
		enemy.SetProcess(false);
		enemy.ProcessMode = Node.ProcessModeEnum.Disabled;
	}
}
