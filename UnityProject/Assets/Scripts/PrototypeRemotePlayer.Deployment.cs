using System.Text;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeRemotePlayer
    {
        public int DeploymentSquad { get; private set; }
        public bool BeaconAvailable { get; private set; }
        public Vector2 BeaconPosition { get; private set; }
        public IPrototypeSeatedVehicle Vehicle { get; private set; }
        public int Seat { get; private set; }
        public int Refused { get; set; }
        public PrototypeLoadout Loadout { get; private set; } = new PrototypeLoadout();
        private float nextOptionsRead, nextThrowAt;
        private PrototypeInfantryKit secondaryKit = new PrototypeInfantryKit(PrototypeInfantryClass.Assault,PrototypeWeaponId.Pistol);
        internal bool Secondary { get; private set; }
        internal int ThrowsLeft { get; private set; } = 2;
        private PrototypeInfantryKit EquippedKit => Secondary ? secondaryKit : kit;
        public void SwitchWeapon(bool secondary)
        {
            if (!Alive || Vehicle!=null || Secondary==secondary) return;
            Secondary=secondary; visual.SetWeapon(EquippedKit.WeaponId,runtime,Loadout.carbine);
        }
        public void Throw()
        {
            if (!Alive || Vehicle!=null || ThrowsLeft==0 || Time.time<nextThrowAt || runtime.Match.Winner.HasValue) return;
            Vector3 aim=Quaternion.Euler(pitch,transform.eulerAngles.y,0f)*Vector3.forward;
            Vector3 origin=transform.position+Vector3.up*1.5f+aim*.42f;
            runtime.Player.LaunchThrowable(Loadout.throwable,origin,aim*18f+Vector3.up*3f,Team,transform,hitbox);
            ThrowsLeft--; nextThrowAt=Time.time+1.1f;
        }

        private string cachedOptions;

        internal string Availability()
        {
            if (cachedOptions != null && Time.unscaledTime < nextOptionsRead) return cachedOptions;
            var text = new StringBuilder();
            foreach (var option in PrototypeDeployment.GetLocations(runtime,Team,true,this))
            {
                if (text.Length > 0) text.Append(',');
                text.Append(option.Id).Append(':').Append(PrototypeDeployment.NetworkCode(option));
            }
            nextOptionsRead = Time.unscaledTime + .25f;
            return cachedOptions = text.ToString();
        }
        public void JoinSquad(int index)
        {
            if (Alive || IsDowned || index < 0 || index >= runtime.CommanderFor(Team).Squads.Count) return;
            DeploymentSquad = index; nextOptionsRead = 0;
        }
        public void ConsumeBeacon() => BeaconAvailable = false;
        public void UseGadget()
        {
            if (!Alive || !IsConnected || Vehicle != null || runtime.Match.Winner.HasValue) return;
            float now=Time.time;
            if (Loadout.role==PrototypeInfantryClass.Engineer)
            {
                foreach (var v in runtime.Vehicles)
                    if (v.Team==Team && kit.TryRepairVehicle(now,v,Vector2.Distance(MapPosition,v.MapPosition))) return;
                return;
            }
            if (Loadout.role==PrototypeInfantryClass.Medic || Loadout.role==PrototypeInfantryClass.Assault)
            {
                if (kit.TryHeal(now,Health,0,out float hp)) { Health=hp; return; }
                if (kit.TryResupply(now,EquippedKit,0)) return;
                foreach (var b in runtime.Bots)
                {
                    if (!b.Alive || b.Team!=Team) continue;
                    float distance=Vector2.Distance(MapPosition,b.MapPosition);
                    if (kit.TryHeal(now,b.Health,distance,out hp)) { b.HealTo(hp); return; }
                    if (kit.TryResupply(now,b.Kit,distance)) return;
                }
                return;
            }
            Vector2 site = MapPosition + new Vector2(transform.forward.x,transform.forward.z)*2f;
            if (PrototypeLayout.Collides(site,1.5f) || !kit.TryDeployBeacon(Time.time)) return;
            BeaconAvailable = true; BeaconPosition = site;
        }
        public void LeaveSeat()
        {
            if (Vehicle == null) return;
            var v = Vehicle; Vehicle.ReleasePassenger(this); Vehicle = null;
            for (int i=0; i<24; i++)
            {
                float angle = i*Mathf.PI/6f;
                Vector2 dest = v.MapPosition + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(PrototypeVehicleSpace.Radius(v)+2f+i/12*3f);
                if (PrototypeLayout.Collides(dest,1.4f) || PrototypeVehicleSpace.BlockedByAnother(runtime,v,dest,1f)) continue;
                transform.position = new Vector3(dest.x,PrototypeLayout.HeightAt(dest.x,dest.y)+.3f,dest.y); break;
            }
            SetVisible(Alive);
        }
        internal void Withdraw()
        {
            if (!Alive || !IsConnected || !runtime.MatchStarted || runtime.Match.Winner.HasValue) return;
            LeaveSeat(); Health = 0f; runtime.Scores?.ResolveDefeat(this,Team); Eliminate();
        }
        private void ApplyKit(PrototypeLoadout selection)
        {
            Loadout = selection.Copy(); Loadout.Validate();
            kit = new PrototypeInfantryKit(Loadout.role,Loadout.primary,Loadout.carbine);
            secondaryKit=new PrototypeInfantryKit(Loadout.role,Loadout.secondary);
            Secondary=false; ThrowsLeft=2; nextThrowAt=0f;
            visual.Initialize(runtime,Team,Loadout.role,-.3f);
            visual.SetWeapon(Loadout.primary,runtime,Loadout.carbine);
            if (Loadout.role != PrototypeInfantryClass.Recon) ConsumeBeacon();
        }
        public void ReadDeploymentState(PrototypeLanActor actor)
        {
            DeploymentSquad = actor.squad; BeaconAvailable = actor.beacon;
            BeaconPosition = new Vector2(actor.bx,actor.bz);
            Vehicle = actor.riding && actor.vehicleIndex >= 0 && actor.vehicleIndex < runtime.Vehicles.Count ?
                runtime.Vehicles[actor.vehicleIndex] as IPrototypeSeatedVehicle : null;
            Seat = actor.seat;
            if (actor.kit != null && (actor.kit.role != Loadout.role || actor.kit.primary != Loadout.primary ||
                actor.kit.secondary != Loadout.secondary || !actor.kit.carbine.Equals(Loadout.carbine))) ApplyKit(actor.kit);
            if (actor.kit != null && actor.alive && !actor.riding && Secondary != actor.secondary)
            {
                Secondary = actor.secondary;
                visual.SetWeapon(EquippedKit.WeaponId, runtime, Loadout.carbine);
            }
        }
    }
}
