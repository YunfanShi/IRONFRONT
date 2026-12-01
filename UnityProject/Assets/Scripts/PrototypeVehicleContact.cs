using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public interface IPrototypeInfantryBody
    {
        // Only living, dismounted infantry participate.
        Collider FootCollider { get; }
        PrototypeTeam Team { get; }
        void TakeDamageFrom(float amount, Vector3? source);
    }

    // Keep the hull available to weapon queries and to the damage sweep.
    // Infantry movement uses its own mask so it can pass through the hull.
    internal sealed class PrototypeVehicleContact
    {
        internal const int HullLayer = 8; // VehicleHull in TagManager
        internal const int InfantryMovementMask = Physics.DefaultRaycastLayers & ~(1 << HullLayer);
        private const float StepLength = .2f;
        private const float MinimumImpactSpeed = 3f;
        private readonly List<IPrototypeInfantryBody> nearby = new List<IPrototypeInfantryBody>();

        private readonly List<Collider> damagedInContact = new List<Collider>();

        internal static BoxCollider CreateHull(GameObject owner)
        {
            owner.layer = HullLayer;
            return owner.AddComponent<BoxCollider>();
        }

        internal void Advance(PrototypeRuntime game, IPrototypeVehicle vehicle, Quaternion startRotation,
            Vector3 end, float dt)
        {
            Transform root = vehicle.VehicleTransform;
            var start = new Pose(root.position, startRotation);
            var finish = new Pose(end, root.rotation);
            root.position = end;

            Vector3 motion = end - start.position;
            if (dt <= 0f || game.IsNetworkReplica || !game.MatchStarted ||
                game.PauseOpen || game.Match.Winner.HasValue) return;

            BoxCollider hull = vehicle.Hull;
            for (int i = damagedInContact.Count - 1; i >= 0; i--)
            {
                Collider body = damagedInContact[i];
                if (body == null || !body.enabled || !body.gameObject.activeInHierarchy ||
                    !Overlaps(hull, start, body, out _)) damagedInContact.RemoveAt(i);
            }
            float minimumTravel = MinimumImpactSpeed * dt;
            if (motion.sqrMagnitude <= minimumTravel * minimumTravel) return;
            float reach = hull.center.magnitude + hull.size.magnitude * .5f;
            float travel = motion.magnitude + reach * Mathf.Deg2Rad * Quaternion.Angle(startRotation, finish.rotation);
            float radius = reach + travel + 2.5f;
            nearby.Clear();
            Collect(game.Player, vehicle.Team, start.position, radius);
            foreach (var bot in game.Bots) Collect(bot, vehicle.Team, start.position, radius);
            foreach (var remote in game.RemotePlayers) Collect(remote, vehicle.Team, start.position, radius);

            int steps = Mathf.CeilToInt(travel / StepLength);
            foreach (var actor in nearby)
            {
                var body = actor.FootCollider;
                if (body == null || damagedInContact.Contains(body) || game.Match.Winner.HasValue) continue;
                for (int i = 1; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    var sample = new Pose(Vector3.Lerp(start.position, end, t),
                        Quaternion.Slerp(startRotation, finish.rotation, t));
                    if (!Overlaps(hull, sample, body, out Vector3 normal)) continue;
                    float speed = -Vector3.Dot(motion, normal) / dt;
                    if (speed <= MinimumImpactSpeed) continue;
                    ApplyImpact(game, vehicle, actor, speed, start.position);
                    if (actor.FootCollider != null && Overlaps(hull, finish, body, out _))
                        damagedInContact.Add(body);
                    break;
                }
            }
        }

        private static bool Overlaps(BoxCollider hull, Pose pose, Collider body, out Vector3 normal) =>
            Physics.ComputePenetration(hull, pose.position, pose.rotation,
                body, body.transform.position, body.transform.rotation, out normal, out _);

        private static void ApplyImpact(PrototypeRuntime game, IPrototypeVehicle vehicle,
            IPrototypeInfantryBody actor, float speed, Vector3 source)
        {
            float damage = Mathf.Min(150f, (speed - MinimumImpactSpeed) * 15f);
            if (game.Scores != null)
                game.Scores.ApplyDamage(actor, (object)vehicle.Driver ?? vehicle, vehicle.Team, damage,
                    () => actor.TakeDamageFrom(damage, source));
            else actor.TakeDamageFrom(damage, source);
        }

        private void Collect(IPrototypeInfantryBody actor, PrototypeTeam team, Vector3 start, float radius)
        {
            var body = actor?.FootCollider;
            if (body != null && actor.Team != team && body.enabled && body.gameObject.activeInHierarchy &&
                (body.transform.position - start).sqrMagnitude <= radius * radius) nearby.Add(actor);
        }
    }
}
