using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Swept, gravity-driven projectiles. A sweep on every substep keeps fast
    // rifle rounds from passing through thin walls between rendered frames.
    public sealed class PrototypeBallisticProjectile : MonoBehaviour
    {
        private const float StepSeconds = 0.02f;
        private const float ShellBlastRadius = 4.5f;
        private PrototypeRuntime runtime;
        private PrototypeTeam team;
        private Transform owner;
        private object scoreActor;
        private PrototypeWeaponDefinition weapon;
        private PrototypeFlightTrail flight;
        private Vector3 velocity;
        private Vector3 launchOrigin;
        private float maxRange;
        private float distanceTravelled;
        private float damageScale;
        private float mountedDamage;
        private Vector3 hitNormal;
        private bool shell;
        private bool rocket;

        public static PrototypeBallisticProjectile LaunchBullet(PrototypeRuntime game,
            PrototypeTeam side, Transform shooter, Vector3 origin, Vector3 direction,
            PrototypeWeaponDefinition gun, float scale = 1f, Transform muzzleSocket = null)
        {
            return Launch(game, side, shooter, origin, direction.normalized * gun.MuzzleVelocity,
                gun.MaxRange, gun, scale, false, false, 0f, muzzleSocket);
        }

        public static PrototypeBallisticProjectile LaunchMountedRound(PrototypeRuntime game,
            PrototypeTeam side, Transform shooter, Vector3 origin, Vector3 direction,
            float speed, float range, float damage)
        {
            return Launch(game, side, shooter, origin, direction.normalized * speed,
                range, null, 1f, false, false, damage);
        }

        public static PrototypeBallisticProjectile LaunchShell(PrototypeRuntime game,
            PrototypeTeam side, Transform shooter, Vector3 origin, Vector3 direction,
            float speed, float range)
        {
            return Launch(game, side, shooter, origin, direction.normalized * speed,
                range, null, 1f, true, false, 0f);
        }

        public static PrototypeBallisticProjectile LaunchRocket(PrototypeRuntime game,
            PrototypeTeam side, Transform shooter, Vector3 origin, Vector3 direction)
        {
            return Launch(game, side, shooter, origin, direction.normalized * 110f,
                160f, null, 1f, false, true, 0f);
        }

        private static PrototypeBallisticProjectile Launch(PrototypeRuntime game,
            PrototypeTeam side, Transform shooter, Vector3 origin, Vector3 initialVelocity,
            float range, PrototypeWeaponDefinition gun, float scale, bool isShell,
            bool isRocket, float directDamage, Transform muzzleSocket = null)
        {
            var projectileObject = new GameObject(isShell ? "T90 cannon shell" :
                isRocket ? "Anti-armor rocket" : "Ballistic round");
            projectileObject.transform.position = origin;
            projectileObject.transform.rotation = Quaternion.LookRotation(initialVelocity.normalized);
            var projectile = projectileObject.AddComponent<PrototypeBallisticProjectile>();
            projectile.runtime = game;
            projectile.team = side;
            projectile.owner = shooter;
            projectile.launchOrigin = origin;
            projectile.scoreActor = PrototypeScoreSystem.ActorForShooter(shooter);
            projectile.weapon = gun;
            projectile.velocity = initialVelocity;
            projectile.maxRange = range;
            projectile.damageScale = scale;
            projectile.mountedDamage = directDamage;
            projectile.shell = isShell;
            projectile.rocket = isRocket;
            if (isRocket)
                projectile.flight = PrototypeFlightTrail.Exhaust(projectileObject,game.TracerMaterial(side),origin,.13f,.055f,8);
            else if (gun?.Id != PrototypeWeaponId.Pistol)
            {
                var style = isShell ? FlightStreakStyle.Cannon : gun?.Id switch {
                    null => FlightStreakStyle.MachineGun,
                    PrototypeWeaponId.Lmg => FlightStreakStyle.MachineGun,
                    PrototypeWeaponId.Smg => FlightStreakStyle.Smg,
                    PrototypeWeaponId.Marksman or PrototypeWeaponId.Sniper => FlightStreakStyle.Precision,
                    _ => FlightStreakStyle.Rifle
                };
                projectile.flight = game.Tracers.BeginFlight(shooter,style,origin);
            }
            if (isShell)
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                body.name = "Shell body";
                body.transform.SetParent(projectileObject.transform, false);
                body.transform.localScale = Vector3.one * 0.22f;
                Destroy(body.GetComponent<Collider>());
                body.GetComponent<Renderer>().sharedMaterial = game.GunMaterial;
            }
            else if (isRocket)
                PrototypeEquipmentVisual.BuildRocket(projectileObject.transform, game);
            if (gun != null) PrototypeCombatFeedback.PlayWeapon(shooter, gun.Id);
            else PrototypeCombatFeedback.Play(shooter, isShell ?
                PrototypeCombatSound.TankCannon : isRocket ?
                PrototypeCombatSound.RocketLaunch : PrototypeCombatSound.MountedGun);
            float flashLength = isShell ? 1.7f : isRocket ? .9f :
                gun == null ? .64f : gun.Id == PrototypeWeaponId.Pistol ? .27f :
                gun.Id == PrototypeWeaponId.Sniper ? .60f : .43f;
            PrototypeCombatFeedback.Muzzle(game, origin, initialVelocity.normalized, flashLength, muzzleSocket);
            return projectile;
        }

        private void Update()
        {
            if (runtime == null || !runtime.MatchStarted || runtime.Match.Winner.HasValue)
            {
                Destroy(gameObject);
                return;
            }
            Step(Time.deltaTime);
        }

        private void Step(float elapsed)
        {
            Physics.SyncTransforms();
            float remaining = elapsed;
            while (remaining > 0f && distanceTravelled < maxRange)
            {
                float dt = Mathf.Min(remaining, StepSeconds);
                remaining -= dt;
                // Exact constant-acceleration position for this step. The
                // segment is raycast, so collision does not depend on FPS.
                Vector3 start = transform.position;
                Vector3 end = start + velocity * dt + Physics.gravity * (0.5f * dt * dt);
                Vector3 segment = end - start;
                float length = segment.magnitude;
                if (length < 0.0001f) break;
                float allowed = Mathf.Min(length, maxRange - distanceTravelled);
                Vector3 direction = segment / length;
                if (TryHit(start, direction, allowed, out Vector3 impact,
                    out Collider collider))
                {
                    transform.position = impact;
                    if (rocket) flight.Move(impact);
                    flight.StopStreak();
                    bool ground = collider == runtime.TerrainCollider;
                    float size = shell || rocket ? 1.8f : weapon == null ? 1.18f :
                            weapon.Id == PrototypeWeaponId.Pistol ? .78f : 1f;
                    if (ground) runtime.GroundImpacts.Show(impact, hitNormal, direction, size);
                    else if (!shell && !rocket) runtime.GroundImpacts.ShowContact(runtime, collider, impact, hitNormal, direction, size);
                    if (shell || rocket) Explode(impact);
                    else
                    {
                        ApplyBulletDamage(collider,
                            distanceTravelled + Vector3.Distance(start, impact));
                    }
                    Destroy(gameObject, shell || rocket ? 0.10f : 0.025f);
                    enabled = false;
                    return;
                }
                transform.position = start + direction * allowed;
                distanceTravelled += allowed;
                velocity += Physics.gravity * dt * (rocket ? .15f : 1f);
                if (rocket) transform.rotation = Quaternion.LookRotation(velocity.normalized);
                flight.Move(transform.position);
                if (allowed < length) break;
            }
            if (distanceTravelled >= maxRange)
            {
                flight.StopStreak();
                if (rocket) Explode(transform.position);
                Destroy(gameObject);
            }
        }

        private bool TryHit(Vector3 start, Vector3 direction, float length,
            out Vector3 impact, out Collider collider)
        {
            impact = start + direction * length;
            collider = null;
            float nearest = length;
            foreach (RaycastHit hit in Physics.RaycastAll(start, direction, length,
                ~0, QueryTriggerInteraction.Collide))
            {
                if (hit.collider.isTrigger && !hit.collider.TryGetComponent<PrototypeInfantryLean>(out _)) continue;
                if (owner != null && hit.collider.transform.IsChildOf(owner)) continue;
                if (hit.distance >= nearest) continue;
                nearest = hit.distance;
                collider = hit.collider;
                impact = hit.point;
                hitNormal = hit.normal;
            }
            // The local player uses Unity's Ignore Raycast layer. Test their
            // body explicitly so AI and host-controlled guests can still hit it.
            PrototypePlayer player = runtime.Player;
            if (player != null && player.Alive && player.Team != team &&
                player.CurrentVehicle == null && player.transform != owner)
            {
                Vector3 center = player.transform.position + Vector3.up * 0.95f;
                float along = Mathf.Clamp(Vector3.Dot(center - start, direction), 0f, length);
                if (along < nearest &&
                    (center - (start + direction * along)).sqrMagnitude < 0.65f * 0.65f)
                {
                    nearest = along;
                    collider = player.GetComponent<Collider>();
                    impact = start + direction * along;
                    hitNormal = -direction;
                }
            }
            return collider != null;
        }

        private void ApplyBulletDamage(Collider hit, float distance)
        {
            float damage = weapon == null ? mountedDamage :
                weapon.DamageAtRange(distance) * damageScale;
            if (damage <= 0f) return;
            PrototypeAmmoSupplyPoint supply = hit.GetComponentInParent<PrototypeAmmoSupplyPoint>();
            if (supply != null) { supply.TakeDamage(damage); return; }
            PrototypePlayer player = hit.GetComponentInParent<PrototypePlayer>();
            if (player != null && player.Team != team) { ScoreDamage(player, damage, () => player.TakeDamageFrom(damage, launchOrigin)); return; }
            PrototypeBot bot = hit.GetComponentInParent<PrototypeBot>();
            if (bot != null && bot.Team != team)
            {
                Vector2? source = owner != null ?
                    new Vector2(owner.position.x, owner.position.z) : (Vector2?)null;
                ScoreDamage(bot, damage, () => bot.TakeDamage(damage, source));
                return;
            }
            PrototypeRemotePlayer remote = hit.GetComponentInParent<PrototypeRemotePlayer>();
            if (remote != null && remote.Team != team) { ScoreDamage(remote, damage, () => remote.TakeDamageFrom(damage, launchOrigin)); return; }
            IPrototypeVehicle vehicle = PrototypeVehicleHit.Find(hit);
            if (vehicle != null)
            {
                PrototypeDamageClass kind = weapon != null ? PrototypeDamageClass.InfantryBullet :
                    PrototypeDamageClass.MountedMachineGun;
                PrototypeCombatFeedback.VehicleImpact(runtime, vehicle,
                    hit.ClosestPoint(transform.position), kind);
                if (vehicle.Team == team) return;
                float hullDamage = PrototypeVehicleArmor.Resolve(vehicle, damage,
                    kind);
                if (hullDamage > 0f) ScoreDamage(vehicle, hullDamage, () => vehicle.TakeDamage(hullDamage));
            }
        }

        private void Explode(Vector3 center)
        {
            float radius = ShellBlastRadius;
            float damage = rocket ? 90f : 145f;
            var damaged = new HashSet<Component>();
            var impacted = new HashSet<IPrototypeVehicle>();
            foreach (Collider nearby in Physics.OverlapSphere(center, radius,
                ~0, QueryTriggerInteraction.Ignore))
            {
                // ClosestPoint supports only primitive shapes and convex meshes.
                // Terrain and non-convex mesh colliders use bounds falloff.
                bool supported = nearby is BoxCollider || nearby is SphereCollider ||
                    nearby is CapsuleCollider ||
                    nearby is MeshCollider mesh && mesh.convex;
                Vector3 closest = supported ? nearby.ClosestPoint(center) :
                    nearby.bounds.ClosestPoint(center);
                float distance = Vector3.Distance(center, closest);
                float amount = damage * Mathf.Clamp01(1f - distance / radius);
                PrototypeAmmoSupplyPoint supply = nearby.GetComponentInParent<PrototypeAmmoSupplyPoint>();
                if (supply != null && damaged.Add(supply)) supply.TakeDamage(amount);
                PrototypePlayer player = nearby.GetComponentInParent<PrototypePlayer>();
                if (player != null && player.Team != team && damaged.Add(player))
                    ScoreDamage(player, amount, () => player.TakeDamageFrom(amount, center));
                PrototypeBot bot = nearby.GetComponentInParent<PrototypeBot>();
                if (bot != null && bot.Team != team && damaged.Add(bot))
                    ScoreDamage(bot, amount, () => bot.TakeDamage(amount, new Vector2(center.x, center.z)));
                PrototypeRemotePlayer remote = nearby.GetComponentInParent<PrototypeRemotePlayer>();
                if (remote != null && remote.Team != team && damaged.Add(remote))
                    ScoreDamage(remote, amount, () => remote.TakeDamageFrom(amount, center));
                IPrototypeVehicle vehicle = PrototypeVehicleHit.Find(nearby);
                if (vehicle != null && amount > 0f && impacted.Add(vehicle))
                    PrototypeCombatFeedback.VehicleImpact(runtime, vehicle, closest,
                        rocket ? PrototypeDamageClass.AntiArmorRocket : PrototypeDamageClass.Cannon);
                if (vehicle is Component component && vehicle.Team != team &&
                    damaged.Add(component))
                {
                    float rawDamage = rocket ? 210f * Mathf.Clamp01(1f - distance / radius) : amount;
                    float vehicleDamage = PrototypeVehicleArmor.Resolve(vehicle, rawDamage,
                        rocket ? PrototypeDamageClass.AntiArmorRocket : PrototypeDamageClass.Cannon);
                    if (vehicleDamage > 0f) ScoreDamage(vehicle, vehicleDamage, () => vehicle.TakeDamage(vehicleDamage));
                }
            }
            // Include the local player's body even though it is on Ignore Raycast.
            PrototypePlayer local = runtime.Player;
            if (local != null && local.Alive && local.Team != team &&
                local.CurrentVehicle == null && damaged.Add(local))
            {
                float distance = Vector3.Distance(center,
                    local.transform.position + Vector3.up);
                if (distance < radius)
                    ScoreDamage(local, damage * (1f - distance / radius),
                        () => local.TakeDamageFrom(damage * (1f - distance / radius), center));
            }
            PrototypeCombatFeedback.Explosion(runtime, center, radius,
                rocket ? PrototypeCombatSound.RocketExplosion :
                    PrototypeCombatSound.TankExplosion);
        }

        private void ScoreDamage(object target, float amount, System.Action apply)
        {
            if (runtime.Scores != null) runtime.Scores.ApplyDamage(target, scoreActor, team, amount, apply);
            else apply();
        }

        private void OnDestroy() => flight.StopStreak();
    }
}
