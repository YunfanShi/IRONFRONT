using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeSoldierVisual
    {
        private PrototypeEquipmentArt tacticalStored;
        private Renderer[] tacticalStowedRenderers;
        private Renderer[] tacticalDockRenderers;
        private Quaternion tacticalStoredRotation;
        private Vector3 tacticalStoredPosition;
        private bool tacticalWasPosed;

        private void ConfigureTacticalStorage(PrototypeRuntime game, Transform gear, PrototypeInfantryClass role)
        {
            tacticalStored = null;
            tacticalWasPosed = false;
            tacticalDockRenderers = null;
            string key = PrototypeEquipmentArt.ForRole(role);
            foreach (var item in gear.GetComponentsInChildren<PrototypeEquipmentArt>(true))
                if (item.AssetKey == key) { tacticalStored = item; break; }
            if (tacticalStored == null)
            {
                tacticalStowedRenderers = gear.GetComponentsInChildren<Renderer>(true);
                return;
            }

            // Centres are measured on the posed belt or back plate, independent of prefab pivots.
            Transform joint = pelvis;
            Vector3 center;
            float yaw;
            Quaternion propRotation = Quaternion.Euler(0f, 180f, 0f);
            switch (role)
            {
                case PrototypeInfantryClass.Medic:
                    center = new Vector3(-.212f, .083f, -.14f);
                    yaw = 52f;
                    break;
                case PrototypeInfantryClass.Engineer:
                    center = new Vector3(.254f, .069f, -.055f);
                    yaw = -5f;
                    propRotation = Quaternion.Euler(85f, 0f, 0f);
                    break;
                case PrototypeInfantryClass.Recon:
                    joint = torso;
                    center = new Vector3(.029f, .326f - SpineLength, -.258f);
                    yaw = -3f;
                    break;
                default:
                    center = new Vector3(.038f, .083f, -.181f);
                    yaw = -9f;
                    break;
            }
            Transform dock = Pivot("Tactical belt dock", joint, center);
            dock.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var contact = TacticalContactFor(key);
            float scale = contact != null && contact.propScale > 0f ? contact.propScale : .8f;
            Transform prop = tacticalStored.transform;
            prop.SetParent(dock, false);
            prop.localScale = Vector3.one * scale;
            tacticalStoredPosition = -(propRotation * (tacticalStored.LocalBounds.center * scale));
            tacticalStoredRotation = propRotation;
            prop.SetLocalPositionAndRotation(tacticalStoredPosition, tacticalStoredRotation);

            // Leave the retaining loops on the garment when the held copy takes over.
            Vector3 extents = tacticalStored.LocalBounds.extents * scale;
            float loopSpacing = role == PrototypeInfantryClass.Engineer ? .022f : extents.x * .53f;
            float innerFace = role == PrototypeInfantryClass.Engineer ? .067f : extents.z;
            for (int side = -1; side <= 1; side += 2)
                Part("Carrier webbing loop", PrimitiveType.Cube, dock,
                    new Vector3(side * loopSpacing, .045f, innerFace),
                    new Vector3(.028f, .092f, .032f), game.BootMaterial);
            tacticalStowedRenderers = gear.GetComponentsInChildren<Renderer>(true);
            tacticalDockRenderers = dock.GetComponentsInChildren<Renderer>(true);
        }

        private void ResetTacticalShoulders()
        {
            if(leftArm==null)return;
            leftArm.localPosition=new Vector3(artRig!=null?-.235f:-.33f,artRig!=null?.52f-SpineLength:.50f,0);
            rightArm.localPosition=new Vector3(artRig!=null?.235f:.33f,artRig!=null?.52f-SpineLength:.50f,0);
        }

        public void ResetTacticalPresentation()
        {
            if(tacticalStored!=null)
            {
                tacticalStored.gameObject.SetActive(true);
                tacticalStored.transform.localPosition=tacticalStoredPosition;
                tacticalStored.transform.localRotation=tacticalStoredRotation;
            }
            if(tacticalDistalFingers!=null)foreach(var t in tacticalDistalFingers)if(t!=null)t.localRotation=Quaternion.identity;
            if(tacticalDigitTips!=null)foreach(var t in tacticalDigitTips)if(t!=null)t.localRotation=Quaternion.identity;
            tacticalWasPosed=false;ResetTacticalShoulders();
            if(head!=null)head.localPosition=new Vector3(0f,artRig!=null?.60f-SpineLength:.61f,0f);
        }

        public void SetTacticalViewVisibility(bool firstPerson)
        {
            if(artRig==null)return;
            // Do not call SetFirstPerson each frame: it swaps the arm meshes
            // and would discard the runtime finger-segment clone.
            foreach(var body in artRig.Bodies)if(body!=null)body.enabled=!firstPerson;
            if(tacticalStowedRenderers!=null)foreach(var r in tacticalStowedRenderers)if(r!=null)r.enabled=!firstPerson;
            if(tacticalDockRenderers!=null)foreach(var r in tacticalDockRenderers)if(r!=null)r.enabled=!firstPerson;
        }

        private void ApplyTacticalPresentation()
        {
            if(player==null || artRig==null || heldEquipment==null || heldEquipmentKind==PrototypeHeldEquipment.Firearm)
            {if(tacticalWasPosed)ResetTacticalPresentation();return;}
            tacticalWasPosed=true;
            head.localPosition=new Vector3(0f,artRig!=null?.60f-SpineLength:.61f,0f);
            float phase=player.TacticalActionPhase;
            if(heldEquipmentKind==PrototypeHeldEquipment.Throwable)
            {
                PoseThrowGesture(phase);
                heldEquipment.SetActive(player.TacticalPropVisible);
            }
            else if(heldEquipmentKind==PrototypeHeldEquipment.Support)
                PoseTacticalSupport(player.TacticalItem,phase);
            else
            {
                heldEquipment.transform.localPosition=Vector3.zero;
                heldEquipment.transform.localRotation=Quaternion.Euler(Mathf.DeltaAngle(0f,player.ViewCamera.transform.eulerAngles.x)*.7f,0f,0f);
                bool fired=player.TacticalAction==PrototypeTacticalAction.Launcher && phase>=.375f;
                float sourcePhase=fired?Mathf.InverseLerp(.375f,1f,phase)*(48f/140f):0f;
                string action=fired?"HumanM@Bazooka_Aim01_Shoot01":"HumanM@Bazooka_Aim01";
                // Load source once before recoil, which needs its chest/head samples.
                if(tacticalSource==null)
                {
                    var asset=Resources.Load<TextAsset>("Animation/TacticalSourceSamples");
                    if(asset!=null)tacticalSource=JsonUtility.FromJson<TacticalSourceLibrary>(asset.text);
                }
                TacticalPreviewLauncherRecoil(action,sourcePhase);
                PreviewTacticalSource(action,sourcePhase);
                TacticalExperimentLauncherOffset(new Vector3(.16f,-.07f,.10f),45f);
                if(player.IsFirstPerson)
                {
                    var camera=player.ViewCamera.transform;
                    leftArm.position=camera.TransformPoint(new Vector3(-.22f,-.30f,.04f));
                    rightArm.position=camera.TransformPoint(new Vector3(.22f,-.30f,.04f));
                    float settle = fired ? Mathf.Sin(sourcePhase * 10f) * Mathf.Exp(-sourcePhase * 16f) : 0f;
                    heldEquipment.transform.SetPositionAndRotation(camera.TransformPoint(new Vector3(player.IsAiming?-.035f:.04f,-.18f+.018f*settle,.28f-.028f*settle)),camera.rotation * Quaternion.Euler(-2f*settle,0,0));
                }
                KeepTacticalLauncherAboveGround();
                TacticalApplyLauncherContacts(heldEquipmentKind==PrototypeHeldEquipment.AntiAirLauncher?"anti-air":"anti-armor");
            }
        }

        private void KeepTacticalLauncherAboveGround()
        {
            float minimum=float.PositiveInfinity;
            foreach(var renderer in heldEquipment.GetComponentsInChildren<Renderer>())minimum=Mathf.Min(minimum,renderer.bounds.min.y);
            var p=heldEquipment.transform.position;
            float floor=PrototypeWorldVisual.InfantrySurfaceAt(p.x,p.z)+.07f;
            if(minimum<floor)heldEquipment.transform.position+=Vector3.up*(floor-minimum);
        }

        private void PoseTacticalSupport(string kind,float phase)
        {
            if(tacticalStored==null || kind==null)return;
            var pose=TacticalContactFor(kind);var marker=heldEquipment.GetComponent<PrototypeEquipmentArt>();
            if(pose==null || marker==null)return;
            bool deploy=kind=="Beacon",leftPrimary=kind=="MedicalKit";
            float p=Mathf.Clamp01(phase);
            float lift=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.21f,.44f,p));
            float use=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.46f,.64f,p));
            float back=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.68f,.87f,p));
            float carry=lift*(deploy?1f:1f-back);
            if(deploy && !player.IsProne)
            {
                float crouch=Mathf.Max(crouchWeight,use*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.76f,.98f,p))));
                // Base pose only: this method is called from Pose's final layer.
                // Preserve locomotion/foot anchors; lower the pelvis and solve legs.
                Vector3 lf=model.transform.InverseTransformPoint(leftFoot.position),rf=model.transform.InverseTransformPoint(rightFoot.position);
                Quaternion lr=leftFoot.rotation,rr=rightFoot.rotation;
                pelvis.localPosition+=Vector3.down*(.31f*crouch);
                Quaternion basis=model.transform.rotation;
                torso.rotation=basis*Quaternion.Euler(25f*crouch,0f,0f)*Quaternion.Inverse(basis)*torso.rotation;
                torso.position+=model.transform.TransformVector(new Vector3(0f,-.08f,.08f)*crouch);
                PoseLegToTarget(leftLeg,leftKnee,leftFoot,lf,Vector3.forward,-1f);
                PoseLegToTarget(rightLeg,rightKnee,rightFoot,rf,Vector3.forward,-1f);
                leftFoot.rotation=lr;rightFoot.rotation=rr;
            }
            Transform prop=heldEquipment.transform;
            Vector3 scale=tacticalStored.transform.lossyScale,parent=prop.parent.lossyScale;
            prop.localScale=new Vector3(scale.x/parent.x,scale.y/parent.y,scale.z/parent.z);
            Vector3 start=model.transform.InverseTransformPoint(tacticalStored.transform.TransformPoint(marker.LocalBounds.center));
            float shoulderY=model.transform.InverseTransformPoint(rightArm.position).y;
            Vector3 ready=new Vector3(kind=="RepairTool"?.04f:0f,shoulderY-(leftPrimary?.34f:.20f),kind=="RepairTool"?.43f:.36f)+pose.readyOffset;
            if(player.IsFirstPerson && !deploy)
                ready=model.transform.InverseTransformPoint(player.ViewCamera.transform.TransformPoint(new Vector3(leftPrimary?-.08f:.06f,-.28f,.38f)));
            if (!deploy)
            {
                Vector3 direction = model.transform.InverseTransformDirection(player.SupportDirection);
                bool helpingSelf = direction.sqrMagnitude < .01f;
                float reach = use * (1f-back);
                ready += new Vector3(Mathf.Clamp(direction.x,-1f,1f)*.22f,
                    helpingSelf ? .095f : .14f, helpingSelf ? -.055f : .15f) * reach;
            }
            float side=leftPrimary?-1f:1f;
            // Bend the path around the actor's flank as a rear-mounted item comes forward.
            float clearance = side * (.46f + marker.LocalBounds.extents.x * scale.x);
            Vector3 behind = new Vector3(clearance, start.y + .035f, Mathf.Min(start.z, -.22f) - .09f);
            Vector3 ahead = new Vector3(clearance, ready.y, Mathf.Max(ready.z + .08f, .40f));
            float remaining = 1f - carry;
            Vector3 center = remaining * remaining * remaining * start
                + 3f * remaining * remaining * carry * behind
                + 3f * remaining * carry * carry * ahead + carry * carry * carry * ready;
            if(deploy)
            {
                Vector3 floor=model.transform.InverseTransformPoint(player.TacticalPlacementPosition);
                Vector3 placed=floor+Vector3.up*(marker.LocalBounds.extents.y*scale.y);
                center=Vector3.Lerp(center,placed,use);
            }
            Quaternion upright=model.transform.rotation;
            prop.rotation=Quaternion.Slerp(tacticalStored.transform.rotation,upright,carry);
            if(kind=="RepairTool")prop.rotation*=Quaternion.Euler(0f,0f,Mathf.Sin(p*12f*Mathf.PI)*3f*use*(1f-back));
            prop.position=model.transform.TransformPoint(center)-prop.TransformVector(marker.LocalBounds.center);
            if(player.IsFirstPerson)
            {
                var camera=player.ViewCamera.transform;
                float viewWeight=deploy?player.TacticalPlacementWeight:carry;
                leftArm.position=Vector3.Lerp(leftArm.position,camera.TransformPoint(new Vector3(-.22f,-.32f,.04f)),viewWeight);
                rightArm.position=Vector3.Lerp(rightArm.position,camera.TransformPoint(new Vector3(.22f,-.32f,.04f)),viewWeight);
            }
            Vector3 leftRest=model.transform.InverseTransformPoint(leftArm.position)+new Vector3(-.133f,-.367f,-.030f);
            Vector3 rightRest=model.transform.InverseTransformPoint(rightArm.position)+new Vector3(.162f,-.357f,.018f);
            TacticalApplySupportContacts(kind,p,prop,leftRest,rightRest);
            bool taken=p>=.21f && (deploy?!(p>=.64f && player.TacticalEffectApplied):p<.87f);
            heldEquipment.SetActive(taken);
            tacticalStored.gameObject.SetActive(p<.21f || (!deploy && p>=.87f));
        }
    }
}
