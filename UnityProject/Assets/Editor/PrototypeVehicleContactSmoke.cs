using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Ironfront.UnityPrototype.Editor
{
    // Run in an isolated Play session through PrototypeBatchVerification.
    public static class PrototypeVehicleContactSmoke
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("IRONFRONT/Verify Vehicle Infantry Contact", true)]
        private static bool Available() => Application.isBatchMode && EditorApplication.isPlaying;

        [MenuItem("IRONFRONT/Verify Vehicle Infantry Contact")]
        private static void Verify()
        {
            try
            {
                var game = UnityEngine.Object.FindAnyObjectByType<PrototypeRuntime>();
                var scout = game.Vehicles.OfType<PrototypeScoutVehicle>().First(v => v.Team == game.Player.Team);
                var enemy = game.Bots.First(b => b.Team != scout.Team && b.Alive && !b.IsPassenger);
                var friendly = game.Bots.First(b => b.Team == scout.Team && b.Alive && !b.IsPassenger);
                Vector3 origin = FindClearGround(game);
                scout.transform.SetPositionAndRotation(origin, Quaternion.Euler(0f, 31f, 0f));
                Vector3 front = scout.transform.TransformPoint(scout.Hull.center + .5f * scout.Hull.size.z * Vector3.forward);
                Vector3 rear = scout.transform.TransformPoint(scout.Hull.center - .5f * scout.Hull.size.z * Vector3.forward);
                Vector3 forward = scout.transform.forward;
                PutBot(enemy, front + forward * .65f);
                Vector3 goal = rear - forward * 4f;
                Vector2 destination = new Vector2(goal.x, goal.z);
                enemy.SetObjective(destination, "vehicle-contact");
                var route = (List<Vector2>)typeof(PrototypeBot).GetField("route", Private).GetValue(enemy);
                route.Add(destination);
                typeof(PrototypeBot).GetField("repathAt", Private).SetValue(enemy, Time.time + 60f);
                float health = enemy.Health;
                int walkSteps = Mathf.CeilToInt(24f / Mathf.Max(.0001f, Time.deltaTime));
                bool crossedHull = false;
                for (int i = 0; i < walkSteps && Vector2.Distance(enemy.MapPosition, destination) > 1.65f; i++)
                {
                    Invoke(enemy, "MoveToward", destination, true, null, null);
                    var body = ((IPrototypeInfantryBody)enemy).FootCollider;
                    crossedHull |= Physics.ComputePenetration(scout.Hull, origin, scout.transform.rotation,
                        body, enemy.transform.position, enemy.transform.rotation, out _, out float depth) && depth > .2f;
                }
                Check(crossedHull && Vector2.Distance(enemy.MapPosition, destination) < 1.7f && enemy.Health == health,
                    "bot must cross through the parked hull and leave it unharmed");

                Invoke(game.Player, "EnterVehicleSeat", scout, 0);
                Check(game.Player.CurrentVehicle == scout && ((IPrototypeInfantryBody)game.Player).FootCollider == null,
                    "seated driver still participates in infantry contact");
                // The bot can step into the hull just before the driver's update.
                PutBot(enemy, front + forward * .46f);
                Drive(scout, 5.5f, 1f);
                Check(enemy.Health < health && enemy.Alive && scout.Speed > 5f, "forward impact should hurt and keep moving");
                float after = enemy.Health;
                for (int i = 0; i < 30; i++) Drive(scout, 5.5f, 1f);
                Check(enemy.Health == after && game.Scores.Get(game.Player).DamagePoints > 0 &&
                    scout.transform.InverseTransformPoint(enemy.transform.position).z < scout.Hull.center.z - scout.Hull.size.z * .5f,
                    "must pass completely through the target with a single scored impact");
                for (int i = 0; i < 40; i++) Drive(scout, -4.5f, -1f);
                Check(enemy.Health < after && enemy.Alive && scout.Speed < 0f, "reverse pass did not register a new impact");
                scout.transform.position = origin;
                PutBot(enemy, origin + Vector3.right * 25f);
                PutBot(friendly, front + forward * .55f);
                health = friendly.Health;
                Drive(scout, 18f, 1f);
                Check(friendly.Health == health && scout.Speed > 18f, "friendly infantry obstructed the vehicle or took damage");
                scout.transform.position = origin;
                PutBot(friendly, origin - Vector3.right * 25f);
                PutBot(enemy, front + forward * .55f);
                Drive(scout, 20f, 1f);
                Check(!enemy.Alive && game.Scores.Get(game.Player).Kills > 0, "lethal impact missing defeat credit");

                var hostile = game.Vehicles.OfType<PrototypeScoutVehicle>().First(v => v.Team != scout.Team);
                game.Player.ForceExitVehicle();
                scout.transform.position += Vector3.forward * 30f;
                hostile.transform.SetPositionAndRotation(origin, Quaternion.identity);
                float edge = hostile.Hull.center.z + hostile.Hull.size.z * .5f;
                var controller = game.Player.GetComponent<CharacterController>();
                controller.enabled = false;
                game.Player.transform.position = origin + Vector3.forward * (edge + .40f);
                controller.enabled = true;
                Physics.SyncTransforms();
                for (int i = 0; i < 50; ++i) controller.Move(Vector3.back * .2f);
                Check(game.Player.transform.position.z < origin.z + edge - hostile.Hull.size.z - .4f,
                    "local CharacterController could not walk through parked enemy hull");
                controller.enabled = false;
                game.Player.transform.position = origin + Vector3.forward * (edge + .40f);
                controller.enabled = true;
                health = game.Player.Health;
                Drive(hostile, 6f, 1f);
                Check(game.Player.Health < health, "enemy vehicle missed local CharacterController");

                var remote = new GameObject("Contact test remote").AddComponent<PrototypeRemotePlayer>();
                remote.Initialize(game, 99, scout.Team);
                game.RemotePlayers.Add(remote);
                controller.enabled = false;
                game.Player.transform.position = origin + Vector3.left * 30f;
                controller.enabled = true;
                Vector3 back = hostile.transform.position + Vector3.back * (-hostile.Hull.center.z + hostile.Hull.size.z * .5f + .4f);
                remote.transform.position = back;
                Physics.SyncTransforms();
                for (int i = 0; i < 50; ++i) remote.ApplyInput(1f, 0f, 0f, 0f, false, false, .05f);
                Check(remote.transform.position.z > hostile.transform.position.z + edge + .3f,
                    "host remote input could not walk through parked enemy hull");
                remote.transform.position = back;
                health = remote.Health;
                Drive(hostile, -6f, -1f);
                Check(remote.Health < health, "host did not resolve contact with remote player");

                // Clear the lane and use the normal flight and motorcycle movement methods.
                hostile.transform.position = origin + Vector3.right * 40f;
                remote.transform.position = origin + Vector3.left * 40f;
                controller.enabled = false;
                game.Player.transform.position = origin + Vector3.back * 30f;
                controller.enabled = true;
                Invoke(enemy, "Respawn");
                PutBot(enemy, origin + Vector3.forward * 7f);
                var jet = game.Vehicles.OfType<PrototypeCombinedArmsVehicle>()
                    .First(v => v.Kind == PrototypeVehicleKind.Jet && v.Team == scout.Team);
                jet.transform.SetPositionAndRotation(origin + Vector3.up * 20f, Quaternion.identity);
                typeof(PrototypeCombinedArmsVehicle).GetProperty("Speed").SetValue(jet, 90f);
                Invoke(jet, "StepFlight", 0f, 0f, 0f, 0f, false, false, .05f, false, null);
                Check(jet.transform.position.z > origin.z + 4f && enemy.Health == 100f, "overflight hit ground infantry");
                jet.transform.position += Vector3.right * 50f;

                var bike = game.Vehicles.OfType<PrototypeCombinedArmsVehicle>()
                    .First(v => v.Kind == PrototypeVehicleKind.Motorcycle && v.Team == scout.Team);
                bike.transform.SetPositionAndRotation(origin, Quaternion.identity);
                float bikeFront = bike.Hull.center.z + bike.Hull.size.z * .5f;
                PutBot(enemy, origin + Vector3.forward * (bikeFront + .52f));
                typeof(PrototypeCombinedArmsVehicle).GetProperty("Speed").SetValue(bike, 1f);
                Invoke(bike, "StepGround", .03f, 0f, false, .05f);
                Check(bike.Speed > 0f && enemy.Health == 100f, "low-speed contact must allow a harmless pass");

                PutBot(enemy, origin + Vector3.forward * 7f);
                typeof(PrototypeCombinedArmsVehicle).GetProperty("Speed").SetValue(bike, 33f);
                Invoke(bike, "StepGround", 1f, 0f, false, .5f);
                Check(!enemy.Alive && bike.transform.position.z > enemy.transform.position.z + 4f,
                    "fast motorcycle crossed an entire soldier between clear endpoints without a lethal impact");
                Check(game.Vehicles.All(v => v.Hull != null && v.Hull.enabled && !v.Hull.isTrigger), "missing solid hull");
                Debug.Log("IRONFRONT vehicle infantry contact PASS: walk through angled parked hull, forward and reverse damage, held contact, " +
                    "friendly pass, driver damage and kill credit, local CharacterController and host remote capsule, seated driver, slow contact, airborne clearance, swept motorcycle, all nine hull types.");
            }
            catch (Exception error) { Debug.LogError("IRONFRONT vehicle infantry contact FAIL: " + error); }
        }

        private static void PutBot(PrototypeBot bot, Vector3 p)
        {
            p.y = PrototypeLayout.HeightAt(p.x, p.z) + 1f;
            bot.transform.position = p;
        }

        private static Vector3 FindClearGround(PrototypeRuntime game)
        {
            for (int x = -210; x < 210; x += 20)
            for (int z = -210; z < 210; z += 20)
            {
                var p = new Vector2(x, z);
                if (!PrototypeLayout.Collides(p, 20f) && game.Vehicles.All(v => Vector2.Distance(v.MapPosition, p) > 30f) &&
                    game.Bots.All(b => Vector2.Distance(b.MapPosition, p) > 30f))
                    return new Vector3(x, PrototypeLayout.HeightAt(x, z) + .2f, z);
            }
            throw new Exception("No clear driving lane");
        }

        private static void Drive(PrototypeScoutVehicle scout, float speed, float throttle)
        {
            typeof(PrototypeScoutVehicle).GetProperty("Speed").SetValue(scout, speed);
            Invoke(scout, "Drive", throttle, 0f, .05f);
        }

        private static void Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, Private).Invoke(target, args);

        private static void Check(bool success, string detail)
        {
            if (!success) throw new Exception(detail);
        }
    }
}
