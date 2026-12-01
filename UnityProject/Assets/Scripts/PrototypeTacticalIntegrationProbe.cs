#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Opt-in player validation. Uses the public gameplay entry points and clock.
    public sealed class PrototypeTacticalIntegrationProbe : MonoBehaviour
    {
        string output; int errors; PrototypeRuntime game; PrototypePlayer player;
        PrototypeSoldierVisual soldier; Camera inspection; Vector3 origin;
        PrototypeCombinedArmsVehicle aircraft,repair;
        readonly List<string> notes=new List<string>();
        readonly List<string> contactFailures=new List<string>();
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();
            for(int i=0;i+1<args.Length;i++)if(args[i]=="-ironfrontTacticalProbe")
                new GameObject("Tactical gameplay validation").AddComponent<PrototypeTacticalIntegrationProbe>().output=Path.GetFullPath(args[i+1]);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);Application.runInBackground=true;
            Application.logMessageReceived+=Observe;
            var run=Verify();Exception failure=null;
            while(true)
            {
                bool more=false;object next=null;
                try{more=run.MoveNext();if(more)next=run.Current;}catch(Exception ex){failure=ex;}
                if(!more||failure!=null)break;yield return next;
            }
            bool pass=failure==null&&errors==0;
            File.WriteAllText(Path.Combine(output,"results.txt"),(pass?"PASS":"FAIL")+"\nRuntimeErrors="+errors+"\n"+string.Join("\n",notes)+(failure==null?"":"\n"+failure));
            Debug.Log("TACTICAL_INTEGRATION_"+(pass?"PASS":"FAIL"));Application.Quit(pass?0:1);
        }
        IEnumerator Verify()
        {
            for(int i=0;i<600;i++)
            {game=FindAnyObjectByType<PrototypeRuntime>();if(game!=null&&game.Player!=null)break;yield return null;}
            Check(game!=null&&game.Player!=null,"Runtime starts");
            game.BeginBattle();game.Frontend.Close();game.SetSupportMenu(false);
            foreach(var bot in game.Bots){bot.enabled=false;bot.gameObject.SetActive(false);}
            foreach(var v in game.Vehicles.OfType<MonoBehaviour>()){v.enabled=false;v.gameObject.SetActive(false);}
            game.enabled=false;player=game.Player;player.enabled=false;
            origin=new Vector3(-325f,PrototypeWorldVisual.InfantrySurfaceAt(-325f,-320f)+.3f,-320f);
            player.transform.SetPositionAndRotation(origin,Quaternion.identity);
            soldier=player.GetComponent<PrototypeSoldierVisual>();soldier.enabled=false;
            player.ViewCamera.enabled=false;
            inspection=new GameObject("Tactical inspection camera").AddComponent<Camera>();inspection.CopyFrom(player.ViewCamera);inspection.enabled=false;
            foreach(var hud in FindObjectsByType<Canvas>(FindObjectsSortMode.None))hud.enabled=false;
            aircraft=game.Vehicles.OfType<PrototypeCombinedArmsVehicle>().First(v=>v.IsAircraft&&v.Team!=player.Team);
            repair=game.Vehicles.OfType<PrototypeCombinedArmsVehicle>().First(v=>!v.IsAircraft&&v.Team==player.Team);
            aircraft.transform.position=origin+new Vector3(0,25,80);
            repair.transform.position=origin+new Vector3(5,0,0);
            yield return null;
            foreach(string item in new[]{"frag","smoke","anti-armor","anti-air","MedicalKit","SupplyBag","RepairTool","Beacon"})
            {
                Setup(item);yield return null;
                Check(StartAction(item),item+" begins via gameplay input API");
                int before=Count(item);float duration=Duration(item),eventAt=EventAt(item);
                int frames=Mathf.RoundToInt(duration*60f);float maxDrift=0f,maxPosition=0f,maxPalm=0f,maxFirstPalm=0f;
                var rows=new List<string>{"frame,phase,inventory,effect,propVisible,primaryPalmError"};
                for(int frame=0;frame<=frames;frame++)
                {
                    float time=frame/60f;
                    if(frame>0)player.TickTacticalAction(1f/60f);
                    player.RefreshHeldPresentation();
                    bool committed=time+0.0001f>=eventAt;
                    Check(Count(item)==before-(committed?1:0),item+" frame "+frame+" effect count",false);
                    if(player.TacticalActionActive)
                    {
                        var pos=soldier.TacticalInspectionJoints;var rot=soldier.TacticalInspectionRotations;
                        for(int repeat=0;repeat<4;repeat++)soldier.RefreshPose(true);
                        var after=soldier.TacticalInspectionJoints;var afterRot=soldier.TacticalInspectionRotations;
                        for(int j=0;j<rot.Length;j++){maxDrift=Mathf.Max(maxDrift,Quaternion.Angle(rot[j],afterRot[j]));maxPosition=Mathf.Max(maxPosition,Vector3.Distance(pos[j],after[j]));}
                        if(player.TacticalAction==PrototypeTacticalAction.Support&&soldier.TacticalPrimaryGrasp>.999f)
                            maxPalm=Mathf.Max(maxPalm,soldier.TacticalSupportPrimaryPalmError);
                    }
                    rows.Add(frame+","+player.TacticalActionPhase+","+Count(item)+","+player.TacticalEffectApplied+","+(player.HeldEquipmentVisual!=null&&player.HeldEquipmentVisual.activeSelf)+","+soldier.TacticalSupportPrimaryPalmError);
                    if(frame%3==0||frame==frames)
                    {
                        yield return null;
                        inspection.transform.position=origin+new Vector3(2.1f,1.65f,2.8f);
                        inspection.transform.LookAt(origin+Vector3.up*.9f);inspection.fieldOfView=40f;
                        Capture(inspection,item+"/third-"+frame.ToString("D3"));
                    }
                    if(frame%3==0||frame==frames)
                    {
                        var cameraPosition=player.ViewCamera.transform.position;var cameraRotation=player.ViewCamera.transform.rotation;
                        player.TogglePerspective();player.RefreshHeldPresentation();
                        if(player.TacticalAction==PrototypeTacticalAction.Support && soldier.TacticalPrimaryGrasp>.999f)maxFirstPalm=Mathf.Max(maxFirstPalm,soldier.TacticalSupportPrimaryPalmError);
                        if(item.StartsWith("anti-"))Check(soldier.TacticalContactError.x<.015f&&soldier.TacticalContactError.y<.015f,item+" first-person grip contact "+soldier.TacticalContactError,false);
                        yield return null;
                        Capture(player.ViewCamera,item+"/first-"+frame.ToString("D3"));
                        player.TogglePerspective();
                        player.ViewCamera.transform.SetPositionAndRotation(cameraPosition,cameraRotation);player.RefreshHeldPresentation();
                    }
                    if(frame==Mathf.CeilToInt(eventAt*60f))
                    {
                        player.TickTacticalAction(0f);Check(Count(item)==before-1,item+" effect is not replayed by zero dt");
                        if(item=="frag"||item=="smoke")
                        {
                            var grenade=GameObject.Find(item=="frag"?"Fragmentation grenade":"Smoke grenade");
                            Check(grenade!=null&&grenade.GetComponent<Rigidbody>()!=null&&grenade.GetComponent<SphereCollider>()!=null,item+" actual physical projectile");
                        }
                    }
                    yield return null;
                }
                player.TickTacticalAction(.02f);
                Check(!player.TacticalActionActive,item+" action completes");
                Check(maxDrift<.1f&&maxPosition<.0005f,item+" repeated-pose stable: deg="+maxDrift+" m="+maxPosition);
                File.WriteAllLines(Path.Combine(output,item,"timeline.csv"),rows);
                Check(maxPalm<.015f,item+" maximum grasp palm error="+maxPalm);
                notes.Add(item+" maximum first-person grasp error="+maxFirstPalm);
                if(maxFirstPalm>=.015f)contactFailures.Add(item+" first-person grasp error="+maxFirstPalm);
                if(item=="MedicalKit")Check(player.Health>60f,"Medical kit heals at event");
                if(item=="SupplyBag")Check(player.Kit.Reserve>0,"Ammo bag restores ammunition at event");
                if(item=="RepairTool")Check(repair.Health>repair.MaxHealth-150f,"Repair tool repairs vehicle at event");
                if(item=="Beacon")Check(player.BeaconAvailable,"Beacon is deployable respawn point");
                Check(player.HeldEquipment==(item.StartsWith("anti-")?item=="anti-air"?PrototypeHeldEquipment.AntiAirLauncher:PrototypeHeldEquipment.Launcher:PrototypeHeldEquipment.Firearm),item+" returns to expected equipment");
                Call(player,"ClearThrownProjectiles");player.ClearHeldEquipment();yield return null;
            }
            foreach(string item in new[]{"frag","anti-armor","MedicalKit","Beacon"})
            {
                Setup(item);Check(StartAction(item),item+" cancellation starts");int count=Count(item);
                player.TickTacticalAction(.15f);player.EquipFirearm();player.TickTacticalAction(3f);
                Check(!player.TacticalActionActive&&Count(item)==count,item+" switch before event costs nothing");
                Setup(item);StartAction(item);count=Count(item);player.TickTacticalAction(EventAt(item)+.01f);
                player.EquipFirearm();player.TickTacticalAction(3f);
                Check(Count(item)==count-1,item+" switch after event never duplicates effect");
            }
            Setup("frag");StartAction("frag");Call(game,"SetPause",true);player.TickTacticalAction(3f);
            Check(player.TacticalActionPhase==0f&&player.ThrowableCount==2,"Pause freezes action");Call(game,"SetPause",false);
            game.SetSupportMenu(true);player.TickTacticalAction(.1f);Check(!player.TacticalActionActive&&player.ThrowableCount==2,"Menu cancels without charge");game.SetSupportMenu(false);
            Setup("Beacon");StartAction("Beacon");player.transform.position+=Vector3.right;player.TickTacticalAction(2f);
            Check(!player.TacticalActionActive&&player.Kit.GadgetCharges>0,"Moving away cancels placement");
            player.transform.position=origin;
            Setup("Beacon");StartAction("Beacon");player.transform.Rotate(0,90,0);player.TickTacticalAction(2f);
            Check(!player.TacticalActionActive&&player.Kit.GadgetCharges>0,"Turning away cancels placement");
            Setup("RepairTool");StartAction("RepairTool");int charges=player.Kit.GadgetCharges;
            repair.transform.position+=Vector3.right*30f;player.TickTacticalAction(2f);
            Check(player.Kit.GadgetCharges==charges&&!player.TacticalEffectApplied,"Repair revalidates target range at use");
            Setup("anti-air");Check(StartAction("anti-air"),"AA locked action starts");int ammo=player.AntiAirMissileCount;
            player.ResetAntiAirLock();player.TickTacticalAction(.5f);
            Check(player.AntiAirMissileCount==ammo&&!player.TacticalEffectApplied,"Lost AA lock cannot spend missile");
            foreach(string item in new[]{"frag","anti-armor"})
            {
                Setup(item);typeof(PrototypePlayer).GetField("prone",Hidden).SetValue(player,true);
                Check(StartAction(item),item+" can still be used while prone");int count=Count(item);
                player.TickTacticalAction(Duration(item)+.02f);
                Check(Count(item)==count-1&&!player.TacticalActionActive,item+" prone action completes once");
                typeof(PrototypePlayer).GetField("prone",Hidden).SetValue(player,false);
            }
            Setup("frag");StartAction("frag");player.TakeDamage(10000f);player.TickTacticalAction(2f);
            Check(!player.TacticalActionActive,"Death cancels action");
            Check(contactFailures.Count==0,"All first-person grips pass: "+string.Join(";",contactFailures));
        }
        void Setup(string item)
        {
            player.ClearHeldEquipment();Call(player,"ClearThrownProjectiles");
            var role=item=="MedicalKit"?PrototypeInfantryClass.Medic:item=="Beacon"?PrototypeInfantryClass.Recon:item=="RepairTool"||item.StartsWith("anti-")?PrototypeInfantryClass.Engineer:PrototypeInfantryClass.Assault;
            player.ApplyLoadout(new PrototypeLoadout{role=role,primary=PrototypeInfantryRoles.DefaultWeapon(role),secondary=PrototypeWeaponId.Pistol,throwable=item=="smoke"?PrototypeThrowableId.Smoke:PrototypeThrowableId.Frag});
            player.transform.SetPositionAndRotation(origin,Quaternion.identity);
            if(player.IsFirstPerson)player.TogglePerspective();
            typeof(PrototypePlayer).GetField("pitch",Hidden).SetValue(player,0f);
            player.ViewCamera.transform.SetPositionAndRotation(origin+Vector3.up*1.62f,Quaternion.identity);
            if(item=="MedicalKit")typeof(PrototypePlayer).GetProperty("Health").SetValue(player,50f);
            if(item=="SupplyBag")typeof(PrototypeInfantryKit).GetProperty("Reserve").SetValue(player.Kit,0);
            if(item=="RepairTool")
            {repair.transform.position=origin+new Vector3(5,0,0);typeof(PrototypeCombinedArmsVehicle).GetProperty("Health").SetValue(repair,repair.MaxHealth-150f);}
            if(item=="frag"||item=="smoke")Check(player.TryEquipThrowable(),"Equip "+item);
            if(item=="anti-armor")Check(player.TryEquipLauncher(),"Equip "+item);
            if(item=="anti-air")
            {
                Check(player.TryEquipAntiAirLauncher(),"Equip AA");
                player.ViewCamera.transform.LookAt(aircraft.transform.position+Vector3.up*1.7f);
                typeof(PrototypePlayer).GetField("pitch",Hidden).SetValue(player,Mathf.DeltaAngle(0f,player.ViewCamera.transform.eulerAngles.x));
                typeof(PrototypePlayer).GetField("aiming",Hidden).SetValue(player,true);
                for(int i=0;i<51;i++)player.UpdateAntiAirLock(true,.1f);
                Check(player.AntiAirLocked,"AA acquires real aircraft lock");
            }
        }
        bool StartAction(string item)=>item=="frag"||item=="smoke"||item.StartsWith("anti-")?player.TryUseHeldEquipment():player.TryUseSupport();
        int Count(string item)=>item=="frag"||item=="smoke"?player.ThrowableCount:item=="anti-armor"?player.RocketCount:item=="anti-air"?player.AntiAirMissileCount:player.Kit.GadgetCharges;
        float Duration(string item)=>item=="frag"||item=="smoke"?1.1f:item.StartsWith("anti-")?1.2f:2.2f;
        float EventAt(string item)=>item=="frag"||item=="smoke"?1.1f*60f/140f:item.StartsWith("anti-")?.45f:item=="Beacon"?2.2f*.64f:2.2f*.56f;
        static void Call(object obj,string name,params object[] args)=>obj.GetType().GetMethod(name,Hidden).Invoke(obj,args);
        void Check(bool pass,string message,bool note=true){if(!pass)throw new InvalidOperationException(message);if(note)notes.Add(message);}
        void Observe(string message,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert){errors++;notes.Add(message);}}
        void Capture(Camera camera,string name)
        {
            var file=Path.Combine(output,name+".png");Directory.CreateDirectory(Path.GetDirectoryName(file));
            var rt=new RenderTexture(960,640,24);rt.Create();var old=camera.targetTexture;var active=RenderTexture.active;
            var tex=new Texture2D(960,640,TextureFormat.RGB24,false);
            try{camera.targetTexture=rt;camera.aspect=1.5f;camera.Render();RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,960,640),0,0);tex.Apply();File.WriteAllBytes(file,tex.EncodeToPNG());}
            finally{camera.targetTexture=old;RenderTexture.active=active;rt.Release();Destroy(rt);Destroy(tex);}
        }
    }
}
#endif
