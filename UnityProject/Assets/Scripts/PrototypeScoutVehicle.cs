using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // The first drivable ground vehicle slice. Positions and combat are kept in
    // the same world coordinates as PrototypeLayout and the browser R4 SCOUT.
    public sealed class PrototypeScoutVehicle : MonoBehaviour, IPrototypeSeatedVehicle,
        IPrototypeWeaponAim, IPrototypeArmoredVehicle
    {
        private const float MaxHealth = 180f;
        private const float MaxForward = 22f;
        private const float MaxReverse = 9f;
        private const float Acceleration = 13f;
        private const float TurnRate = 1.6f; // radians per second
        private const float Clearance = 2.1f;
        private const float GunDamage = 22f;
        private const float GunInterval = 0.22f;
        private const float GunRange = 110f;
        private const float GunVelocity = 430f;

        private PrototypeRuntime runtime;
        private PrototypeVehicleSeats seats;
        private bool aiControlled;
        private float nextShot;
        private float nextPlan;
        private float blockedUntil;
        private int routeIndex;
        private readonly List<Vector2> route = new List<Vector2>();
        private Vector2 goal;
        private BoxCollider hullCollider;
        private Transform turret;
        private Transform barrelPivot;
        private Transform gunMuzzle;
        private Renderer[] renderers;
        private GameObject artRoot;
        private float wheelSteering;
        public bool HasAuthoredArt => artRoot != null;

        public string VehicleName => "R4 SCOUT";
        private readonly PrototypeVehicleContact infantryContact = new PrototypeVehicleContact();
        public BoxCollider Hull => hullCollider;
        public PrototypeTeam Team { get; private set; }
        public bool Alive => Health > 0f;
        public bool IsActiveThreat => aiControlled || Occupant != null;
        public bool DriverCanFire => true;
        public float Health { get; private set; }
        public float MaximumHealth => MaxHealth;
        public int ArmorRating => 3;
        public float Speed { get; private set; }
        public bool EngineRunning => Alive && (Driver != null || aiControlled);
        public Vector2 MapPosition => new Vector2(transform.position.x, transform.position.z);
        public Transform VehicleTransform => transform;
        public PrototypePlayer Driver => seats?.Driver;
        public PrototypePlayer Occupant => seats?.Player;
        public int SeatCount => seats?.SeatCount ?? 2;
        public int PlayerSeat => seats?.PlayerSeat ?? -1;
        public PrototypeVehicleSeatRole PlayerSeatRole => seats != null ? seats.PlayerRole :
            PrototypeVehicleSeatRole.Driver;
        public bool SeatCanDrive => Alive && seats != null && seats.CanDrive;
        public bool SeatCanFire => Alive && seats != null && seats.CanFire;
        public MonoBehaviour GetSeatOccupant(int seat) => seats?.GetOccupant(seat);
        public string GetSeatName(int seat) => seats != null ? seats.GetName(seat) : "DRIVER";
        public bool PlayerControlsWeapon => SeatCanFire;
        public Transform WeaponMuzzle => gunMuzzle;
        public float WeaponRange => GunRange;
        public Vector3 SeatPosition => GetSeatPosition(PlayerSeat);
        public Vector3 CameraPosition => GetSeatCameraPosition(PlayerSeat);
        public Vector3 GetSeatPosition(int seat) => transform.TransformPoint(
            HasAuthoredArt ? new Vector3(seat == 1 ? .6f : -.6f, 1.3f, .65f) : seat == 1 ? new Vector3(.45f, .55f, -.3f) : new Vector3(-.45f, .24f, -.55f));
        public Vector3 GetSeatCameraPosition(int seat) => turret.TransformPoint(
            HasAuthoredArt ? new Vector3(seat == 1 ? .3f : -.45f, .85f, .50f) : new Vector3(seat == 1 ? .32f : -.36f, .32f, .66f));
        public Vector3 ExitPosition
        {
            get
            {
                Vector3[] offsets =
                {
                    new Vector3(-4.2f, 0f, -0.7f),
                    new Vector3(4.2f, 0f, -0.7f),
                    new Vector3(0f, 0f, -5.2f),
                    new Vector3(0f, 0f, 5.2f)
                };
                foreach (Vector3 offset in offsets)
                {
                    Vector3 candidate = transform.TransformPoint(offset);
                    Vector2 map = new Vector2(candidate.x, candidate.z);
                    if (!PrototypeLayout.Collides(map, 0.55f))
                        return new Vector3(map.x, PrototypeLayout.HeightAt(map.x, map.y) + 0.3f, map.y);
                }
                // A vehicle can only drive into a point clear by 2.1 m. The
                // fallback keeps the player outside the hull if every side is obstructed.
                Vector3 behind = transform.TransformPoint(new Vector3(0f, 0f, -5.2f));
                return new Vector3(behind.x, PrototypeLayout.HeightAt(behind.x, behind.z) + 0.3f, behind.z);
            }
        }

        public void Initialize(PrototypeRuntime game, PrototypeTeam team,
            Vector2 spawn, bool controlledByAi)
        {
            runtime = game;
            Team = team;
            aiControlled = controlledByAi;
            Health = MaxHealth;
            runtime.Scores?.BeginLife(this);
            goal = spawn;
            transform.position = GroundPosition(spawn);
            transform.rotation = Quaternion.Euler(0f, team == PrototypeTeam.Blue ? 0f : 180f, 0f);
            BuildModel();
            seats = new PrototypeVehicleSeats(this, game, 2, true);
            PrototypeVehicleEngineAudio.Attach(gameObject, game, this, PrototypeEngineSound.LightDiesel, MaxForward);
        }

        public void ApplyNetworkState(Vector3 position, float yaw, float health, bool alive)
        {
            if (runtime == null || !runtime.IsNetworkReplica ||
                float.IsNaN(position.x) || float.IsNaN(position.y) || float.IsNaN(position.z) ||
                float.IsNaN(yaw) || float.IsNaN(health) ||
                float.IsInfinity(position.x) || float.IsInfinity(position.y) ||
                float.IsInfinity(position.z) || float.IsInfinity(yaw) ||
                float.IsInfinity(health)) return;
            transform.position = position;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            bool wasAlive = Alive;
            Health = alive ? Mathf.Clamp(health, 0.01f, MaxHealth) : 0f;
            if (!wasAlive && Alive) runtime.Scores?.BeginLife(this);
            Speed = 0f;
            if (hullCollider != null) hullCollider.enabled = alive;
            if (renderers != null)
                foreach (Renderer visual in renderers) visual.enabled = alive;
            if (artRoot != null) artRoot.SetActive(alive);
        }

        public bool TrySetDriver(PrototypePlayer player) => TrySetPlayerSeat(player, 0);

        public bool TryReservePassenger(PrototypeRemotePlayer peer, int seat) =>
            peer != null && peer.Team == Team && !runtime.IsNetworkReplica && seats.TryReserve(seat, peer);

        public void ApplyRemoteControls(PrototypeRemotePlayer peer, PrototypeLanInput input, float dt)
        {
            if (!seats.Controls(peer)) return;
            Vector3 direction = Quaternion.Euler(input.pitch,input.yaw,0f)*Vector3.forward;
            Vector3 target = GetSeatCameraPosition(peer.Seat) + direction*GunRange;
            if (peer.Seat==0) Drive(input.forward,input.side,dt);
            if (!seats.SeatArmed(peer.Seat)) return;
            AimTurretAt(target,dt);
            if (input.fire) FirePlayerGunForSeat(true);
        }
        public void ReleasePassenger(PrototypeRemotePlayer peer) => seats.Release(peer);

        public bool TrySetPlayerSeat(PrototypePlayer player, int seat)
        {
            int previousSeat = PlayerSeat;
            if (seats == null || !seats.TrySetPlayerSeat(player, seat)) return false;
            if (previousSeat != seat) Speed = 0f;
            return true;
        }

        public void RemoveDriver(PrototypePlayer player)
        {
            if (Occupant != player) return;
            seats.RemovePlayer(player);
            Speed = 0f;
            nextPlan = 0f;
            blockedUntil = 0f;
            route.Clear();
            routeIndex = 0;
        }

        public void TakeDamage(float amount)
        {
            if (runtime == null || runtime.IsNetworkReplica || !Alive || !runtime.MatchStarted ||
                runtime.Match.Winner.HasValue || amount <= 0f) return;
            Health = Mathf.Max(0f, Health - amount);
            if (Alive) return;
            runtime.Scores?.ResolveDefeat(this, Team);
            Speed = 0f;
            PrototypePlayer occupant = Occupant;
            if (occupant != null) occupant.ForceExitVehicle();
            seats.Clear();
            PrototypeCombatFeedback.Explosion(runtime,
                transform.position + Vector3.up, 3.5f,
                PrototypeCombatSound.TankExplosion);
            if (hullCollider != null) hullCollider.enabled = false;
            foreach (Renderer visual in renderers) visual.enabled = false;
            if (artRoot != null) artRoot.SetActive(false);
            runtime.Match.RecordVehicleLoss(Team);
        }

        public bool Repair(float amount)
        {
            if (runtime == null || runtime.IsNetworkReplica || !Alive ||
                !runtime.MatchStarted || amount <= 0f || Health >= MaxHealth) return false;
            Health = Mathf.Min(MaxHealth, Health + amount);
            return true;
        }

        private void Update()
        {
            if (runtime == null || runtime.IsNetworkReplica || !runtime.MatchStarted || !Alive ||
                runtime.Match.Winner.HasValue) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (seats.HasRemoteDriver && Occupant == null) return;
            if (Occupant != null)
            {
                if (!Occupant.Alive)
                {
                    Occupant.ForceExitVehicle();
                    return;
                }
                if (runtime.ScoreboardOpen)
                {
                    if (SeatCanDrive) Drive(0f, 0f, dt);
                    return;
                }
                if (Cursor.lockState != CursorLockMode.Locked) return;
                ApplyPlayerInput(Input.GetAxisRaw("Vertical"),
                    Input.GetAxisRaw("Horizontal"), Input.GetMouseButton(0), dt);
            }
            else if (aiControlled)
            {
                UpdateAi(dt);
            }
            else
            {
                Speed = Mathf.MoveTowards(Speed, 0f, Acceleration * dt);
            }
        }

        private void ApplyPlayerInput(float throttle, float steering, bool fire, float dt)
        {
            if (runtime.ScoreboardOpen) return;
            if (SeatCanDrive) Drive(throttle, steering, dt);
            else if (!seats.HasRemoteDriver) Speed = Mathf.MoveTowards(Speed, 0f, Acceleration * dt);
            if (!SeatCanFire) return;
            if (Occupant.ViewCamera != null)
                AimTurretAt(PrototypeVehicleAim.CameraTarget(
                    Occupant.ViewCamera, transform, GunRange), dt);
            if (fire) FirePlayerGun();
        }

        private void Drive(float throttle, float steering, float dt)
        {
            Quaternion startRotation = transform.rotation;
            wheelSteering = Mathf.MoveTowards(wheelSteering, Mathf.Clamp(steering, -1f, 1f), dt * 4f);
            float desired = Mathf.Clamp(throttle, -1f, 1f) *
                (throttle < 0f ? MaxReverse : MaxForward);
            float acceleration = Mathf.Abs(throttle) < 0.05f ? Acceleration * 1.5f : Acceleration;
            Speed = Mathf.MoveTowards(Speed, desired, acceleration * dt);
            if (Mathf.Abs(Speed) < 0.05f) Speed = 0f;

            float steerFactor = Mathf.Clamp01(Mathf.Abs(Speed) / 4f);
            if (steerFactor > 0f)
                transform.Rotate(0f, steering * TurnRate * Mathf.Rad2Deg *
                    steerFactor * Mathf.Sign(Speed) * dt, 0f, Space.World);

            Vector2 start = MapPosition;
            Vector3 delta = transform.forward * (Speed * dt);
            Vector2 end = start + new Vector2(delta.x, delta.z);
            if (!ClearSegment(start, end) ||
                PrototypeVehicleSpace.BlockedByAnother(runtime, this, end, Clearance))
            {
                Speed = 0f;
                return;
            }
            infantryContact.Advance(runtime, this, startRotation, GroundPosition(end), dt);
        }

        private static bool ClearSegment(Vector2 from, Vector2 to) =>
            !PrototypeLayout.Collides(to, Clearance) &&
            !PrototypeLayout.LineBlocked(from, to, Clearance);

        private static Vector3 GroundPosition(Vector2 point) =>
            new Vector3(point.x, PrototypeLayout.HeightAt(point.x, point.y) + 0.2f, point.y);

        private void FirePlayerGun() => FirePlayerGunForSeat(false);

        private void FirePlayerGunForSeat(bool authorizedRemote)
        {
            if (Time.time < nextShot || (!authorizedRemote && (!SeatCanFire || Occupant.ViewCamera == null))) return;
            nextShot = Time.time + GunInterval;
            Vector3 muzzle = gunMuzzle.position;
            PrototypeBallisticProjectile.LaunchMountedRound(runtime, Team, transform,
                muzzle, gunMuzzle.forward, GunVelocity, GunRange, GunDamage);
        }

        private void UpdateAi(float dt)
        {
            Vector2 enemy = FindVisibleEnemy(out PrototypeBot bot,
                out PrototypePlayer player, out IPrototypeVehicle vehicle,
                out PrototypeRemotePlayer remote);
            bool seesEnemy = bot != null || player != null || vehicle != null || remote != null;
            if (seesEnemy && Time.time >= nextShot)
            {
                nextShot = Time.time + GunInterval;
                Vector3 muzzle = gunMuzzle.position;
                Vector3 impact = new Vector3(enemy.x,
                    PrototypeLayout.HeightAt(enemy.x, enemy.y) +
                    (vehicle != null ? 1.5f : player != null || remote != null ? 1.65f : 1.3f), enemy.y);
                float flight = Vector3.Distance(muzzle, impact) / GunVelocity;
                impact.y -= Physics.gravity.y * 0.5f * flight * flight;
                if (Random.value >= 0.65f)
                    impact += Vector3.Cross(Vector3.up, impact - muzzle).normalized *
                        (Random.value < .5f ? -8f : 8f);
                AimTurretAt(impact, float.PositiveInfinity);
                PrototypeBallisticProjectile.LaunchMountedRound(runtime, Team, transform,
                    gunMuzzle.position, gunMuzzle.forward, GunVelocity, GunRange,
                    GunDamage * .35f);
            }

            if (Time.time >= nextPlan)
            {
                nextPlan = Time.time + 2f;
                goal = SelectObjective();
                route.Clear();
                route.AddRange(PlanVehicleRoute(MapPosition, goal));
                routeIndex = 0;
            }

            if (route.Count == 0 && !ClearSegment(MapPosition, goal))
            {
                Drive(0f, 0f, dt);
                return;
            }
            Vector2 destination = goal;
            while (routeIndex < route.Count &&
                Vector2.Distance(MapPosition, route[routeIndex]) < 6f) routeIndex++;
            if (routeIndex < route.Count) destination = route[routeIndex];
            if (Vector2.Distance(MapPosition, destination) < 15f)
            {
                Drive(0f, 0f, dt);
                return;
            }
            Vector2 heading = destination - MapPosition;
            float desiredYaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
            float angle = Mathf.DeltaAngle(transform.eulerAngles.y, desiredYaw);
            float steer = Mathf.Clamp(angle / 35f, -1f, 1f);
            // Slow before large turns so a waypoint beyond cover does not make
            // the scout sweep its front corner into the cover on a wide arc.
            float throttle = Mathf.Abs(angle) > 65f ? 0.35f : 1f;
            if (Time.time < blockedUntil)
            {
                throttle = -0.7f;
                steer = -steer;
            }
            Vector2 before = MapPosition;
            Drive(throttle, steer, dt);
            if (throttle > 0f && Vector2.Distance(before, MapPosition) < 0.01f &&
                Mathf.Abs(Speed) < 0.01f)
            {
                blockedUntil = Time.time + 1.1f;
                nextPlan = Mathf.Min(nextPlan, Time.time + 1.2f);
            }
        }

        private Vector2 SelectObjective()
        {
            Vector2 selected = MapPosition;
            float best = float.PositiveInfinity;
            foreach (PrototypeCapturePoint point in runtime.Match.Points)
            {
                if (point.Owner == Team) continue;
                Vector2 destination = point.Definition.Position;
                if (PrototypeLayout.Collides(destination, Clearance)) continue;
                float score = Vector2.Distance(MapPosition, destination);
                // Prefer a nearby objective over crossing the whole map.
                if (point.Owner.HasValue) score *= 0.9f;
                if (score >= best) continue;
                best = score;
                selected = destination;
            }
            return selected;
        }

        // Vehicle-sized A* avoids feeding a 2.1 m hull the pedestrian route's
        // 1.12 m clearance. Every planned edge and smoothing shortcut uses the
        // same clearance test as actual driving.
        private static List<Vector2> PlanVehicleRoute(Vector2 start, Vector2 end)
        {
            var result = new List<Vector2>();
            if (ClearSegment(start, end)) { result.Add(end); return result; }
            const int count = PrototypeLayout.MapSize / 16;
            const int total = count * count;
            var points = new Vector2[total];
            var walkable = new bool[total];
            for (int index = 0; index < total; index++)
            {
                points[index] = new Vector2((index % count + 0.5f) * 16f - PrototypeLayout.HalfMap,
                    (index / count + 0.5f) * 16f - PrototypeLayout.HalfMap);
                walkable[index] = !PrototypeLayout.Collides(points[index], Clearance);
            }
            int first = VisibleVehicleNode(start, points, walkable);
            int last = VisibleVehicleNode(end, points, walkable);
            if (first < 0 || last < 0) return result;

            var cost = new float[total];
            var previous = new int[total];
            var closed = new bool[total];
            var open = new List<int> { first };
            var queued = new bool[total];
            for (int i = 0; i < total; i++) { cost[i] = float.PositiveInfinity; previous[i] = -1; }
            cost[first] = 0f;
            queued[first] = true;
            int scanned = 0;
            while (open.Count > 0 && scanned++ < total)
            {
                int best = 0;
                float bestScore = float.PositiveInfinity;
                for (int i = 0; i < open.Count; i++)
                {
                    int candidate = open[i];
                    float score = cost[candidate] +
                        Vector2.Distance(points[candidate], points[last]);
                    if (score >= bestScore) continue;
                    best = i;
                    bestScore = score;
                }
                int current = open[best];
                open.RemoveAt(best);
                queued[current] = false;
                if (current == last) break;
                closed[current] = true;
                int cx = current % count;
                int cz = current / count;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int x = cx + dx, z = cz + dz;
                        if (x < 0 || z < 0 || x >= count || z >= count) continue;
                        int next = z * count + x;
                        if (!walkable[next] || closed[next] ||
                            !ClearSegment(points[current], points[next])) continue;
                        float alternate = cost[current] +
                            Vector2.Distance(points[current], points[next]);
                        if (alternate >= cost[next]) continue;
                        cost[next] = alternate;
                        previous[next] = current;
                        if (!queued[next]) { open.Add(next); queued[next] = true; }
                    }
            }
            if (first != last && previous[last] < 0) return result;
            var raw = new List<Vector2> { end };
            for (int at = last; at != first; at = previous[at])
                raw.Add(points[at]);
            raw.Add(points[first]);
            raw.Reverse();
            Vector2 cursor = start;
            for (int index = 0; index < raw.Count;)
            {
                int furthest = -1;
                for (int test = raw.Count - 1; test >= index; test--)
                    if (ClearSegment(cursor, raw[test])) { furthest = test; break; }
                if (furthest < 0) return new List<Vector2>();
                cursor = raw[furthest];
                result.Add(cursor);
                index = furthest + 1;
            }
            return result;
        }

        private static int VisibleVehicleNode(Vector2 point, Vector2[] nodes, bool[] walkable)
        {
            int selected = -1;
            float nearest = 80f * 80f;
            for (int index = 0; index < nodes.Length; index++)
            {
                if (!walkable[index]) continue;
                float distance = (nodes[index] - point).sqrMagnitude;
                if (distance >= nearest || !ClearSegment(point, nodes[index])) continue;
                nearest = distance;
                selected = index;
            }
            return selected;
        }

        private Vector2 FindVisibleEnemy(out PrototypeBot selectedBot,
            out PrototypePlayer selectedPlayer, out IPrototypeVehicle selectedVehicle,
            out PrototypeRemotePlayer selectedRemote)
        {
            selectedBot = null;
            selectedPlayer = null;
            selectedVehicle = null;
            selectedRemote = null;
            Vector2 selected = Vector2.zero;
            float nearest = GunRange;
            if (runtime.Player != null && runtime.Player.Team != Team && runtime.Player.Alive)
            {
                IPrototypeVehicle playerVehicle = runtime.Player.CurrentVehicle;
                if (playerVehicle != null && playerVehicle.Alive)
                {
                    Vector2 point = playerVehicle.MapPosition;
                    float distance = Vector2.Distance(MapPosition, point);
                    if (distance < nearest && !PrototypeLayout.SightBlocked(MapPosition, point, 0.1f))
                    {
                        nearest = distance;
                        selected = point;
                        selectedVehicle = playerVehicle;
                    }
                }
                else
                {
                    Vector2 point = runtime.Player.MapPosition;
                    float distance = Vector2.Distance(MapPosition, point);
                    if (distance < nearest && !PrototypeLayout.SightBlocked(MapPosition, point, 0.1f))
                    {
                        nearest = distance;
                        selected = point;
                        selectedPlayer = runtime.Player;
                    }
                }
            }
            foreach (PrototypeRemotePlayer candidate in runtime.RemotePlayers)
            {
                if (candidate == null || !candidate.Alive || candidate.Team == Team) continue;
                Vector2 point = candidate.MapPosition;
                float distance = Vector2.Distance(MapPosition, point);
                if (distance >= nearest ||
                    PrototypeLayout.SightBlocked(MapPosition, point, 0.1f)) continue;
                nearest = distance;
                selected = point;
                selectedBot = null;
                selectedPlayer = null;
                selectedVehicle = null;
                selectedRemote = candidate;
            }
            foreach (PrototypeBot candidate in runtime.Bots)
            {
                if (!candidate.Alive || candidate.IsPassenger || candidate.Team == Team) continue;
                Vector2 point = candidate.MapPosition;
                float distance = Vector2.Distance(MapPosition, point);
                if (distance >= nearest || PrototypeLayout.SightBlocked(MapPosition, point, 0.1f)) continue;
                nearest = distance;
                selected = point;
                selectedBot = candidate;
                selectedPlayer = null;
                selectedVehicle = null;
                selectedRemote = null;
            }
            foreach (IPrototypeVehicle candidate in runtime.Vehicles)
            {
                // Empty parking bays are not tactical threats. This also gives
                // the player time to reach the blue scout after deployment.
                if (ReferenceEquals(candidate, this) || !candidate.Alive ||
                    candidate.Team == Team || !candidate.IsActiveThreat) continue;
                Vector2 point = candidate.MapPosition;
                float distance = Vector2.Distance(MapPosition, point);
                if (distance >= nearest || PrototypeLayout.SightBlocked(MapPosition, point, 0.1f)) continue;
                nearest = distance;
                selected = point;
                selectedBot = null;
                selectedPlayer = null;
                selectedVehicle = candidate;
                selectedRemote = null;
            }
            return selected;
        }

        private void AimTurretAt(Vector3 worldPoint, float dt)
        {
            PrototypeVehicleAim.Turn(turret, barrelPivot, worldPoint,
                95f * dt, 70f * dt, -15f, 40f);
        }

        private void BuildModel()
        {
            hullCollider = PrototypeVehicleContact.CreateHull(gameObject);
            hullCollider.center = new Vector3(0f, 1.0f, 0f);
            hullCollider.size = new Vector3(3.6f, 1.9f, 4.4f);
            Material body = Team == PrototypeTeam.Blue ? runtime.BlueMaterial : runtime.RedMaterial;
            Material trim = Team == PrototypeTeam.Blue ?
                runtime.BlueTrimMaterial : runtime.RedTrimMaterial;
            AddVisual("Armored chassis", PrimitiveType.Cube, new Vector3(0f, 0.85f, 0f),
                new Vector3(3.4f, 0.7f, 4.2f), body, transform);
            AddVisual("Sloped hood", PrimitiveType.Cube, new Vector3(0f, 1.26f, 1.15f),
                new Vector3(2.8f, 0.35f, 1.5f), body, transform);
            AddVisual("Cabin", PrimitiveType.Cube, new Vector3(0f, 1.45f, -0.7f),
                new Vector3(2.4f, 0.6f, 1.65f), body, transform);
            AddVisual("Cabin windshield", PrimitiveType.Cube,
                new Vector3(0f, 1.57f, .17f), new Vector3(2.12f, .36f, .055f),
                runtime.GlassMaterial, transform);
            AddVisual("Roof armor", PrimitiveType.Cube,
                new Vector3(0f, 1.80f, -.72f), new Vector3(2.62f, .12f, 1.75f),
                trim, transform);
            AddVisual("Engine grille", PrimitiveType.Cube,
                new Vector3(0f, 1.04f, 2.08f), new Vector3(1.50f, .27f, .06f),
                runtime.GunMaterial, transform);
            for (int side = -1; side <= 1; side += 2)
            {
                AddVisual("Side armor", PrimitiveType.Cube,
                    new Vector3(side * 1.55f, 1.02f, -.15f),
                    new Vector3(.16f, .46f, 3.25f), body, transform);
                AddVisual("Door glass", PrimitiveType.Cube,
                    new Vector3(side * 1.225f, 1.56f, -.64f),
                    new Vector3(.055f, .28f, .77f), runtime.GlassMaterial, transform);
                AddVisual("Door handle", PrimitiveType.Cube,
                    new Vector3(side * 1.34f, 1.25f, -.64f),
                    new Vector3(.07f, .055f, .25f), runtime.GunMaterial, transform);
                AddVisual("Front lamp", PrimitiveType.Cube,
                    new Vector3(side * 1.22f, 1.04f, 2.14f),
                    new Vector3(.38f, .20f, .10f), runtime.LampMaterial, transform);
                AddVisual("Rear lamp", PrimitiveType.Cube,
                    new Vector3(side * 1.18f, .88f, -2.13f),
                    new Vector3(.27f, .15f, .09f), trim, transform);
            }
            AddVisual("Front bumper", PrimitiveType.Cube, new Vector3(0f, 0.55f, 2.15f),
                new Vector3(3.55f, 0.22f, 0.25f), runtime.GunMaterial, transform);
            AddVisual("Rear bumper", PrimitiveType.Cube, new Vector3(0f, 0.55f, -2.15f),
                new Vector3(3.55f, 0.22f, 0.25f), runtime.GunMaterial, transform);
            for (int side = -1; side <= 1; side += 2)
                for (int axle = -1; axle <= 1; axle += 2)
                {
                    GameObject wheel = AddVisual("Wheel", PrimitiveType.Cylinder,
                        new Vector3(side * 1.65f, 0.48f, axle * 1.25f),
                        new Vector3(0.77f, 0.22f, 0.77f), runtime.GunMaterial, transform);
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    GameObject hub = AddVisual("Wheel hub", PrimitiveType.Cylinder,
                        new Vector3(side * 1.78f, .48f, axle * 1.25f),
                        new Vector3(.31f, .04f, .31f), trim, transform);
                    hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            var turretObject = new GameObject("MG turret");
            turret = turretObject.transform;
            turret.SetParent(transform, false);
            turret.localPosition = new Vector3(0.35f, 1.86f, -0.2f);
            AddVisual("Turret ring", PrimitiveType.Cylinder, Vector3.zero,
                new Vector3(0.52f, 0.15f, 0.52f), runtime.GunMaterial, turret);
            barrelPivot = new GameObject("Elevating MG").transform;
            barrelPivot.SetParent(turret, false);
            barrelPivot.localPosition = new Vector3(0f, .15f, .36f);
            AddVisual("Armored gun shield", PrimitiveType.Cube,
                Vector3.zero, new Vector3(.62f, .38f, .16f),
                trim, barrelPivot);
            AddVisual("Machine gun", PrimitiveType.Cube, new Vector3(0f, .07f, .36f),
                new Vector3(0.22f, 0.22f, 1.55f), runtime.GunMaterial, barrelPivot);
            AddVisual("Muzzle", PrimitiveType.Cylinder,
                new Vector3(0f, .07f, 1.12f), new Vector3(.14f, .10f, .14f),
                runtime.GunMaterial, barrelPivot).transform.localRotation =
                Quaternion.Euler(90f, 0f, 0f);
            gunMuzzle = new GameObject("MG bore").transform;
            gunMuzzle.SetParent(barrelPivot, false);
            gunMuzzle.localPosition = new Vector3(0f, .07f, 1.22f);
            renderers = GetComponentsInChildren<Renderer>();
            TryAttachAuthoredArt();
        }

        private void TryAttachAuthoredArt()
        {
            var prefab = Resources.Load<GameObject>("Vehicles/R4_" + (Team == PrototypeTeam.Blue ? "Blue" : "Red"));
            if (prefab == null) return;
            var instance = Instantiate(prefab, transform, false); instance.name = "R4 authored art";
            var rig = instance.GetComponent<PrototypeVehicleArtRig>();
            if (rig == null || !rig.BindLight(turret, barrelPivot, () => wheelSteering)) { Destroy(instance); return; }
            rig.CalibrateWeapon(turret, barrelPivot, gunMuzzle);
            hullCollider.center = rig.HullCenter; hullCollider.size = rig.HullSize;
            foreach (var renderer in renderers) renderer.enabled = false;
            artRoot = instance; renderers = instance.GetComponentsInChildren<Renderer>(true);
        }

        private static GameObject AddVisual(string label, PrimitiveType shape,
            Vector3 position, Vector3 scale, Material material, Transform parent)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = label;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            Collider collider = part.GetComponent<Collider>();
            if (collider != null) { collider.enabled = false; Destroy(collider); }
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }
    }
}
