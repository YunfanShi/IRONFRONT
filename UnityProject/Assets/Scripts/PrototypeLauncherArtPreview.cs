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
    // Optional captures from the real player and equipment factory; inert in ordinary play.
    public sealed class PrototypeLauncherArtPreview : MonoBehaviour
    {
        private string output;
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-ironfrontLauncherPreview")
                    new GameObject("Launcher art preview").AddComponent<PrototypeLauncherArtPreview>().output = Path.GetFullPath(args[i + 1]);
        }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(output);
            var notes = new List<string>();
            var work = CaptureViews(notes);
            Exception failure = null;
            while (true)
            {
                object next = null;
                bool more = false;
                try { more = work.MoveNext(); if (more) next = work.Current; }
                catch (Exception ex) { failure = ex; }
                if (!more || failure != null) break;
                yield return next;
            }
            File.WriteAllText(Path.Combine(output, "capture.txt"), string.Join("\n", notes) +
                (failure == null ? "\nCAPTURE_COMPLETE" : "\n" + failure));
            Debug.Log(failure == null ? "LAUNCHER_PREVIEW_COMPLETE" : "LAUNCHER_PREVIEW_FAILED " + failure);
            Application.Quit(failure == null ? 0 : 1);
        }

        private IEnumerator CaptureViews(List<string> notes)
        {
            PrototypeRuntime game = null;
            for (int i = 0; i < 600; i++)
            {
                game = FindAnyObjectByType<PrototypeRuntime>();
                if (game != null && game.Player != null) break;
                yield return null;
            }
            if (game == null || game.Player == null) throw new InvalidOperationException("Player unavailable");
            game.BeginBattle();
            game.Frontend.Close();
            game.SetSupportMenu(false);
            foreach (var bot in game.Bots) { bot.enabled = false; bot.gameObject.SetActive(false); }
            foreach (var vehicle in game.Vehicles.OfType<MonoBehaviour>()) vehicle.gameObject.SetActive(false);
            game.enabled = false;
            var player = game.Player;
            player.enabled = false;
            var soldier = player.GetComponent<PrototypeSoldierVisual>();
            soldier.enabled = false;
            var position = new Vector3(-325f, PrototypeWorldVisual.InfantrySurfaceAt(-325f, -320f) + .3f, -320f);
            player.transform.SetPositionAndRotation(position, Quaternion.identity);
            player.ApplyLoadout(new PrototypeLoadout { role = PrototypeInfantryClass.Engineer,
                primary = PrototypeWeaponId.Carbine, secondary = PrototypeWeaponId.Pistol });
            var camera = player.ViewCamera;
            camera.enabled = false;
            var third = new GameObject("Launcher external camera").AddComponent<Camera>();
            third.CopyFrom(camera);
            third.enabled = false;
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
            foreach (bool antiAir in new[] { false, true })
            {
                player.ClearHeldEquipment();
                bool equipped = antiAir ? player.TryEquipAntiAirLauncher() : player.TryEquipLauncher();
                string key = antiAir ? "AntiAirLauncher" : "AntiArmorLauncher";
                var art = player.HeldEquipmentVisual != null ? player.HeldEquipmentVisual.GetComponent<PrototypeEquipmentArt>() : null;
                if (!equipped || art == null || art.AssetKey != key) throw new InvalidOperationException("Authored launcher did not load: " + key);
                notes.Add(key + " loaded; LODs=" + art.GetComponent<LODGroup>().GetLODs().Length);
                foreach (int view in new[] { 0, 1, 2 })
                {
                    bool first = view != 0;
                    if (player.IsFirstPerson != first) player.TogglePerspective();
                    typeof(PrototypePlayer).GetField("pitch", Hidden).SetValue(player, 0f);
                    typeof(PrototypePlayer).GetField("aiming", Hidden).SetValue(player, view == 2);
                    camera.transform.SetPositionAndRotation(position + Vector3.up * 1.62f, Quaternion.identity);
                    camera.fieldOfView = view == 2 ? (antiAir ? player.AntiAirAimFieldOfView : 55f) : 76f;
                    for (int warmup = 0; warmup < 3; warmup++) { player.RefreshHeldPresentation(); yield return null; }
                    third.transform.position = position + new Vector3(2.1f, 1.65f, 2.8f);
                    third.transform.LookAt(position + new Vector3(0f, 1.05f, .25f));
                    third.fieldOfView = 40f;
                    Capture(first ? camera : third, key + (view == 0 ? "-third" : view == 1 ? "-first" : "-aim"));
                    notes.Add(key + " view=" + view + " grips=" + soldier.TacticalContactError);
                }
            }
        }

        private void Capture(Camera camera, string name)
        {
            var target = new RenderTexture(1280, 800, 24);
            target.Create();
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var image = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target; camera.aspect = 1.6f; camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
                target.Release(); Destroy(target); Destroy(image);
            }
        }
    }
}
#endif
