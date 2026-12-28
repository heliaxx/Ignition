using System;
using System.Collections.Generic;
using Godot;

public partial class PlayerShip
{
    [ExportGroup("Missiles")]
    [Export] public bool UnlimitedMissiles = false;
    [Export] public int MaxMissiles = 8;
    [Export] public float MissileCooldown = 1f;
    [Export] public float MissileDamageMin = 40f;
    [Export] public float MissileDamageMax = 60f;

    private int _currentMissiles;
    public int CurrentMissiles => _currentMissiles;
    private double _timeSinceLastMissile = 0.0;
    private PackedScene _missileScene;

    [ExportGroup("Gatling")]
    [Export] public bool UnlimitedGatlingAmmo = false;
    // Rounds for all guns together, split evenly between them.
    [Export] public int GatlingAmmo = 800;
    // Taken from the weapon capacitor by every round; an empty capacitor holds fire.
    [Export] public float GatlingEnergyPerShot = 1f;

    private GatlingWeapon[] _gatlings = Array.Empty<GatlingWeapon>();

    // A gatling lands many rounds a second and the impact rings on for a second, so they are spaced out.
    private const float StruckSoundGap = 0.12f;
    private float _sinceStruckSound = StruckSoundGap;

    private bool UnlimitedAmmo => _gatlings.Length > 0 && _gatlings[0].UnlimitedAmmo;

    // One of this ship's bullets struck another ship. Played to the pilot alone, as a confirmation
    // that carries at any range.
    public void ConfirmHit(Node3D target)
    {
        if (!IsLocallyControlled || target is not (Fighter or PlayerShip)) return;
        // Friendly fire does no damage, so a hit of teammate isn't a confirmation.
        GimbalTarget marker = target.GetNodeOrNull<GimbalTarget>("GimbalTarget");
        if (marker != null && marker.IsAlly) return;
        if (_hitSound == null) return;

        _hitSound.PitchScale = (float)GD.RandRange(0.8, 1.2);
        _hitSound.Play();
    }

    public void StruckByBullet()
    {
        if (!IsLocallyControlled || _struckSound == null || _sinceStruckSound < StruckSoundGap) return;

        _sinceStruckSound = 0f;
        _struckSound.PitchScale = (float)GD.RandRange(0.8, 1.2);
        _struckSound.Play();
    }

    private int TotalAmmo()
    {
        int total = 0;
        foreach (GatlingWeapon gun in _gatlings)
            total += gun.CurrentAmmo;
        return total;
    }

    private int TotalMaxAmmo()
    {
        int total = 0;
        foreach (GatlingWeapon gun in _gatlings)
            total += gun.MaxAmmo;
        return total;
    }

    // Nothing left to shoot with: every gun dry and no missiles.
    public bool OutOfAmmo => !UnlimitedAmmo && TotalAmmo() <= 0 && !UnlimitedMissiles && _currentMissiles <= 0;

    private double _timeSinceLastShot = 0.0;
    private double _fireCooldown;

    private CockpitReadout _ammoReadout;
    private CockpitReadout _missilesReadout;

    // A shot this ship fired on the machine that owns it, replayed here for the tracer and sound.
    // Visual only — the owner reports its own hits.
    public void SpawnRelayedShot(Transform3D muzzle, Vector3 inheritedVelocity)
    {
        // Every gun relays its own shots, so the one the shot left from plays it.
        GatlingWeapon gun = GunNearest(muzzle.Origin);
        gun?.SpawnBullet(muzzle, inheritedVelocity, hasAuthority: false);
    }

    // Null when the ship has no guns.
    private GatlingWeapon GunNearest(Vector3 point)
    {
        GatlingWeapon nearest = null;
        float nearestDistanceSq = float.MaxValue;
        foreach (GatlingWeapon gun in _gatlings)
        {
            float distanceSq = gun.GlobalPosition.DistanceSquaredTo(point);
            if (distanceSq < nearestDistanceSq)
            {
                nearest = gun;
                nearestDistanceSq = distanceSq;
            }
        }
        return nearest;
    }

    // Call only with at least one gun.
    private Vector3 GunsMidpoint()
    {
        Vector3 sum = Vector3.Zero;
        foreach (GatlingWeapon gun in _gatlings)
            sum += gun.GlobalPosition;
        return sum / _gatlings.Length;
    }

    private void InitWeapons()
    {
        _missileScene = GD.Load<PackedScene>("res://Scenes/Weapons/FlightModelMissile.tscn");
        _timeSinceLastMissile = MissileCooldown;
        _currentMissiles = MaxMissiles;

        _ammoReadout     = GetNodeOrNull<CockpitReadout>("AmmoReadout");
        _missilesReadout = GetNodeOrNull<CockpitReadout>("MissilesReadout");

        var guns = new List<GatlingWeapon>();
        foreach (Node child in GetChildren())
        {
            if (child is GatlingWeapon gun)
                guns.Add(gun);
        }
        _gatlings = guns.ToArray();
        foreach (GatlingWeapon gun in _gatlings)
        {
            if (UnlimitedGatlingAmmo)
                gun.UnlimitedAmmo = true;
            gun.LoadAmmo(GatlingAmmo / _gatlings.Length);
            gun.Shooter = this;
            gun.SpawnParent = GetParent() as Node3D;
            gun.AmmoChanged += (cur, max) => UpdateAmmoHUD();
        }

        _fireCooldown = _gatlings.Length > 0 ? 1.0 / _gatlings[0].FireRate : 0.1;
        _timeSinceLastShot = _fireCooldown;

        UpdateAmmoHUD();
        UpdateMissileHUD();
    }

    private void UpdateGimbalTracking(float delta)
    {
        foreach (GatlingWeapon gun in _gatlings)
        {
            gun.SetTarget(_lockedTarget);
            gun.ShipVelocity = Velocity;
        }
    }

    private void Shoot()
    {
        if (!UnlimitedAmmo && TotalAmmo() <= 0) return;

        foreach (GatlingWeapon gun in _gatlings)
        {
            if (!_power.TryDrawWeapon(GatlingEnergyPerShot)) return;

            Transform3D? muzzle = gun.FireOnce();
            if (muzzle.HasValue)
                WeaponSync.Instance.ReportGatlingShot(Participants.IdOf(this), muzzle.Value, Velocity);
        }
    }

    private void FireMissile()
    {
        if (_missileScene == null) return;
        if (!UnlimitedMissiles && _currentMissiles <= 0) return;
        if (_timeSinceLastMissile < MissileCooldown) return;
        if (_lockedTarget != null && IsInstanceValid(_lockedTarget) && !IsMissileLocked) return;

        var instance = _missileScene.Instantiate<FlightModelMissile>();
        instance.Target = (_lockedTarget != null && IsInstanceValid(_lockedTarget)) ? _lockedTarget : null;
        instance.Damage = (float)GD.RandRange(MissileDamageMin, MissileDamageMax);
        instance.InheritedVelocity = Velocity;
        instance.Source = this;
        instance.IgnoreBody(this);

        AddCollisionExceptionWith(instance);
        instance.TreeExited += () =>
        {
            if (IsInstanceValid(this) && IsInstanceValid(instance))
                RemoveCollisionExceptionWith(instance);
        };

        // From between the guns, along their aim.
        Transform3D spawn = GlobalTransform;
        if (_gatlings.Length > 0)
        {
            spawn = _gatlings[0].GlobalTransform;
            spawn.Origin = GunsMidpoint();
        }
        spawn.Origin -= spawn.Basis.Z * 5f;
        instance.Transform = spawn;
        GetParent().AddChild(instance);
        MissileSync.Instance.ReportLaunch(instance, instance.GlobalTransform);

        if (!UnlimitedMissiles) _currentMissiles--;
        _timeSinceLastMissile = 0.0;
        UpdateMissileHUD();
    }

    private void UpdateAmmoHUD()
    {
        if (_ammoReadout == null || _gatlings.Length == 0) return;
        _ammoReadout.Value = UnlimitedAmmo ? "∞" : $"{TotalAmmo()}/{TotalMaxAmmo()}";
    }

    // A full rack for a respawn.
    private void ReloadMissiles()
    {
        _currentMissiles = MaxMissiles;
        UpdateMissileHUD();
    }

    private void UpdateMissileHUD()
    {
        if (_missilesReadout != null)
            _missilesReadout.Value = UnlimitedMissiles ? "∞" : $"{_currentMissiles}/{MaxMissiles}";
    }

    public float GetGimbalScreenRadius() => _gatlings.Length > 0 ? _gatlings[0].GetGimbalScreenRadius() : 0f;

    // Where the guns' aim lands on screen, averaged over the guns that are in view.
    public Vector2? GetGimbalAimScreenPos()
    {
        Vector2 sum = Vector2.Zero;
        int gunsInView = 0;
        foreach (GatlingWeapon gun in _gatlings)
        {
            Vector2? point = gun.GetAimScreenPos();
            if (!point.HasValue) continue;

            sum += point.Value;
            gunsInView++;
        }

        if (gunsInView == 0) return null;
        return sum / gunsInView;
    }

    private float BulletSpeed => _gatlings.Length > 0 ? _gatlings[0].BulletSpeed : 1600f;
}
