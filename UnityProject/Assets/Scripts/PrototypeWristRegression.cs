#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeWristAuditProbe
    {
        static readonly Dictionary<(PrototypeSoldierArtRig,bool),SkinnedMeshRenderer> auditSkins=new Dictionary<(PrototypeSoldierArtRig,bool),SkinnedMeshRenderer>();
        readonly List<string> violations=new List<string>();
        float repeatAngle,repeatPosition,maxFrameAngle,maxFrameDistance;
        string angleCase,distanceCase;
        int transitions;
        static SkinnedMeshRenderer AuditSkin(PrototypeSoldierArtRig rig,bool left)
        {
            var key=(rig,left);
            if(auditSkins.TryGetValue(key,out var result)&&result!=null)return result;
            var hand=rig.Bindings[left?7:8].Bone;
            return auditSkins[key]=rig.Arms.Where(x=>x.name.Contains("LOD0")&&Array.IndexOf(x.bones,hand)>=0)
                .OrderByDescending(x=>x.sharedMesh.boneWeights.Sum(w=>Weight(w,Array.IndexOf(x.bones,hand)))).First();
        }

        // Covariance ellipse area of a blend-weighted wrist ring. Measuring the
        // two principal axes makes the check independent of camera orientation.
        static float SectionArea(List<Vector3> points,List<int> indices)
        {
            Vector3 mean=Vector3.zero;foreach(int i in indices)mean+=points[i];mean/=indices.Count;
            var m=new double[3,3];
            foreach(int i in indices){var d=points[i]-mean;for(int r=0;r<3;r++)for(int c=0;c<3;c++)m[r,c]+=(double)d[r]*d[c]/indices.Count;}
            for(int iteration=0;iteration<16;iteration++)
            {
                int p=0,q=1;
                if(Math.Abs(m[0,2])>Math.Abs(m[p,q])){p=0;q=2;}
                if(Math.Abs(m[1,2])>Math.Abs(m[p,q])){p=1;q=2;}
                if(Math.Abs(m[p,q])<1e-15)break;
                double angle=.5*Math.Atan2(2*m[p,q],m[q,q]-m[p,p]),c=Math.Cos(angle),s=Math.Sin(angle);
                double pp=c*c*m[p,p]-2*s*c*m[p,q]+s*s*m[q,q],qq=s*s*m[p,p]+2*s*c*m[p,q]+c*c*m[q,q];
                for(int k=0;k<3;k++)if(k!=p&&k!=q){double a=m[k,p],b=m[k,q];m[k,p]=m[p,k]=c*a-s*b;m[k,q]=m[q,k]=s*a+c*b;}
                m[p,p]=pp;m[q,q]=qq;m[p,q]=m[q,p]=0;
            }
            var values=new[]{m[0,0],m[1,1],m[2,2]};Array.Sort(values);
            return (float)Math.Sqrt(Math.Max(0,values[1]*values[2]));
        }

        void SetPlayer(string name,object value)=>typeof(PrototypePlayer).GetField(name,Hidden).SetValue(player,value);
        void CallPlayer(string name,params object[] args)=>typeof(PrototypePlayer).GetMethod(name,Hidden).Invoke(player,args);
        void EquipAuditWeapon(PrototypeWeaponId weapon)
        {
            var role=weapon==PrototypeWeaponId.Smg?PrototypeInfantryClass.Medic:
                weapon==PrototypeWeaponId.Marksman||weapon==PrototypeWeaponId.Sniper?PrototypeInfantryClass.Recon:
                weapon==PrototypeWeaponId.Lmg?PrototypeInfantryClass.Engineer:PrototypeInfantryClass.Assault;
            player.ApplyLoadout(new PrototypeLoadout{role=role,primary=weapon==PrototypeWeaponId.Pistol?PrototypeWeaponId.Carbine:weapon,secondary=PrototypeWeaponId.Pistol});
            if(weapon==PrototypeWeaponId.Pistol)CallPlayer("EquipSecondary",true);
            if(player.ActiveWeapon.Id!=weapon)throw new Exception("Wrong audited weapon: "+weapon+" => "+player.ActiveWeapon.Id);
        }

        void SetupAuditItem(string item)
        {
            SetPlayer("prone",false);SetPlayer("crouched",false);SetPlayer("aiming",false);SetPlayer("sprinting",false);
            var role=item=="MedicalKit"?PrototypeInfantryClass.Medic:item=="Beacon"?PrototypeInfantryClass.Recon:item.StartsWith("anti-")||item=="RepairTool"?PrototypeInfantryClass.Engineer:PrototypeInfantryClass.Assault;
            player.ApplyLoadout(new PrototypeLoadout{role=role,primary=PrototypeInfantryRoles.DefaultWeapon(role),secondary=PrototypeWeaponId.Pistol,throwable=item=="smoke"?PrototypeThrowableId.Smoke:PrototypeThrowableId.Frag});
            player.transform.SetPositionAndRotation(origin,Quaternion.identity);
            if(!player.IsFirstPerson)player.TogglePerspective();
            if(item=="frag"||item=="smoke")player.TryEquipThrowable();
            else if(item=="anti-armor")player.TryEquipLauncher();
            else if(item=="anti-air")player.TryEquipAntiAirLauncher();
            else
            {
                if(item=="MedicalKit")typeof(PrototypePlayer).GetProperty("Health").SetValue(player,50f);
                if(item=="SupplyBag")typeof(PrototypeInfantryKit).GetProperty("Reserve").SetValue(player.Kit,0);
                if(item=="RepairTool")
                {
                    var v=game.Vehicles.OfType<PrototypeCombinedArmsVehicle>().First(x=>!x.IsAircraft&&x.Team==player.Team);
                    v.transform.position=origin+Vector3.right*5f;typeof(PrototypeCombinedArmsVehicle).GetProperty("Health").SetValue(v,v.MaxHealth-150f);
                }
                if(!player.TryUseSupport())throw new Exception("Cannot start "+item);
            }
            if(item=="frag"||item=="smoke"||item=="anti-armor")
            {if(!player.TryUseHeldEquipment())throw new Exception("Cannot use "+item);}
            if(item=="anti-air")CallPlayer("BeginTacticalAction",PrototypeTacticalAction.Launcher,item,1.2f,.45f);
        }

        void Record(PrototypeSoldierArtRig rig,string item,float phase,float pitch,string state)
        {
            foreach(bool left in new[]{false,true})
            {
                var sample=Measure(rig,left,item,phase,pitch,true);sample.state=state;report.samples.Add(sample);
                // Curved, finite-width skin bands can widen as they straighten;
                // the lower bound detects collapse, the upper bound gross growth.
                if(sample.swing>30.1f || sample.twist>.1f || sample.minArea<.75f || sample.maxArea>1.5f || sample.bakeError>.001f ||
                    !float.IsFinite(sample.minArea) || !float.IsFinite(sample.maxArea) || sample.vertices<100)
                    if(violations.Count<30)violations.Add(item+" "+state+" "+sample.side+" p="+phase+" bend="+sample.swing+" twist="+sample.twist+" area="+sample.minArea+".."+sample.maxArea);
            }
        }

        void CheckReentry()
        {
            var rig=soldier.ArtRig;
            var before=Enumerable.Range(3,6).Select(i=>rig.Bindings[i].Bone.position).ToArray();
            var rotations=Enumerable.Range(3,6).Select(i=>rig.Bindings[i].Bone.rotation).ToArray();
            for(int i=0;i<8;i++)soldier.RefreshPose(true);
            player.TogglePerspective();player.RefreshHeldPresentation();player.TogglePerspective();
            CallPlayer("PositionInfantryCamera",1f);player.RefreshHeldPresentation();soldier.RefreshPose(true);transitions++;
            for(int i=0;i<6;i++)
            {
                repeatAngle=Mathf.Max(repeatAngle,Quaternion.Angle(rotations[i],rig.Bindings[i+3].Bone.rotation));
                repeatPosition=Mathf.Max(repeatPosition,Vector3.Distance(before[i],rig.Bindings[i+3].Bone.position));
            }
        }

        IEnumerator RunFull()
        {
            foreach(PrototypeTeam team in Enum.GetValues(typeof(PrototypeTeam)))
            {
                player.SetTeam(team);player.transform.SetPositionAndRotation(origin,Quaternion.identity);
                foreach(string item in new[]{"frag","smoke","anti-armor","anti-air","MedicalKit","SupplyBag","RepairTool","Beacon"})
                foreach(string stance in item=="frag"||item=="smoke"||item.StartsWith("anti-")?new[]{"stand","crouch","prone"}:new[]{"stand","crouch"})
                foreach(int view in new[]{-1,0,1})
                {
                    SetupAuditItem(item);SetPlayer("crouched",stance=="crouch");SetPlayer("prone",stance=="prone");
                    yield return null;
                    float duration=item=="frag"||item=="smoke"?1.1f:item.StartsWith("anti-")?1.2f:2.2f;
                    int frames=Mathf.RoundToInt(duration*60f);Quaternion[] previous=null;Vector3[] previousPositions=null;
                    for(int frame=0;frame<=frames;frame++)
                    {
                        float phase=(float)frame/frames,pitch=view==0?86f*Mathf.Sin(phase*2f*Mathf.PI):view*86f;
                        SetPlayer("tacticalElapsed",phase*duration);SetPlayer("pitch",pitch);
                        player.transform.rotation=Quaternion.Euler(0f,view==0?phase*360f:0f,0f);
                        CallPlayer("PositionInfantryCamera",1f);player.RefreshHeldPresentation();soldier.RefreshPose(true);
                        string state=team+"/"+stance+"/"+view;
                        Record(soldier.ArtRig,item,phase,pitch,state);
                        // Compare in the camera frame so a full yaw sweep cannot
                        // hide a discontinuity or produce a false world-space jump.
                        var camera=player.ViewCamera.transform;
                        var rotations=Enumerable.Range(5,4).Select(i=>Quaternion.Inverse(camera.rotation)*soldier.ArtRig.Bindings[i].Bone.rotation).ToArray();
                        var positions=Enumerable.Range(5,4).Select(i=>camera.InverseTransformPoint(soldier.ArtRig.Bindings[i].Bone.position)).ToArray();
                        if(previous!=null)for(int i=0;i<4;i++)
                        {
                            float angle=Quaternion.Angle(previous[i],rotations[i]),distance=Vector3.Distance(previousPositions[i],positions[i]);
                            if(angle>maxFrameAngle){maxFrameAngle=angle;angleCase=item+" "+state+" frame="+frame+" bone="+(i+5);}
                            if(distance>maxFrameDistance){maxFrameDistance=distance;distanceCase=item+" "+state+" frame="+frame+" bone="+(i+5);}
                        }
                        previous=rotations;previousPositions=positions;
                        if(frame%45==0)CheckReentry();
                        if(frame%20==0)yield return null;
                    }
                    player.ClearHeldEquipment();yield return null;
                }
                foreach(PrototypeWeaponId weapon in Enum.GetValues(typeof(PrototypeWeaponId)))
                foreach(string stance in new[]{"stand","crouch","prone"})
                {
                    SetPlayer("prone",false);SetPlayer("crouched",false);EquipAuditWeapon(weapon);
                    SetPlayer("prone",stance=="prone");SetPlayer("crouched",stance=="crouch");
                    if(!player.IsFirstPerson)player.TogglePerspective();yield return null;
                    foreach(string mode in new[]{"idle","aim","sprint","reload"})
                    {
                        if(mode=="sprint"&&stance!="stand")continue;
                        SetPlayer("aiming",mode=="aim");SetPlayer("sprinting",mode=="sprint");SetPlayer("moveAmount",mode=="sprint"?1f:0f);
                        int frames=mode=="reload"?Mathf.CeilToInt(player.ActiveWeapon.ReloadSeconds*60f):60;
                        for(int frame=0;frame<=frames;frame++)
                        {
                            float phase=(float)frame/frames,pitch=86f*Mathf.Sin(phase*2f*Mathf.PI);
                            typeof(PrototypeInfantryKit).GetField("reloadEndsAt",Hidden).SetValue(player.ActiveKit,mode=="reload"?Time.time+(1f-phase)*player.ActiveWeapon.ReloadSeconds:0f);
                            SetPlayer("pitch",pitch);CallPlayer("PositionInfantryCamera",1f);CallPlayer("UpdateInfantryPresentation");
                            var visual=(GameObject)typeof(PrototypePlayer).GetField("firstPersonWeapon",Hidden).GetValue(player);
                            var art=visual.GetComponent<PrototypeWeaponArtRig>();var rig=visual.GetComponentInChildren<PrototypeSoldierArtRig>();
                            art.SetPresentation(mode=="reload",phase,100f);
                            Record(rig,weapon.ToString(),phase,pitch,team+"/"+stance+"/"+mode);
                            if(frame%30==0)yield return null;
                        }
                    }
                }
                SetPlayer("prone",false);SetPlayer("crouched",false);SetPlayer("sprinting",false);
            }
            if(repeatAngle>.1f||repeatPosition>.0005f)violations.Add("Reentry drift: "+repeatAngle+" deg / "+repeatPosition+" m");
            File.WriteAllText(Path.Combine(output,"regression.txt"),(violations.Count==0?"PASS":"FAIL")+
                "\nSamples="+report.samples.Count+"\nReentryTransitions="+transitions+"\nRepeatAngle="+repeatAngle+"\nRepeatPosition="+repeatPosition+
                "\nMaximumFrameAngle="+maxFrameAngle+" "+angleCase+"\nMaximumFrameDistance="+maxFrameDistance+" "+distanceCase+"\n"+string.Join("\n",violations));
            if(violations.Count>0)throw new Exception("Wrist regression failed; see regression.txt");
        }
    }
}
#endif
