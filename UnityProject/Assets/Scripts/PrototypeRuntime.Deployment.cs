using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeRuntime
    {
        private readonly Dictionary<int, Vector2> squadMarks = new Dictionary<int, Vector2>();
        private PrototypeLanActor ownDeploymentState;
        private int lastRefused;
        private Camera arrivalCamera;
        private float arrivalStarted;
        private Vector3 arrivalFrom;

        internal void SendDeploymentAction(string action) { if (IsNetworkReplica && SupportsDeployment) lan.SendDeploy(action); }
        public int LocalDeploymentId => lan?.LocalId ?? -1;
        public int DeploymentSquad { get; private set; }
        internal bool DeploymentConnected => !IsNetworkReplica || lan?.IsConnected==true;
        public bool SupportsDeployment => ownDeploymentState?.operations == true;
        public float DeploymentElapsed => IsNetworkReplica ? ownDeploymentState?.elapsed ?? 0f : Match.Elapsed;
        internal IPrototypeSeatedVehicle GuestVehicle => RidingAsGuest && ownDeploymentState.vehicleIndex >= 0 && ownDeploymentState.vehicleIndex < Vehicles.Count ?
            Vehicles[ownDeploymentState.vehicleIndex] as IPrototypeSeatedVehicle : null;
        internal int GuestSeat => ownDeploymentState?.seat ?? -1;
        public bool RidingAsGuest => IsNetworkReplica && ownDeploymentState?.riding == true;
        public PrototypeCommander CommanderFor(PrototypeTeam team) => team == PrototypeTeam.Blue ? BlueCommander : RedCommander;
        public string DeploymentName(int id)
        {
            if (lan?.LastRoom?.roster != null)
                foreach (var member in lan.LastRoom.roster) if (member.id == id) return member.name;
            return "队员 " + id;
        }

        public void JoinDeploymentSquad(int index)
        {
            if (Player.Alive || Player.IsDowned || index < 0 || index >= CommanderFor(Player.Team).Squads.Count) return;
            if (IsNetworkReplica) { if (SupportsDeployment) lan.SendDeploy("SQUAD", index); }
            else DeploymentSquad = index;
        }

        private static int SquadKey(PrototypeTeam side, int squad) => (int)side * 100 + squad;
        private void SetSquadMark(PrototypeTeam side, int squad, Vector2? pos)
        {
            int key = SquadKey(side, squad);
            if (!pos.HasValue) { squadMarks.Remove(key); return; }
            var p = pos.Value;
            if (float.IsFinite(p.x) && float.IsFinite(p.y) && Mathf.Abs(p.x) <= PrototypeLayout.HalfMap && Mathf.Abs(p.y) <= PrototypeLayout.HalfMap)
                squadMarks[key] = p;
        }
        public void MarkDeploymentMap(Vector2? pos)
        {
            if (IsNetworkReplica) { if (SupportsDeployment) lan.SendDeploy(pos.HasValue ? "MARK" : "CLEAR", mark: pos.GetValueOrDefault()); }
            else SetSquadMark(Player.Team, DeploymentSquad, pos);
        }
        public bool SquadMark(out Vector2 pos) => squadMarks.TryGetValue(SquadKey(Player.Team, DeploymentSquad), out pos);

        private void WriteDeploymentState(PrototypeLanActor actor, PrototypeTeam team, int squad)
        {
            actor.operations = true; actor.squad = squad; actor.elapsed = Match.Elapsed;
            actor.marked = squadMarks.TryGetValue(SquadKey(team, squad), out var pos);
            actor.mx = pos.x; actor.mz = pos.y;
        }
        private void ReadDeploymentState(PrototypeLanActor actor)
        {
            if (!actor.operations) return;
            bool dismounted = RidingAsGuest && !actor.riding;
            var kit = Player.Loadout;
            if (actor.alive && actor.kit != null && (!Player.Alive || kit.role != actor.kit.role ||
                kit.primary != actor.kit.primary || kit.throwable != actor.kit.throwable || !kit.carbine.Equals(actor.kit.carbine)))
                Player.ApplyLoadout(actor.kit);
            if (actor.alive) Player.SyncGuestEquipment(actor.secondary,actor.throwsLeft);
            ownDeploymentState = actor;
            if (dismounted) Player.ResetGuestCamera();
            DeploymentSquad = actor.squad;
            SetSquadMark(Player.Team, actor.squad, actor.marked ? new Vector2(actor.mx, actor.mz) : (Vector2?)null);
            if (actor.refused != lastRefused) { lastRefused = actor.refused; Frontend.DeploymentRejected(); }
        }
        public List<PrototypeDeployment.Location> DeploymentOptions(bool vehicles)
        {
            var list = PrototypeDeployment.GetLocations(this, Player.Team, vehicles);
            if (!IsNetworkReplica) return list;
            if (!SupportsDeployment)
            {
                list.RemoveAll(l => l.Kind == "vehicle" || l.Kind == "beacon" || l.Id.StartsWith("ALLY-"));
                return list;
            }
            // The local world supplies names/transforms. Only the host grants availability.
            var codes = new Dictionary<string,int>();
            foreach (var row in (ownDeploymentState.deployChoices ?? "").Split(','))
            {
                var parts = row.Split(':');
                if (parts.Length == 2 && int.TryParse(parts[1], out int status)) codes[parts[0]] = status;
            }
            for (int i = 0; i < list.Count; i++)
            {
                var l = list[i];
                int code = codes.TryGetValue(l.Id, out int status) ? status : 10;
                list[i] = new PrototypeDeployment.Location(l.Id,l.Name,l.Center,code < 2,code == 1 || code == 3,
                    PrototypeDeployment.NetworkReason(code,l),l.Kind,l.VehicleIndex,l.Leader,l.Health,l.Actor);
            }
            return list;
        }
        internal bool LocalBeacon(out Vector2 p)
        {
            if (IsNetworkReplica && SupportsDeployment)
            {
                p = new Vector2(ownDeploymentState.bx,ownDeploymentState.bz);
                return ownDeploymentState.beacon;
            }
            p = Player.BeaconPosition; return Player.BeaconAvailable;
        }
        private void DrawSquadWaypoint(float width, float height)
        {
            if (!Player.Alive || !SquadMark(out var pos)) return;
            var target = new Vector3(pos.x,PrototypeLayout.HeightAt(pos.x,pos.y)+4f,pos.y);
            var view = Player.ViewCamera.WorldToViewportPoint(target);
            if (view.z <= 0 || view.x < .03f || view.x > .97f || view.y < .08f || view.y > .94f) return;
            var r = new Rect(view.x*width-52,(1f-view.y)*height-12,104,23);
            GUI.Box(r, "◆  " + Mathf.RoundToInt(Vector2.Distance(Player.MapPosition,pos))+" m");
        }
        public void BeginDeploymentArrival()
        {
            if (Player.CurrentVehicle != null || RidingAsGuest) return;
            var view = Player.ViewCamera;
            var go = new GameObject("Deployment arrival");
            go.transform.SetParent(transform);
            arrivalCamera = go.AddComponent<Camera>();
            arrivalCamera.CopyFrom(view); arrivalCamera.depth = view.depth+2;
            arrivalCamera.cullingMask = view.cullingMask & ~(1 << 31);
            arrivalFrom = view.transform.position + Vector3.up*27f - Player.transform.forward*9f;
            arrivalStarted = Time.unscaledTime;
            UpdateArrival();
        }
        private void LateUpdate()
        {
            Frontend?.TickDeploymentView();
            if (arrivalCamera != null) UpdateArrival();
        }
        private void UpdateArrival()
        {
            var view = Player.ViewCamera;
            float t = Mathf.Clamp01((Time.unscaledTime-arrivalStarted)/.72f);
            if (t >= 1 || !Player.Alive || PauseOpen || !MatchStarted || Player.CurrentVehicle != null ||
                Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetAxisRaw("Vertical") != 0 || Input.GetAxisRaw("Horizontal") != 0)
            {
                arrivalCamera.enabled = false; Destroy(arrivalCamera.gameObject); arrivalCamera = null; return;
            }
            float blend = Mathf.SmoothStep(0f,1f,t);
            arrivalCamera.transform.position = Vector3.Lerp(arrivalFrom,view.transform.position,blend);
            arrivalCamera.transform.rotation = Quaternion.Slerp(Quaternion.Euler(65f,Player.transform.eulerAngles.y,0f),view.transform.rotation,blend);
        }
    }
}
