using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // The host owns position, damage, deaths and tickets. Guests submit only input.
    public sealed partial class PrototypeRemotePlayer : MonoBehaviour, IPrototypeInfantryBody
    {
        Collider IPrototypeInfantryBody.FootCollider => Alive && IsConnected ? hitbox : null;
        private const float WalkSpeed = 4.2f;
        private const float ReviveDuration = 4f;
        private PrototypeRuntime runtime;
        private PrototypeInfantryKit kit =
            new PrototypeInfantryKit(PrototypeInfantryClass.Assault);
        private CapsuleCollider hitbox;
        private PrototypeSoldierVisual visual;
        private float respawnAt;
        private float downedUntil;
        private float lastDownedClockAt;
        private bool rescueCalled;
        private float reviveStartedAt;
        private float lastRevivePulseAt;
        private PrototypeBot revivingMedic;
        internal PrototypeInfantryLean Lean { get; private set; }
        private float pitch;
        private float lastInputAt;
        private bool fireHeld;

        public PrototypeSlideState Slide { get; } = new PrototypeSlideState();
        public bool IsCrouched { get; private set; }
        public bool IsProne { get; private set; }
        private float lastMoveSpeed;
        private Vector3 travelVelocity;
        internal bool VisualAim { get; private set; }
        private bool remoteSprinting, queuedSprintShot;
        private float shotReadyAt;
        public int Id { get; private set; }
        public PrototypeTeam Team { get; private set; }
        public bool IsConnected { get; private set; } = true;
        public float Health { get; private set; } = 100f;
        public int Ammo => EquippedKit.Ammo;
        public int Reserve => EquippedKit.Reserve;
        public bool Alive => Health > 0f;
        public float RespawnRemaining => Alive ? 0f : Mathf.Max(0f, respawnAt - Time.time);
        public bool IsDowned
        {
            get { SyncDownedTimer(); return !Alive && downedUntil > Time.time; }
        }
        public float DownedRemaining
        {
            get { SyncDownedTimer(); return Alive ? 0f : Mathf.Max(0f, downedUntil - Time.time); }
        }
        public bool IsBeingRevived => IsDowned && HasFreshValidMedic();
        public float ReviveProgress => IsBeingRevived ?
            Mathf.Clamp01((Time.time - reviveStartedAt) / ReviveDuration) : 0f;
        public bool RescueCalled => rescueCalled;
        public Vector2 MapPosition => new Vector2(transform.position.x, transform.position.z);

        public void Initialize(PrototypeRuntime game, int id, PrototypeTeam team)
        {
            runtime = game;
            Lean = PrototypeInfantryLean.Create(transform);
            Id = id;
            Team = team;
            name = "Remote Player " + id;
            hitbox = gameObject.AddComponent<CapsuleCollider>();
            hitbox.center = new Vector3(0f, 0.9f, 0f);
            hitbox.height = 1.8f;
            hitbox.radius = 0.34f;
            visual = gameObject.AddComponent<PrototypeSoldierVisual>();
            visual.Initialize(game, team, PrototypeInfantryClass.Assault, -.3f);
            Respawn();
        }

        public void SetConnected(bool connected)
        {
            if (IsConnected == connected) return;
            IsConnected = connected;
            // A held trigger must not keep firing after its owner loses the socket.
            if (!connected) { queuedSprintShot = remoteSprinting = false; travelVelocity = Vector3.zero; LeaveSeat(); Lean.SetPose(0f, false); fireHeld = false; Slide.Reset(); lastMoveSpeed = 0f; }
        }

        // Called by the host after validating the connection's player ID. Never accepts
        // client position, health, hit target or claimed team as an authority source.
        public void ApplyInput(float forward, float side, float yaw, float aimPitch,
            bool sprint, bool fire, float dt, bool slidePress = false, bool aim = false, bool crouch = false, bool prone = false, int lean = 0)
        {
            if (runtime == null || runtime.IsNetworkReplica || !IsConnected ||
                !runtime.MatchStarted ||
                runtime.Match.Winner.HasValue || !Alive) return;
            if (!IsFinite(forward) || !IsFinite(side) || !IsFinite(yaw) ||
                !IsFinite(aimPitch) || !IsFinite(dt)) return;
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            transform.rotation = Quaternion.Euler(0f, Mathf.Repeat(yaw, 360f), 0f);
            pitch = Mathf.Clamp(aimPitch, -86f, 86f);
            if (Vehicle != null) { fireHeld=false; return; }
            fireHeld = fire;
            lastInputAt = Time.unscaledTime;
            Vector2 input = Vector2.ClampMagnitude(new Vector2(
                Mathf.Clamp(side, -1f, 1f), Mathf.Clamp(forward, -1f, 1f)), 1f);
            bool finished = Slide.EndsAt > 0f && !Slide.Active;
            if (finished) { IsCrouched = !Slide.StandExit; Slide.Finish(); }
            else if (!Slide.Active) { IsCrouched = crouch; IsProne = prone; }
            VisualAim = aim;
            bool canSprint = sprint && !fire && !aim && input.y > .1f && !IsCrouched && !IsProne;
            if (remoteSprinting && (fire || aim)) { shotReadyAt = Time.time + PrototypePlayer.SprintReadySeconds; queuedSprintShot = fire; }
            remoteSprinting = canSprint;
            Vector3 direction = (transform.right * input.x + transform.forward * input.y).normalized;
            if (slidePress && Slide.TryStart(lastMoveSpeed, direction, true, canSprint))
            { IsCrouched = true; IsProne = false; }
            if (Slide.Active)
            {
                if (aim || prone) Slide.Recover();
                if (Slide.Recovering && !Slide.ForcedExit)
                    Slide.StandExit = sprint && input.y > .1f && !fire && !aim && RemoteCanStand();
                if (!Slide.Recovering)
                    Slide.Direction = Quaternion.Euler(0, input.x * 25f * dt, 0) * Slide.Direction;
            }
            float speed = Slide.Active ? Slide.Speed : IsProne ? .85f : IsCrouched ? 2f :
                canSprint ? 6.6f : aim ? 2.73f : WalkSpeed;
            Vector3 desired = (transform.right * input.x + transform.forward * input.y) * speed;
            travelVelocity = Slide.Active ? Slide.Direction * speed : PrototypePlayer.ApproachTravel(travelVelocity, desired, dt);
            Vector3 delta = travelVelocity * dt;
            float height = IsProne ? .75f : Slide.Active ?
                Mathf.Lerp(1.15f, Slide.StandExit ? 1.8f : 1.15f, Slide.Recovery) : IsCrouched ? 1.15f : 1.8f;
            hitbox.height = height; hitbox.center = Vector3.up * height * .5f;
            Vector2 start = MapPosition;
            Vector2 end = start + new Vector2(delta.x, delta.z);
            bool blocked = PrototypeLayout.Collides(end, .38f) || PrototypeLayout.LineBlocked(start, end, .38f);
            if (!blocked && delta.sqrMagnitude > .000001f)
                foreach (RaycastHit hit in Physics.CapsuleCastAll(transform.position + Vector3.up * .35f,
                    transform.position + Vector3.up * Mathf.Max(.35f, height - .34f), .32f,
                    delta.normalized, delta.magnitude, PrototypeVehicleContact.InfantryMovementMask, QueryTriggerInteraction.Ignore))
                    if (!hit.collider.transform.IsChildOf(transform)) { blocked = true; break; }
            if (!blocked)
                transform.position = new Vector3(end.x, PrototypeLayout.HeightAt(end.x, end.y) + .3f, end.y);
            else if (Slide.Active) Slide.Recover(true);
            Lean.Advance(canSprint || Slide.Active || IsProne ? 0 : lean, IsCrouched, dt);
            if (blocked) travelVelocity = Vector3.zero;
            lastMoveSpeed = blocked || dt <= 0f ? 0f : delta.magnitude / dt;
        }

        private bool RemoteCanStand()
        {
            foreach (Collider collider in Physics.OverlapCapsule(transform.position + Vector3.up * .36f,
                transform.position + Vector3.up * 1.44f, .31f, PrototypeVehicleContact.InfantryMovementMask, QueryTriggerInteraction.Ignore))
                if (!collider.transform.IsChildOf(transform)) return false;
            return true;
        }

        public void ApplyNetworkSlide(PrototypeLanActor actor)
        {
            if (runtime == null || !runtime.IsNetworkReplica) return;
            VisualAim = actor.aiming;
            if (actor.rescueCalled && !rescueCalled) visual.SignalRescue();
            rescueCalled = actor.rescueCalled;
            Slide.ReadSnapshot(actor); IsCrouched = actor.crouched; IsProne = actor.prone;
            Lean.SetPose(Alive && IsConnected ? actor.lean : 0f, IsCrouched);
        }

        public PrototypeIncomingDamage LastIncomingDamage { get; private set; }
        public void TakeDamage(float amount) => TakeDamageFrom(amount, null);

        public void TakeDamageFrom(float amount, Vector3? sourcePosition)
        {
            if (runtime == null || runtime.IsNetworkReplica || !Alive ||
                runtime.Match.Winner.HasValue || !IsFinite(amount) || amount <= 0f) return;
            float previousHealth = Health;
            Health = Mathf.Max(0f, Health - amount);
            LastIncomingDamage = PrototypeIncomingDamage.Record(LastIncomingDamage, previousHealth - Health, sourcePosition);
            visual.ReactToHit(previousHealth - Health);
            if (Alive) return;
            LeaveSeat();
            Lean.SetPose(0f, false);
            Slide.Reset();
            runtime.Scores?.ResolveDefeat(this, Team);
            queuedSprintShot = remoteSprinting = false; travelVelocity = Vector3.zero;
            downedUntil = Time.time + 30f;
            ResetReviveTracking();
            rescueCalled = false;
            SetVisible(true);
            visual.SetDowned(true);
        }

        public void SetNetworkState(Vector3 position, float yaw, float health,
            bool alive, bool downed)
        {
            if (runtime == null || !runtime.IsNetworkReplica ||
                !IsFinite(position.x) || !IsFinite(position.y) || !IsFinite(position.z) ||
                !IsFinite(yaw) || !IsFinite(health)) return;
            transform.position = position;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (Alive && health < Health) visual.ReactToHit(Health - health);
            Health = alive ? Mathf.Clamp(health, 0.01f, 100f) : 0f;
            downedUntil = 0f;
            ResetReviveTracking();
            SetVisible((alive || downed) && Vehicle == null);
            visual.SetDowned(downed);
        }

        private void Update()
        {
            if (runtime == null || runtime.IsNetworkReplica ||
                !runtime.MatchStarted || runtime.Match.Winner.HasValue) return;
            if (!Alive)
            {
                SyncDownedTimer();
                if (downedUntil > 0f && Time.time >= downedUntil) Eliminate();
                return;
            }
            if (Vehicle != null)
            {
                if (!Vehicle.Alive || Vehicle.GetSeatOccupant(Seat) != this) LeaveSeat();
                else { transform.position = Vehicle.GetSeatPosition(Seat); SetVisible(false); return; }
            }
            if (Lean.Amount != 0f && Time.unscaledTime - lastInputAt > .2f)
                Lean.Advance(0, IsCrouched, Time.deltaTime);
            if (IsConnected && (fireHeld || queuedSprintShot) && Time.unscaledTime - lastInputAt <= .2f && Time.time >= shotReadyAt)
            { queuedSprintShot = false; Fire(); }
        }

        private bool HasValidMedic() => revivingMedic != null && revivingMedic.Alive &&
            revivingMedic.Team == Team && revivingMedic.Class == PrototypeInfantryClass.Medic &&
            Vector2.Distance(MapPosition, revivingMedic.MapPosition) <= 3.5f;

        private bool HasFreshValidMedic() => HasValidMedic() &&
            Time.time >= lastRevivePulseAt && Time.time - lastRevivePulseAt <= .25f;

        // Integrate only the interval covered by an actual recent medic pulse.
        // Properties also synchronize so component update order cannot let a
        // near-expiry casualty bleed out during a valid four-second rescue.
        private void SyncDownedTimer()
        {
            float now = Time.time;
            if (runtime != null && runtime.IsNetworkReplica)
            { lastDownedClockAt = now; return; }
            if (Alive || downedUntil <= 0f) { ResetReviveTracking(); return; }
            if (HasValidMedic() && now >= lastDownedClockAt)
            {
                float pauseFrom = Mathf.Max(lastDownedClockAt, lastRevivePulseAt);
                float pauseUntil = Mathf.Min(now, lastRevivePulseAt + .25f);
                downedUntil += Mathf.Max(0f, pauseUntil - pauseFrom);
            }
            lastDownedClockAt = now;
            if (!HasFreshValidMedic()) ResetReviveTracking();
        }

        private void ResetReviveTracking()
        {
            revivingMedic = null; reviveStartedAt = lastRevivePulseAt = 0f;
            lastDownedClockAt = Time.time;
        }

        public void RequestRescue()
        {
            if (IsConnected && IsDowned) { rescueCalled = true; visual.SignalRescue(); }
        }

        public void GiveUp(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f) return;
            SyncDownedTimer();
            if (!IsConnected) return;
            if (IsDowned) downedUntil -= Mathf.Clamp(dt, 0f, .15f) * 12f;
            if (downedUntil > 0f && Time.time >= downedUntil) Eliminate();
        }

        public void GiveUpImmediately()
        {
            if (IsConnected && IsDowned) Eliminate();
        }

        public bool TryRevive(PrototypeBot medic)
        {
            if (runtime == null || runtime.IsNetworkReplica || !IsDowned ||
                medic == null || !medic.Alive || medic.Team != Team ||
                medic.Class != PrototypeInfantryClass.Medic ||
                Vector2.Distance(MapPosition, medic.MapPosition) > 3.5f) return false;
            if (revivingMedic != medic && HasFreshValidMedic()) return false;
            if (revivingMedic != medic)
            {
                revivingMedic = medic;
                reviveStartedAt = Time.time;
            }
            lastRevivePulseAt = Time.time;
            lastDownedClockAt = Time.time;
            if (Time.time - reviveStartedAt < ReviveDuration) return false;
            downedUntil = 0f;
            ResetReviveTracking();
            rescueCalled = false;
            revivingMedic = null;
            Health = 55f;
            runtime.Scores?.BeginLife(this);
            SetVisible(true);
            visual.SetDowned(false);
            return true;
        }

        private void Eliminate()
        {
            if (respawnAt > 0f || runtime == null || runtime.IsNetworkReplica) return;
            downedUntil = 0f;
            ResetReviveTracking();
            rescueCalled = false;
            revivingMedic = null;
            runtime.Match.RecordDeath(Team);
            respawnAt = Time.time + PrototypeDeployment.WaveSeconds;
            SetVisible(false);
        }

        public bool TryDeploy(string locationId, PrototypeLoadout selection = null)
        {
            if (runtime == null || runtime.IsNetworkReplica || !IsConnected || Alive ||
                downedUntil > 0f ||
                !runtime.MatchStarted || runtime.Match.Winner.HasValue ||
                !PrototypeDeployment.TryResolve(runtime, Team, locationId, true,
                    out Vector2 point, out var vehicle, RespawnRemaining, this)) return false;
            if (vehicle != null)
            {
                if (!(vehicle is IPrototypeSeatedVehicle carrier) || !int.TryParse(locationId.Split('-')[2], out int seat) ||
                    !carrier.TryReservePassenger(this, seat)) return false;
                Vehicle = carrier; Seat = seat;
            }
            PrototypeDeployment.ConsumeRally(runtime, locationId, this);
            ApplyKit(selection ?? Loadout);
            Respawn(point);
            return true;
        }

        private void Respawn()
        {
            Respawn(Team == PrototypeTeam.Blue ?
                PrototypeLayout.BlueBase : PrototypeLayout.RedBase);
        }

        private void Respawn(Vector2 spawn)
        {
            transform.position = new Vector3(spawn.x,
                PrototypeLayout.HeightAt(spawn.x, spawn.y) + 0.3f, spawn.y);
            transform.rotation = Quaternion.Euler(0f,
                Team == PrototypeTeam.Blue ? 48f : 228f, 0f);
            Health = 100f;
            Lean.SetPose(0f, false);
            visual.ResetBodyMotion();
            VisualAim = queuedSprintShot = remoteSprinting = false; shotReadyAt=0f; travelVelocity=Vector3.zero;
            Slide.Reset(); IsCrouched = IsProne = false; lastMoveSpeed = 0f;
            runtime.Scores?.BeginLife(this);
            downedUntil = 0f;
            ResetReviveTracking();
            rescueCalled = false;
            revivingMedic = null;
            respawnAt = 0f;
            kit.ResetForSpawn();
            fireHeld = false;
            SetVisible(true);
            visual.SetDowned(false);
        }

        private void SetVisible(bool visible)
        {
            if (visual != null) visual.SetVisible(visible);
            if (hitbox != null) hitbox.enabled = visible && Alive;
        }

        private void Fire()
        {
            if (!EquippedKit.TryFire(Time.time)) return;
            PrototypeWeaponDefinition weapon = EquippedKit.Weapon;
            Vector3 origin = Lean.Amount != 0f ? Lean.transform.position - Vector3.up * .10f :
                transform.position + Vector3.up * 1.55f;
            Vector3 direction = Quaternion.Euler(pitch, transform.eulerAngles.y, 0f) *
                Vector3.forward;
            PrototypeBallisticProjectile.LaunchBullet(runtime, Team, transform,
                origin, direction, weapon, muzzleSocket: visual != null ? visual.FirearmMuzzle : null);
        }

        private static bool IsFinite(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
