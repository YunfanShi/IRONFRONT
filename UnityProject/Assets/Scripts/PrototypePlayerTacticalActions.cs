using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public enum PrototypeTacticalAction { None, Throw, Launcher, Support }

    public sealed partial class PrototypePlayer
    {
        private PrototypeTacticalAction tacticalAction;
        private float tacticalElapsed, tacticalDuration, tacticalEventTime;
        private bool tacticalEventReached, tacticalEffectApplied, tacticalSelfSupport;
        private string tacticalItem;
        private PrototypeBot tacticalSupportBot;
        private IPrototypeVehicle tacticalRepairTarget;
        private PrototypeInfantryKit tacticalAmmoTarget;
        private Vector3 tacticalStartPosition, tacticalPlacementPosition;
        private Quaternion tacticalStartRotation;
        private PrototypeHeldEquipment tacticalReturnEquipment;

        public PrototypeTacticalAction TacticalAction => tacticalAction;
        public bool TacticalActionActive => tacticalAction != PrototypeTacticalAction.None;
        public float TacticalActionPhase => TacticalActionActive ? Mathf.Clamp01(tacticalElapsed/tacticalDuration) : 0f;
        public bool TacticalEffectApplied => tacticalEffectApplied;
        public string TacticalItem => tacticalItem;
        public Vector3 TacticalPlacementPosition => tacticalPlacementPosition;
        public bool TacticalPresentation => HeldEquipment != PrototypeHeldEquipment.Firearm;
        public float TacticalPlacementWeight => tacticalAction==PrototypeTacticalAction.Support && tacticalItem=="Beacon" ?
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.42f,.60f,TacticalActionPhase))*
            (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.76f,.98f,TacticalActionPhase))) : 0f;
        internal Vector3 SupportDirection
        {
            get
            {
                if (tacticalSupportBot != null) return (tacticalSupportBot.transform.position-transform.position).normalized;
                if (tacticalRepairTarget != null) return (tacticalRepairTarget.VehicleTransform.position-transform.position).normalized;
                return Vector3.zero;
            }
        }
        public bool TacticalPropVisible => !(tacticalAction == PrototypeTacticalAction.Throw && tacticalEffectApplied);

        private bool BeginTacticalAction(PrototypeTacticalAction action, string item, float duration, float eventTime)
        {
            if (placingCrate || TacticalActionActive || !CanUseHeldEquipment || Reloading || IsSliding || (IsProne && action==PrototypeTacticalAction.Support)) return false;
            tacticalAction=action; tacticalItem=item; tacticalElapsed=0f;
            tacticalDuration=duration; tacticalEventTime=eventTime;
            tacticalEventReached=tacticalEffectApplied=false;
            tacticalStartPosition=transform.position;tacticalStartRotation=transform.rotation;
            InterruptSprint();
            soldierVisual.RefreshPose(true);
            return true;
        }

        // All gameplay effects pass this one crossing. Rendering can sample a
        // phase repeatedly without consuming ammunition or applying support.
        public void TickTacticalAction(float dt)
        {
            if (!TacticalActionActive) return;
            if (!Alive || CurrentVehicle!=null || runtime==null || !runtime.MatchStarted ||
                runtime.Match.Winner.HasValue || runtime.IsNetworkReplica || (IsProne && tacticalAction==PrototypeTacticalAction.Support) || IsSliding)
            { ClearHeldEquipment(); return; }
            if (runtime.PauseOpen) return;
            if (runtime.SupportMenuOpen || runtime.ScoreboardOpen || (runtime.Frontend!=null && runtime.Frontend.IsOpen))
            { ClearHeldEquipment(); return; }
            if (tacticalAction==PrototypeTacticalAction.Support && tacticalItem=="Beacon" &&
                (Vector3.Distance(transform.position,tacticalStartPosition)>.5f || Quaternion.Angle(transform.rotation,tacticalStartRotation)>40f))
            { ClearHeldEquipment(); ShowSupplyStatus("BEACON PLACEMENT CANCELLED"); return; }
            float next=Mathf.Min(tacticalElapsed+Mathf.Max(0f,dt),tacticalDuration);
            if (!tacticalEventReached && next>=tacticalEventTime)
            {
                tacticalElapsed=tacticalEventTime;
                soldierVisual.RefreshPose(true);
                tacticalEventReached=true;
                if (tacticalAction==PrototypeTacticalAction.Throw)
                { int before=throwableCount; ThrowEquipment(); tacticalEffectApplied=throwableCount<before; }
                else if (tacticalAction==PrototypeTacticalAction.Launcher)
                {
                    if (HeldEquipment==PrototypeHeldEquipment.AntiAirLauncher) tacticalEffectApplied=FireAntiAirMissile();
                    else { int before=rocketCount; FireRocket(); tacticalEffectApplied=rocketCount<before; }
                }
                else tacticalEffectApplied=CommitTacticalSupport();
            }
            tacticalElapsed=next;
            soldierVisual.RefreshPose(true);
            if (next<tacticalDuration) return;
            var completed=tacticalAction;
            var restore=tacticalReturnEquipment;
            bool exhausted=HeldEquipment==PrototypeHeldEquipment.Launcher?rocketCount==0:antiAirMissileCount==0;
            if (completed==PrototypeTacticalAction.Launcher && !exhausted)
            { ResetTacticalAction(); soldierVisual.RefreshPose(true); return; }
            ClearHeldEquipment();
            if (completed==PrototypeTacticalAction.Support && restore!=PrototypeHeldEquipment.Firearm)
            {
                if (restore==PrototypeHeldEquipment.Throwable) TryEquipThrowable();
                else if (restore==PrototypeHeldEquipment.Launcher) TryEquipLauncher();
                else if (restore==PrototypeHeldEquipment.AntiAirLauncher) TryEquipAntiAirLauncher();
            }
        }

        private void ResetTacticalAction()
        {
            tacticalAction=PrototypeTacticalAction.None;
            tacticalElapsed=0f; tacticalEventReached=tacticalEffectApplied=false;
            tacticalSupportBot=null; tacticalRepairTarget=null; tacticalAmmoTarget=null;
            tacticalItem=null; tacticalReturnEquipment=PrototypeHeldEquipment.Firearm;
            if (soldierVisual!=null) soldierVisual.ResetTacticalPresentation();
        }

        public bool TryUseSupport()
        {
            if (!CanUseHeldEquipment || TacticalActionActive || Reloading || IsSliding) return false;
            if(IsProne){ShowSupplyStatus("STAND OR CROUCH TO USE SUPPORT");return false;}
            if (kit.GadgetCharges<=0 || Time.time<kit.GadgetReadyAt)
            { ShowSupplyStatus("SUPPORT RECHARGING"); return false; }
            PrototypeBot targetBot=null; IPrototypeVehicle repairTarget=null; PrototypeInfantryKit ammoTarget=null;
            bool valid=false;
            if (Class==PrototypeInfantryClass.Medic)
            {
                valid=Health<100f;
                if (!valid) foreach(var bot in runtime.Bots)
                    if (bot.Alive && bot.Team==Team && bot.Health<100f && Vector2.Distance(MapPosition,bot.MapPosition)<=8f)
                    {targetBot=bot;valid=true;break;}
            }
            else if(Class==PrototypeInfantryClass.Assault)
            {
                if(ActiveKit.Reserve<ActiveKit.Weapon.Reserve){ammoTarget=ActiveKit;valid=true;}
                if(!valid)foreach(var bot in runtime.Bots)
                    if(bot.Alive && bot.Team==Team && bot.Kit.Reserve<bot.Kit.Weapon.Reserve && Vector2.Distance(MapPosition,bot.MapPosition)<=12f)
                    {targetBot=bot;ammoTarget=bot.Kit;valid=true;break;}
            }
            else if(Class==PrototypeInfantryClass.Engineer)
            {
                float nearest=8f;
                foreach(var vehicle in runtime.Vehicles)
                {
                    float distance=Vector2.Distance(MapPosition,vehicle.MapPosition);
                    if(vehicle.Alive && vehicle.Team==Team && distance<=nearest &&
                        (!(vehicle is IPrototypeArmoredVehicle armor) || vehicle.Health<armor.MaximumHealth))
                    {repairTarget=vehicle;nearest=distance;valid=true;}
                }
            }
            else
            {
                Vector3 site=transform.TransformPoint(new Vector3(.16f,0f,.44f));
                site.y=PrototypeWorldVisual.InfantrySurfaceAt(site.x,site.z)+.025f;
                tacticalPlacementPosition=site;
                valid=!PrototypeLayout.Collides(new Vector2(site.x,site.z),1.5f);
            }
            if(!valid){ShowSupplyStatus("NO VALID SUPPORT TARGET");return false;}
            var previous=HeldEquipment;
            ClearHeldEquipment();
            tacticalReturnEquipment=previous;
            tacticalSupportBot=targetBot;tacticalSelfSupport=targetBot==null;tacticalRepairTarget=repairTarget;tacticalAmmoTarget=ammoTarget;
            string item=PrototypeEquipmentArt.ForRole(Class);
            HeldEquipment=PrototypeHeldEquipment.Support;
            heldEquipmentVisual=PrototypeEquipmentArt.Create(soldierVisual.WeaponMount,item);
            if(heldEquipmentVisual==null){ClearHeldEquipment();return false;}
            soldierVisual.SetHeldEquipment(heldEquipmentVisual,HeldEquipment);
            bool started=BeginTacticalAction(PrototypeTacticalAction.Support,item,2.2f,(item=="Beacon"?.64f:.56f)*2.2f);
            if(!started)ClearHeldEquipment();
            ApplyPerspectiveVisibility();
            return started;
        }

        private bool CommitTacticalSupport()
        {
            bool used=false;float now=Time.time;
            bool validBot=tacticalSupportBot!=null && tacticalSupportBot.Alive && tacticalSupportBot.Team==Team;
            float distance=validBot?Vector2.Distance(MapPosition,tacticalSupportBot.MapPosition):0f;
            if(Class==PrototypeInfantryClass.Medic)
            {
                if(tacticalSelfSupport && kit.TryHeal(now,Health,0f,out float healed)){Health=healed;used=true;}
                else if(validBot && kit.TryHeal(now,tacticalSupportBot.Health,distance,out healed)){tacticalSupportBot.HealTo(healed);used=true;}
            }
            else if(Class==PrototypeInfantryClass.Assault && (tacticalSelfSupport || validBot))
                used=kit.TryResupply(now,tacticalAmmoTarget,distance);
            else if(Class==PrototypeInfantryClass.Engineer && tacticalRepairTarget!=null && tacticalRepairTarget.Alive && tacticalRepairTarget.Team==Team)
                used=kit.TryRepairVehicle(now,tacticalRepairTarget,Vector2.Distance(MapPosition,tacticalRepairTarget.MapPosition));
            else if(Class==PrototypeInfantryClass.Recon)
            {
                Vector2 site=new Vector2(tacticalPlacementPosition.x,tacticalPlacementPosition.z);
                if(!PrototypeLayout.Collides(site,1.5f) && kit.TryDeployBeacon(now))
                {
                    PlaceBeacon(site);
                    if(beaconMarker!=null && heldEquipmentVisual!=null)
                    {
                        beaconMarker.transform.SetPositionAndRotation(heldEquipmentVisual.transform.position,heldEquipmentVisual.transform.rotation);
                        beaconMarker.transform.localScale=heldEquipmentVisual.transform.lossyScale;
                    }
                    used=true;
                }
            }
            ShowSupplyStatus(used?(Class==PrototypeInfantryClass.Assault?"AMMO PACK: ORDINARY AMMO ONLY":"SUPPORT ACTIVE"):"SUPPORT TARGET NO LONGER VALID");
            if(used)PrototypeCombatFeedback.Play(transform,Class==PrototypeInfantryClass.Medic?PrototypeCombatSound.Medkit:
                Class==PrototypeInfantryClass.Engineer?PrototypeCombatSound.ArmorTool:Class==PrototypeInfantryClass.Recon?PrototypeCombatSound.Beacon:PrototypeCombatSound.AmmoPack);
            return used;
        }
    }
}
