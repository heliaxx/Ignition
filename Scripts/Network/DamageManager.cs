using Godot;
using System.Collections.Generic;

// Every hit in the game passes through here. Weapons say who hit what; this decides
// whether that is local business or the server's, and applies it. Gameplay scripts keep
// their plain TakeDamage and never learn there is a network.
public partial class DamageManager : Node
{
	public static DamageManager Instance { get; private set; }

	// Both ships in a ram can detect it — each machine's own ship, or a fighter and the player
	// on one machine — so a pair is only hurt once within this window.
	private const ulong RamCooldownMsec = 500;
	private readonly Dictionary<(ulong, ulong), ulong> _lastRam = new();

	public override void _Ready() => Instance = this;

	// A collision between two ships: both take the same damage, each credited to the other.
	public void ReportRam(Node3D a, Node3D b, float amount)
	{
		int aId = Participants.IdOf(a);
		int bId = Participants.IdOf(b);

		if (!NetworkManager.Instance.IsActive || aId == Participants.None || bId == Participants.None)
		{
			if (RamOnCooldown(a.GetInstanceId(), b.GetInstanceId())) return;
			Report(a, amount, null, b, DamageType.Collision);
			Report(b, amount, null, a, DamageType.Collision);
			return;
		}

		if (NetworkManager.Instance.IsServer)
			ServerRam(aId, bId, amount);
		else
			RpcId(NetworkManager.ServerPeerId, MethodName.RequestRam, bId, amount);
	}

	// Client -> server, for a ram the client's own ship detected. The sender is the other party.
	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RequestRam(int otherId, float amount)
	{
		int senderId = Multiplayer.GetRemoteSenderId();
		if (TryLimitClaim(senderId, otherId, ref amount, DamageType.Collision))
			ServerRam(senderId, otherId, amount);
	}

	// Server only. Both players' machines usually see the same ram; the first report wins.
	private void ServerRam(int aId, int bId, float amount)
	{
		if (MatchManager.Instance.AreTeammates(aId, bId)) return;
		if (RamOnCooldown((ulong)aId, (ulong)bId)) return;
		ServerHit(aId, amount, bId, DamageType.Collision);
		ServerHit(bId, amount, aId, DamageType.Collision);
	}

	private bool RamOnCooldown(ulong x, ulong y)
	{
		var pair = x < y ? (x, y) : (y, x);
		ulong now = Time.GetTicksMsec();
		if (_lastRam.TryGetValue(pair, out ulong last) && now - last < RamCooldownMsec) return true;
		_lastRam[pair] = now;
		return false;
	}

	public void Report(Node3D target, float amount, CollisionShape3D hitShape, Node3D source, DamageType type)
	{
		if (!NetworkManager.Instance.IsActive)
		{
			HitLocal(target, amount, hitShape, source, type);
			return;
		}

		// Rocks are shared world state, not participants: every machine builds the same field
		// from the match seed, so a hit only has to name which rock and how hard.
		if (target is AsteroidBody)
		{
			ulong asteroidId = AsteroidBody.IdOf(hitShape);
			if (asteroidId == 0UL) return;

			if (NetworkManager.Instance.IsServer)
				ServerAsteroidHit(asteroidId, (int)amount);
			else
				RpcId(NetworkManager.ServerPeerId, MethodName.RequestAsteroidHit, asteroidId, (int)amount, (int)type);
			return;
		}

		int targetId = Participants.IdOf(target);

		// Level hazards and anything else off the roster stay local; nothing replicates them.
		if (targetId == Participants.None)
		{
			HitLocal(target, amount, hitShape, source, type);
			return;
		}

		if (NetworkManager.Instance.IsServer)
			ServerDamage(targetId, amount, Participants.IdOf(source), type);
		else
			RpcId(NetworkManager.ServerPeerId, MethodName.RequestDamage, targetId, amount, (int)type);
	}

	// Client -> server. The server stamps the attacker from the sender id, so a client can
	// only ever claim its own hits, never frame somebody else.
	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RequestDamage(int targetId, float amount, int type)
	{
		int senderId = Multiplayer.GetRemoteSenderId();
		if (TryLimitClaim(senderId, targetId, ref amount, (DamageType)type))
			ServerDamage(targetId, amount, senderId, (DamageType)type);
	}

	// A client's claim, cut down to what its ship can deal in one hit of that kind.
	private static bool TryLimitClaim(int senderId, int targetId, ref float amount, DamageType type)
	{
		if (float.IsNaN(amount) || amount < 0.0f) return false;
		// Leaving the bounds destroys only the pilot's own ship.
		if (type == DamageType.SelfDestruct) return targetId == senderId;
		if (Participants.NodeOf(senderId) is not PlayerShip ship) return false;

		amount = Mathf.Min(amount, ship.MaxHitDamage(type));
		return amount > 0.0f;
	}

	// Server only. Teammates cannot hurt each other: friendly fire is off in a team match.
	private void ServerDamage(int targetId, float amount, int sourceId, DamageType type)
	{
		if (MatchManager.Instance.AreTeammates(sourceId, targetId)) return;
		ServerHit(targetId, amount, sourceId, type);
	}

	private void ServerHit(int targetId, float amount, int sourceId, DamageType type)
	{
		ShieldComponent shield = ShieldOf(Participants.NodeOf(targetId));
		float hull = amount;
		bool absorbed = false;
		float shieldValue = 0.0f;
		float shieldOfflineLeft = 0.0f;
		if (shield != null)
		{
			hull = shield.Absorb(amount, type, Participants.NodeOf(sourceId), out absorbed);
			shieldValue = shield.Value;
			shieldOfflineLeft = shield.OfflineLeft;
		}

		Rpc(MethodName.ApplyDamage, targetId, hull, sourceId, Now, shieldValue, shieldOfflineLeft, absorbed);
	}

	// Server -> everyone, so shields, health and death agree on every machine.
	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	// Server time, so every peer measures assist windows on the same clock.
	private void ApplyDamage(int targetId, float hull, int sourceId, double time,
		float shieldValue, float shieldOfflineLeft, bool absorbed)
	{
		Node3D target = Participants.NodeOf(targetId);
		Node3D source = Participants.NodeOf(sourceId);
		// The server already moved its own shield when it worked the hit out.
		if (!Multiplayer.IsServer())
			ShieldOf(target)?.Sync(shieldValue, shieldOfflineLeft, absorbed, source);
		ApplyLocal(target, hull, null, source, time);
	}

	// Client -> server. Checked like a hit on a ship, so a client cannot break rocks faster
	// than its weapons could.
	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void RequestAsteroidHit(ulong asteroidId, int damage, int type)
	{
		if (TryLimitAsteroidClaim(Multiplayer.GetRemoteSenderId(), ref damage, (DamageType)type))
			ServerAsteroidHit(asteroidId, damage);
	}

	private static bool TryLimitAsteroidClaim(int senderId, ref int damage, DamageType type)
	{
		if (damage <= 0) return false;
		if (Participants.NodeOf(senderId) is not PlayerShip ship) return false;

		// A missile always breaks a rock; anything else is capped like a hit on a ship.
		float cap = ship.MaxHitDamage(type);
		if (type == DamageType.Explosive)
			cap = FlightModelMissile.AsteroidDamage;

		damage = Mathf.Min(damage, (int)cap);
		return damage > 0;
	}

	// Server only. One HP ledger decides the moment a rock dies and the others are told the
	// result; replicating the damage would let an unevenly landed hit desync which rocks exist.
	private void ServerAsteroidHit(ulong asteroidId, int damage)
	{
		if (GetTree().GetFirstNodeInGroup("asteroid_field") is not ChunkedAsteroidField field)
			return;

		if (field.DamageAsteroid(asteroidId, damage))
			Rpc(MethodName.ApplyAsteroidDestroyed, asteroidId);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void ApplyAsteroidDestroyed(ulong asteroidId)
	{
		if (GetTree().GetFirstNodeInGroup("asteroid_field") is ChunkedAsteroidField field)
			field.DestroyAsteroid(asteroidId);
	}

	private static double Now => Time.GetTicksMsec() / 1000.0;

	private static void HitLocal(Node3D target, float amount, CollisionShape3D hitShape, Node3D source, DamageType type)
	{
		float hull = amount;
		if (ShieldOf(target) is ShieldComponent shield)
			hull = shield.Absorb(amount, type, source, out _);
		ApplyLocal(target, hull, hitShape, source, Now);
	}

	private static readonly NodePath ShieldPath = "ShieldComponent";

	private static ShieldComponent ShieldOf(Node3D target)
	{
		if (target == null || !IsInstanceValid(target)) return null;
		return target.GetNodeOrNull<ShieldComponent>(ShieldPath);
	}

	private static void ApplyLocal(Node3D target, float amount, CollisionShape3D hitShape, Node3D source, double time)
	{
		MatchStats.RecordHit(Participants.IdOf(target), Participants.IdOf(source), time);
		if (target is IDamageable damageable)
			damageable.TakeDamage(amount, hitShape, source);
	}
}
