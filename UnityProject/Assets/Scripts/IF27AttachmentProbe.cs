#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ironfront.UnityPrototype
{
    public sealed class IF27AttachmentProbe : MonoBehaviour
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        string output;
        int errors;
        const string Key="ironfront.unity.loadout";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,"-if27AttachmentProbe");
            if(i>=0 && i+1<args.Length)
                new GameObject("IF27 development checks").AddComponent<IF27AttachmentProbe>().output=args[i+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);Application.runInBackground=true;
            bool had=PlayerPrefs.HasKey(Key);string previous=PlayerPrefs.GetString(Key);
            Application.logMessageReceived+=Observe;
            var run=Verify();Exception failure=null;
            while(true)
            {
                bool more=false;
                try{more=run.MoveNext();}catch(Exception ex){failure=ex;}
                if(!more)break;
                yield return run.Current;
            }
            Application.logMessageReceived-=Observe;
            if(had)PlayerPrefs.SetString(Key,previous);else PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
            bool pass=failure==null && errors==0;
            File.WriteAllText(Path.Combine(output,"result.txt"),(pass?"PASS":"FAIL")+" "+Application.version+" errors="+errors+"\n"+failure);
            Application.Quit(pass?0:1);
        }
        void Observe(string message,string trace,LogType type)
        { if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert) errors++; }
        static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        static object Field(object obj,string name)=>obj.GetType().GetField(name,Private).GetValue(obj);
        static void Click(VisualElement root,string name)
        {
            var b=root.Q<Button>(name);
            Check(b!=null && b.enabledInHierarchy && b.resolvedStyle.display!=DisplayStyle.None,"missing button "+name);
            typeof(Clickable).GetMethod("Invoke",Private).Invoke(b.clickable,new object[]{null});
        }
        Texture2D Capture(string name)
        {
            var shot=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(output,name+".png"),shot.EncodeToPNG());
            return shot;
        }
        static void CheckOpticalImage(Texture2D aimed, Texture2D unobstructed)
        {
            // Compare the real window pixels with a 2x crop from the same camera, without the viewmodel.
            float totalError = 0f;
            int samples = 0;
            for (int y = -3; y <= 3; y++)
                for (int x = -3; x <= 3; x++)
                {
                    if (x == 0 && y == 0) continue;
                    var offset = new Vector2(x, y) * .019f;
                    offset.x *= (float)aimed.height / aimed.width;
                    Color actual = aimed.GetPixelBilinear(.5f + offset.x, .5f + offset.y);
                    Color expected = unobstructed.GetPixelBilinear(.5f + offset.x / 2f, .5f + offset.y / 2f);
                    totalError += Mathf.Abs(actual.r - expected.r) + Mathf.Abs(actual.g - expected.g) + Mathf.Abs(actual.b - expected.b);
                    samples++;
                }
            float meanError = totalError / (3 * samples);
            Debug.Log($"IF27 2x lens mean RGB error = {meanError:F4} over {samples} samples");
            Check(meanError < .07f, "2x lens must match the surrounding world");
        }
        IEnumerator Verify()
        {
            var game=FindAnyObjectByType<PrototypeRuntime>();
            for(int i=0;i<300 && (game==null||game.Player==null||game.Frontend==null);i++){yield return null;game=FindAnyObjectByType<PrototypeRuntime>();}
            var menu=(PrototypeStartMenuView)Field(game.Frontend,"startMenu");var root=menu.Root;
            Check(JsonUtility.FromJson<PrototypeLoadout>("{\"primary\":0}").carbine.Count==0,"old loadout");
            var rifle = new PrototypeInfantryKit(PrototypeInfantryClass.Assault, PrototypeWeaponId.BattleRifle,
                new IF27Attachments { optic = IF27Optic.Prism, grip = IF27Grip.L1 });
            Check(rifle.Attachments.Count == 0 && rifle.Attachments.Strafe == 1f, "other primary uses factory settings");
            rifle.EquipWeapon(PrototypeWeaponId.Carbine);
            Check(rifle.Attachments.Count == 2, "carbine remembers its parts");
            Click(root,"tab-loadout");Click(root,"class-assault");Click(root,"slot-primary");Click(root,"weapon-carbine");
            yield return null;Click(root,"edit-if27");yield return null;
            Click(root,"part-0-0");Click(root,"part-1-0");Click(root,"part-2-0");
            Click(root,"part-0-1");Click(root,"part-2-2");Click(root,"part-1-2");
            Check(root.Q<Label>("loadout-picker-hint").text.Contains("已装满"),"slot limit");
            Click(root,"part-2-2");
            yield return new WaitForEndOfFrame();Destroy(Capture("01-gunsmith"));Click(root,"gunsmith-apply");yield return null;
            var saved=PrototypeLoadout.Load();
            Check(saved.carbine.Count==2 && saved.carbine.optic==IF27Optic.Prism && saved.carbine.magazine==IF27Magazine.M40,"save applied");
            Click(root,"edit-if27");Click(root,"part-0-0");Click(root,"part-1-1");Click(root,"loadout-picker-close");
            Check(menu.Loadout.carbine.Key==saved.carbine.Key,"cancel draft");
            Click(root, "edit-if27");
            Click(root, "part-2-1");
            menu.HandleLoadoutAccept();
            Check(PrototypeLoadout.Load().carbine.magazine == IF27Magazine.Q25, "keyboard apply");
            Click(root, "edit-if27");
            Click(root, "part-2-2");
            Click(root, "gunsmith-apply");
            Click(root,"loadout-picker-done");Click(root,"loadout-complete");Click(root,"solo-button");
            // Breakthrough starts with a narrated briefing; its duration is independent of frame rate.
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!game.MatchStarted && Time.realtimeSinceStartup < deadline) yield return null;
            var player=game.Player;
            Check(game.MatchStarted && player.Kit.Ammo==40 && player.Kit.Reserve==140,"real solo deployment inventory");
            player.enabled=false;Time.captureDeltaTime=1f/30;
            var fp=(PrototypeWeaponArtRig)Field(player,"firstPersonArt");
            var tp=(PrototypeWeaponArtRig)Field(player,"rifleArt");
            foreach(var rig in new[]{fp,tp})
                Check(rig.Magazine.Find("M40") && rig.Sight.parent.Find("Prism"),"world/view actual parts");
            if(!player.IsFirstPerson)player.TogglePerspective();
            var present=player.GetType().GetMethod("UpdateInfantryPresentation",Private);
            player.GetType().GetField("aiming",Private).SetValue(player,true);
            for(int i=0;i<28;i++){present.Invoke(player,null);yield return null;}
            var lens=fp.Sight.parent.Find("Prism").GetComponent<Renderer>();
            Check(fp.ScopeViewActive && lens.sharedMaterials.Any(m=>m.shader.name=="IRONFRONT/Prism Display"),"actual optical display");
            yield return new WaitForEndOfFrame();
            var aimed = Capture("02-prism");
            fp.gameObject.SetActive(false);
            yield return null;
            yield return new WaitForEndOfFrame();
            var unobstructed = ScreenCapture.CaptureScreenshotAsTexture();
            CheckOpticalImage(aimed, unobstructed);
            Destroy(aimed);
            Destroy(unobstructed);
            fp.gameObject.SetActive(true);
            player.GetType().GetField("aiming",Private).SetValue(player,false);present.Invoke(player,null);
            player.Kit.TryFire(Time.time);Check(player.Kit.StartReload(Time.time),"start reload");
            float end=player.Kit.ReloadEndsAt;Check(Mathf.Abs(end-Time.time-2.28f)<.005f,"M40 timing");
            player.Kit.Tick(end-.01f);Check(player.Kit.Ammo==39,"reload timing guard");
            while (Time.time < end - player.Kit.Weapon.ReloadSeconds * .47f)
            {
                present.Invoke(player, null);
                yield return null;
            }
            present.Invoke(player, null);
            var fresh=(Transform)Field(fp,"freshMagazine");
            Check(fresh.gameObject.activeSelf && fresh.Find("M40") && fresh.Find("M40").GetComponent<Renderer>().enabled,"fresh M40 in hand");
            while (Time.time < end - player.Kit.Weapon.ReloadSeconds * .27f)
            {
                present.Invoke(player, null);
                yield return null;
            }
            present.Invoke(player, null);
            yield return new WaitForEndOfFrame();Destroy(Capture("03-exchange"));
            player.Kit.Tick(end);Check(player.Kit.Ammo==40 && player.Kit.Reserve==139,"refill and accounting");
            foreach(var grip in new[]{IF27Grip.L1,IF27Grip.S2})
            {
                saved.carbine=new IF27Attachments{grip=grip,magazine=IF27Magazine.Q25};player.ApplyLoadout(saved);
                fp=(PrototypeWeaponArtRig)Field(player,"firstPersonArt");
                Check(player.Kit.Ammo==25 && player.Kit.Reserve==155 && Mathf.Abs(player.Kit.Weapon.ReloadSeconds-1.558f)<.001f,"Q25 data");
                Check(fp.Sight.parent.Find(grip.ToString()) && fp.Magazine.Find("Q25"),"installed "+grip);
                Check(grip==IF27Grip.S2?player.Kit.Weapon.AdsSpread<.0022f:player.Kit.Weapon.HipSpread>.010f,"grip stats");
            }
            var swap=player.GetType().GetMethod("EquipSecondary",Private);
            swap.Invoke(player,new object[]{true});Check(player.ActiveWeapon.Id==PrototypeWeaponId.Pistol && player.ActiveWeapon.Magazine==15,"secondary unaffected");
            swap.Invoke(player,new object[]{false});Check(player.ActiveWeapon.Magazine==25,"primary restored");
        }
    }
}
#endif
