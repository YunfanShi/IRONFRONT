#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Opt-in regression for impact visibility across the real return-to-lobby scene reload.
    public sealed class PrototypeImpactVisibilityProbe : MonoBehaviour
    {
        private const int Width = 960, Height = 600;
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly string[] Surfaces = { "soil", "road", "wall", "far-wall" };
        private static readonly int ImpactId = Shader.PropertyToID("_Impact");
        private MaterialPropertyBlock properties;
        private string output;
        private RenderTexture target;
        private Texture2D readback;
        private int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-ironfrontImpactProbe");
            if (index < 0 || index + 1 >= args.Length) return;
            var probe = new GameObject("Impact visibility review").AddComponent<PrototypeImpactVisibilityProbe>();
            DontDestroyOnLoad(probe.gameObject);
            probe.output = Path.GetFullPath(args[index + 1]);
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            properties = new MaterialPropertyBlock();
            Application.runInBackground = true;
            Time.captureDeltaTime = 1f / 30f;
            target = RenderTexture.GetTemporary(Width, Height, 24);
            readback = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            for (int round = 0; round < 2; round++)
            {
                var game = FindAnyObjectByType<PrototypeRuntime>();
                game.Frontend.Close();
                game.BeginBattle();
                foreach (var bot in game.Bots) bot.gameObject.SetActive(false);
                game.Player.enabled = false;
                if (!game.Player.IsFirstPerson) game.Player.TogglePerspective();

                foreach (string surface in Surfaces)
                    yield return CheckShot(game, round, surface);
                yield return CheckBlast(game, round);

                if (round == 0)
                {
                    while (Time.time < 8f) yield return null;
                    typeof(PrototypeRuntime).GetMethod("ReturnToLobby", Private).Invoke(game, null);
                    do { yield return null; } while (game != null);
                }
            }
            Debug.Log($"IMPACT VISIBILITY {(failures == 0 ? "PASS" : "FAIL")} failures={failures}");
            RenderTexture.ReleaseTemporary(target);
            Destroy(readback);
            Application.Quit(failures == 0 ? 0 : 1);
        }

        private IEnumerator CheckShot(PrototypeRuntime game, int round, string surface)
        {
            var player = game.Player;
            var cam = player.ViewCamera;
            var wall = PrototypeLayout.Blocks.First(b => b.Kind == "wall");
            bool onWall = surface.EndsWith("wall", StringComparison.Ordinal);
            var site = onWall ? wall.Position + new Vector2(.73f, -wall.Depth * .5f) :
                surface == "soil" ? new Vector2(-130, -280) : new Vector2(-145, -200.55f);
            var aim = new Vector3(site.x, PrototypeLayout.HeightAt(site.x, site.y) + (onWall ? 2f : 0f), site.y);
            float range = onWall ? (surface == "far-wall" ? 24f : 8f) : 6f;
            var feet = aim + Vector3.back * range;
            feet.y = PrototypeWorldVisual.InfantrySurfaceAt(feet.x, feet.z);
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false;
            player.transform.SetPositionAndRotation(feet, Quaternion.identity);
            controller.enabled = true;
            cam.transform.position = feet + Vector3.up * 1.65f;
            cam.transform.LookAt(aim);
            yield return null;

            int ammo = player.ActiveKit.Ammo;
            typeof(PrototypePlayer).GetMethod("Fire", Private).Invoke(player, null);
            for (int i = 0; i < 4; i++) yield return null;
            var contacts = game.GroundImpacts.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.enabled && (r.transform.position - aim).sqrMagnitude < 4f).ToArray();
            var burst = contacts.FirstOrDefault(r => r.name == "Ground ejecta");
            var mark = contacts.FirstOrDefault(r => r.name == "Ground scuff" && burst != null &&
                ImpactParameters(r).Equals(ImpactParameters(burst)));
            if (ammo - player.ActiveKit.Ammo != 1 || burst == null || mark == null)
            {
                Debug.LogError($"IMPACT case lost round={round} surface={surface} contacts={contacts.Length}");
                failures++;
                yield break;
            }

            var hit = ImpactParameters(burst);
            var center = cam.WorldToViewportPoint(burst.transform.position);
            var both = Capture(cam);
            File.WriteAllBytes(Path.Combine(output, $"{round}-{surface}.jpg"), readback.EncodeToJPG(90));
            burst.enabled = false;
            var markOnly = Capture(cam);
            mark.enabled = false;
            var neither = Capture(cam);
            burst.enabled = true;
            mark.enabled = true;
            int burstPixels = Changed(both, markOnly, center);
            int markPixels = Changed(markOnly, neither, center);
            Debug.Log($"IMPACT PIXELS round={round} {surface} burst={burstPixels} mark={markPixels} finish={hit.w} " +
                $"clockDifference={Time.time - Time.timeSinceLevelLoad:F3} shaderAge={Time.time - hit.x:F3}");
            if (burstPixels == 0 || (surface != "far-wall" && markPixels == 0)) failures++;
            for (int i = 0; i < 28; i++) yield return null;
        }

        private Vector4 ImpactParameters(MeshRenderer renderer)
        {
            renderer.GetPropertyBlock(properties);
            return properties.GetVector(ImpactId);
        }

        private IEnumerator CheckBlast(PrototypeRuntime game, int round)
        {
            var cam = game.Player.ViewCamera;
            var point = cam.transform.position + cam.transform.forward * 10f;
            game.Blasts.Show(point, 3f);
            for (int i = 0; i < 6; i++) yield return null;
            var plume = game.Blasts.GetComponentsInChildren<MeshRenderer>().First(r => r.enabled && r.name == "Blast plume");
            var visible = Capture(cam);
            plume.enabled = false;
            int pixels = Changed(visible, Capture(cam), cam.WorldToViewportPoint(point));
            plume.enabled = true;
            Debug.Log($"BLAST PIXELS round={round} pixels={pixels}");
            if (pixels == 0) failures++;
        }

        private Color32[] Capture(Camera cam)
        {
            var oldTarget = cam.targetTexture;
            var oldActive = RenderTexture.active;
            cam.targetTexture = target;
            cam.Render();
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            readback.Apply();
            var pixels = readback.GetPixels32();
            cam.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            return pixels;
        }

        private static int Changed(Color32[] a, Color32[] b, Vector3 center)
        {
            int x = Mathf.RoundToInt(center.x * Width), y = Mathf.RoundToInt(center.y * Height);
            int count = 0;
            for (int row = Mathf.Max(0, y - 55); row < Mathf.Min(Height, y + 75); row++)
                for (int col = Mathf.Max(0, x - 85); col < Mathf.Min(Width, x + 85); col++)
                {
                    int index = row * Width + col;
                    var p = a[index];
                    var q = b[index];
                    if (Math.Abs(p.r - q.r) >= 4 || Math.Abs(p.g - q.g) >= 4 || Math.Abs(p.b - q.b) >= 4)
                        count++;
                }
            return count;
        }
    }
}
#endif
