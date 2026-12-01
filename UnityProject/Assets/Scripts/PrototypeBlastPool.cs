using UnityEngine;
using UnityEngine.Rendering;

namespace Ironfront.UnityPrototype
{
    public sealed class PrototypeBlastPool : MonoBehaviour
    {
        private const float Lifetime = 1.9f;
        // The shader ages each effect with _Time.y, which uses Time.time across scene reloads.
        private static readonly int BlastId = Shader.PropertyToID("_Blast");
        private readonly MeshRenderer[] plumes = new MeshRenderer[12];
        private readonly float[] births = new float[12];
        private readonly Light[] flashes = new Light[3];
        private readonly float[] lightStarts = new float[3];
        private Material material;
        private Mesh mesh;
        private MaterialPropertyBlock properties;
        private int next, nextLight;
        private uint variation = 9731;

        private void Awake()
        {
            material = new Material(Resources.Load<Shader>("Effects/Blast"));
            properties = new MaterialPropertyBlock();
            mesh = PrototypeGroundImpactPool.MakeMesh(0,37,"Blast layers");
            mesh.bounds = new Bounds(Vector3.up,Vector3.one*9f);
            for (int i=0; i<plumes.Length; i++)
            {
                var go = new GameObject("Blast plume");
                go.transform.SetParent(transform,false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = plumes[i] = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
            }
            for (int i=0; i<flashes.Length; i++)
            {
                var go = new GameObject("Blast flash light");
                go.transform.SetParent(transform,false);
                var light = flashes[i] = go.AddComponent<Light>();
                light.color = new Color(1f,.62f,.31f);
                light.shadows = LightShadows.None;
                light.enabled = false;
            }
        }

        internal void Show(Vector3 point, float radius)
        {
            float now = Time.time;
            float scale = Mathf.Clamp(radius*.39f,.72f,4.2f);
            float groundY = PrototypeWorldVisual.InfantrySurfaceAt(point.x,point.z);
            float gap = (point.y-groundY)/scale;
            variation = unchecked(1664525u*variation+1013904223u);
            properties.SetVector(BlastId,new Vector4(now,(variation >> 8)*(1f/16777216f),gap,0));
            var plume = plumes[next];
            plume.transform.position = point;
            plume.transform.localScale = Vector3.one*scale;
            plume.SetPropertyBlock(properties);
            plume.enabled = true;
            births[next] = now;
            next = (next+1)%plumes.Length;

            var light = flashes[nextLight];
            light.transform.position = point + Vector3.up*.21f;
            light.range = scale*5f;
            light.intensity = 4f;
            light.enabled = true;
            lightStarts[nextLight] = now;
            nextLight = (nextLight+1)%flashes.Length;
        }

        private void LateUpdate()
        {
            float now = Time.time;
            for (int i=0; i<plumes.Length; i++)
                if (plumes[i].enabled && now-births[i]>=Lifetime) plumes[i].enabled = false;
            for (int i=0; i<flashes.Length; i++)
            {
                if (!flashes[i].enabled) continue;
                float fade = 1f-Mathf.Clamp01((now-lightStarts[i])/.15f);
                flashes[i].intensity = 4f*fade*fade;
                flashes[i].enabled = fade>0f;
            }
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
