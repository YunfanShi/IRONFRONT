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
    public sealed partial class PrototypeWristAuditProbe : MonoBehaviour
    {
        [Serializable] class JointSample
        {
            public string item,side,state;public float phase,pitch,swing,twist,minArea,maxArea;public int vertices;
            public float bakeError,bindScale,skinScale,manualArea;
            public Vector3 elbow,wrist,restAxis;public Quaternion restRelative,currentRelative;
            public Vector3[] reference,posed;public float[] handWeights;
        }
        [Serializable] class Report {public List<JointSample> samples=new List<JointSample>();}
        string output;PrototypeRuntime game;PrototypePlayer player;PrototypeSoldierVisual soldier;Camera detail;
        Vector3 origin;Report report=new Report();int errors;bool full;
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();
            for(int i=0;i+1<args.Length;i++)if(args[i]=="-ironfrontWristProbe")
            {
                var probe=new GameObject("Wrist shape audit").AddComponent<PrototypeWristAuditProbe>();
                probe.output=Path.GetFullPath(args[i+1]);probe.full=args.Contains("-wristFull");
            }
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);Application.runInBackground=true;
            Application.logMessageReceived+=(m,s,t)=>{if(t==LogType.Error||t==LogType.Exception||t==LogType.Assert)errors++;};
            var task=Run();Exception failure=null;
            while(true){bool more=false;object next=null;try{more=task.MoveNext();if(more)next=task.Current;}catch(Exception ex){failure=ex;}if(!more||failure!=null)break;yield return next;}
            File.WriteAllText(Path.Combine(output,"samples.json"),JsonUtility.ToJson(report,true));
            File.WriteAllText(Path.Combine(output,"complete.txt"),"Samples="+report.samples.Count+"\nErrors="+errors+"\n"+(failure==null?"CAPTURE_COMPLETE":failure.ToString()));
            Application.Quit(failure==null&&errors==0?0:1);
        }
        IEnumerator Run()
        {
            for(int i=0;i<600;i++){game=FindAnyObjectByType<PrototypeRuntime>();if(game!=null&&game.Player!=null)break;yield return null;}
            game.BeginBattle();game.Frontend.Close();game.SetSupportMenu(false);
            foreach(var b in game.Bots){b.enabled=false;b.gameObject.SetActive(false);}
            foreach(var v in game.Vehicles.OfType<MonoBehaviour>()){v.enabled=false;v.gameObject.SetActive(false);}
            game.enabled=false;player=game.Player;player.enabled=false;soldier=player.GetComponent<PrototypeSoldierVisual>();soldier.enabled=false;
            origin=new Vector3(-325,PrototypeWorldVisual.InfantrySurfaceAt(-325,-320)+.3f,-320);
            player.transform.SetPositionAndRotation(origin,Quaternion.identity);player.ViewCamera.enabled=false;
            detail=new GameObject("Wrist detail camera").AddComponent<Camera>();detail.CopyFrom(player.ViewCamera);detail.enabled=false;
            if(full){var audit=RunFull();while(audit.MoveNext())yield return audit.Current;yield break;}
            foreach(string item in new[]{"frag","smoke","anti-armor","anti-air","MedicalKit","SupplyBag","RepairTool","Beacon"})
            {
                var role=item=="MedicalKit"?PrototypeInfantryClass.Medic:item=="Beacon"?PrototypeInfantryClass.Recon:item.StartsWith("anti-")||item=="RepairTool"?PrototypeInfantryClass.Engineer:PrototypeInfantryClass.Assault;
                player.ApplyLoadout(new PrototypeLoadout{role=role,primary=PrototypeInfantryRoles.DefaultWeapon(role),secondary=PrototypeWeaponId.Pistol,throwable=item=="smoke"?PrototypeThrowableId.Smoke:PrototypeThrowableId.Frag});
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
                float duration=item=="frag"||item=="smoke"?1.1f:item.StartsWith("anti-")?1.2f:2.2f;
                if(item=="frag"||item=="smoke"||item=="anti-armor")player.TryUseHeldEquipment();
                if(item=="anti-air")typeof(PrototypePlayer).GetMethod("BeginTacticalAction",Hidden).Invoke(player,new object[]{PrototypeTacticalAction.Launcher,item,1.2f,.45f});
                foreach(float phase in new[]{0f,.25f,.5f,.65f,.85f})
                foreach(float pitch in new[]{-65f,-10f,0f,65f})
                {
                    typeof(PrototypePlayer).GetField("tacticalElapsed",Hidden).SetValue(player,phase*duration);
                    typeof(PrototypePlayer).GetField("pitch",Hidden).SetValue(player,pitch);
                    typeof(PrototypePlayer).GetMethod("PositionInfantryCamera",Hidden).Invoke(player,new object[]{1f});
                    player.RefreshHeldPresentation();soldier.RefreshPose(true);
                    foreach(bool left in new[]{false,true})report.samples.Add(Measure(soldier.ArtRig,left,item,phase,pitch));
                    if(pitch==-10f || pitch==65f && phase==0f)
                    {
                        yield return null;
                        Capture(player.ViewCamera,item+"-view-"+phase.ToString("F2")+"-"+pitch);
                        var wrist=soldier.ArtRig.Bindings[item=="MedicalKit"?7:8].Bone;
                        var center=wrist.position;
                        detail.transform.position=center+player.ViewCamera.transform.TransformDirection(new Vector3(.08f,.05f,-.45f));
                        detail.transform.LookAt(center);detail.fieldOfView=42f;
                        Capture(detail,item+"-wrist-"+phase.ToString("F2")+"-"+pitch);
                    }
                }
                player.ClearHeldEquipment();yield return null;
            }
            foreach(PrototypeWeaponId weapon in Enum.GetValues(typeof(PrototypeWeaponId)))
            {
                EquipAuditWeapon(weapon);
                if(!player.IsFirstPerson)player.TogglePerspective();
                typeof(PrototypePlayer).GetField("pitch",Hidden).SetValue(player,-10f);
                typeof(PrototypePlayer).GetMethod("UpdateInfantryPresentation",Hidden).Invoke(player,null);
                var visual=(GameObject)typeof(PrototypePlayer).GetField("firstPersonWeapon",Hidden).GetValue(player);
                var rig=visual.GetComponentInChildren<PrototypeSoldierArtRig>();var art=visual.GetComponent<PrototypeWeaponArtRig>();
                foreach(float phase in new[]{0f,.10f,.25f,.50f,.75f,.90f,1f})
                {
                    art.SetPresentation(phase>0,phase,100f);
                    foreach(bool left in new[]{false,true})report.samples.Add(Measure(rig,left,weapon.ToString(),phase,-10f));
                    yield return null;
                    Capture(player.ViewCamera,weapon+"-view-"+phase.ToString("F2"));
                }
                yield return null;
            }
        }
        static float Weight(BoneWeight w,int bone)=>
            (w.boneIndex0==bone?w.weight0:0)+(w.boneIndex1==bone?w.weight1:0)+(w.boneIndex2==bone?w.weight2:0)+(w.boneIndex3==bone?w.weight3:0);
        static JointSample Measure(PrototypeSoldierArtRig rig,bool left,string item,float phase,float pitch,bool compact=false)
        {
            Transform elbow=rig.Bindings[left?5:6].Bone,hand=rig.Bindings[left?7:8].Bone;
            var skin=AuditSkin(rig,left);
            Mesh mesh=skin.sharedMesh;int ei=Array.IndexOf(skin.bones,elbow),hi=Array.IndexOf(skin.bones,hand);
            Matrix4x4 e=mesh.bindposes[ei].inverse,h=mesh.bindposes[hi].inverse;
            Vector3 re=e.MultiplyPoint3x4(Vector3.zero),rh=h.MultiplyPoint3x4(Vector3.zero),axis=(rh-re).normalized;
            Quaternion rest=Quaternion.Inverse(e.rotation)*h.rotation,current=Quaternion.Inverse(elbow.rotation)*hand.rotation;
            Quaternion delta=current*Quaternion.Inverse(rest);
            Vector3 localAxis=Quaternion.Inverse(e.rotation)*axis;
            Vector3 qv=new Vector3(delta.x,delta.y,delta.z),projection=Vector3.Project(qv,localAxis);
            Quaternion twist=new Quaternion(projection.x,projection.y,projection.z,delta.w).normalized;
            Quaternion swing=delta*Quaternion.Inverse(twist);
            var sample=new JointSample{item=item,side=left?"left":"right",phase=phase,pitch=pitch,
                swing=Quaternion.Angle(Quaternion.identity,swing),twist=Quaternion.Angle(Quaternion.identity,twist),
                elbow=elbow.position,wrist=hand.position,restAxis=localAxis,restRelative=rest,currentRelative=current};
            var baked=new Mesh();skin.BakeMesh(baked,true);
            try
            {
                var original=mesh.vertices;var posed=baked.vertices;var weights=mesh.boneWeights;
                var refs=new List<Vector3>();var poses=new List<Vector3>();var manual=new List<Vector3>();var hw=new List<float>();
                var matrices=skin.bones.Select((bone,b)=>bone.localToWorldMatrix*mesh.bindposes[b]).ToArray();
                for(int i=0;i<original.Length;i++)
                {
                    float along=Vector3.Dot(original[i]-rh,axis);
                    if(Weight(weights[i],hi)+Weight(weights[i],ei)<.8f || along<-.09f || along>.035f)continue;
                    refs.Add(Quaternion.Inverse(e.rotation)*(original[i]-rh));
                    // Bone and renderer transforms can have different uniform
                    // scales in the isolated weapon rig. Normalize by the actual
                    // bind-to-world bone map, not the renderer container scale.
                    float bindScale=(elbow.localToWorldMatrix*mesh.bindposes[ei]).lossyScale.x;
                    // Explicit scaled baking keeps the renderer-local mesh
                    // consistent with its bind matrices on the isolated rig.
                    // Cross-check below against independent four-weight skinning.
                    Vector3 bakedWorld=skin.transform.TransformPoint(posed[i]);
                    poses.Add(Quaternion.Inverse(elbow.rotation)*(bakedWorld-hand.position)/bindScale);
                    var w=weights[i];
                    Vector3 world=matrices[w.boneIndex0].MultiplyPoint3x4(original[i])*w.weight0+matrices[w.boneIndex1].MultiplyPoint3x4(original[i])*w.weight1+
                        matrices[w.boneIndex2].MultiplyPoint3x4(original[i])*w.weight2+matrices[w.boneIndex3].MultiplyPoint3x4(original[i])*w.weight3;
                    sample.bakeError=Mathf.Max(sample.bakeError,Vector3.Distance(world,bakedWorld));
                    sample.bindScale=bindScale;sample.skinScale=skin.transform.lossyScale.x;
                    manual.Add(Quaternion.Inverse(elbow.rotation)*(world-hand.position)/bindScale);
                    hw.Add(Weight(weights[i],hi));
                }
                sample.vertices=refs.Count;
                sample.minArea=sample.manualArea=float.PositiveInfinity;sample.maxArea=0f;
                for(int ring=-8;ring<=2;ring++)
                {
                    var indices=new List<int>();
                    for(int i=0;i<refs.Count;i++)if(Mathf.Abs(Vector3.Dot(refs[i],localAxis)-ring*.01f)<.006f && hw[i]>.1f && hw[i]<.9f)indices.Add(i);
                    if(indices.Count<5)continue;
                    float ratio=SectionArea(poses,indices)/SectionArea(refs,indices);
                    sample.manualArea=Mathf.Min(sample.manualArea,SectionArea(manual,indices)/SectionArea(refs,indices));
                    sample.minArea=Mathf.Min(sample.minArea,ratio);sample.maxArea=Mathf.Max(sample.maxArea,ratio);
                }
                if(!compact){sample.reference=refs.ToArray();sample.posed=poses.ToArray();sample.handWeights=hw.ToArray();}
            }
            finally{Destroy(baked);}
            return sample;
        }
        void Capture(Camera camera,string name)
        {
            var rt=new RenderTexture(1280,800,24);rt.Create();var old=camera.targetTexture;var active=RenderTexture.active;
            var image=new Texture2D(1280,800,TextureFormat.RGB24,false);
            try{camera.targetTexture=rt;camera.aspect=1.6f;camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1280,800),0,0);image.Apply();File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());}
            finally{camera.targetTexture=old;RenderTexture.active=active;rt.Release();Destroy(rt);Destroy(image);}
        }
    }
}
#endif
