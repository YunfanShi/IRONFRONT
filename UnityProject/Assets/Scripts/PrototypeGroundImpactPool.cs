using UnityEngine;
using UnityEngine.Rendering;

namespace Ironfront.UnityPrototype
{
    public sealed class PrototypeGroundImpactPool : MonoBehaviour
    {
        private const float BurstSeconds = .84f, MarkSeconds = 5.5f;
        // The shader ages each effect with _Time.y, which uses Time.time across scene reloads.
        private static readonly int ImpactId = Shader.PropertyToID("_Impact");
        private readonly Slot[] bursts = new Slot[32], marks = new Slot[96];
        private MaterialPropertyBlock properties;
        private Material material;
        private Mesh burstMesh, markMesh;
        private int nextBurst, nextMark;
        private int sequence, lastReceived;
        private const int MaxSnapshotHits = 24;
        private const float ReplayWindow = .32f;
        private uint variation = 431;
        internal PrototypeGroundSurfaces Surfaces { get; } = new PrototypeGroundSurfaces();

        private struct Slot
        {
            public MeshRenderer Renderer;
            public float Ends;
            public PrototypeLanGroundHit Hit;
        }

        private void Awake()
        {
            material = new Material(Resources.Load<Shader>("Effects/GroundImpact"));
            properties = new MaterialPropertyBlock();
            markMesh = MakeMesh(0,1);
            burstMesh = MakeMesh(1,16);
            Prepare(marks,markMesh,"Ground scuff");
            Prepare(bursts,burstMesh,"Ground ejecta");
        }

        // Vertex XY is a quad corner. Z identifies the mark, a chip, or a dust lobe in the shader.
        internal static Mesh MakeMesh(int first, int count, string label = null)
        {
            var vertices = new Vector3[count * 4];
            var indices = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                int v = i * 4, k = i * 6, id = first + i;
                vertices[v] = new Vector3(-1,-1,id); vertices[v+1] = new Vector3(1,-1,id);
                vertices[v+2] = new Vector3(1,1,id); vertices[v+3] = new Vector3(-1,1,id);
                indices[k] = v; indices[k+1] = v+1; indices[k+2] = v+2;
                indices[k+3] = v; indices[k+4] = v+2; indices[k+5] = v+3;
            }
            var mesh = new Mesh { name = label ?? (first == 0 ? "Ground mark" : "Ground debris and dust"),
                vertices = vertices, triangles = indices };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (first == 0 ? 1.6f : 6f));
            mesh.UploadMeshData(true);
            return mesh;
        }

        private void Prepare(Slot[] slots, Mesh mesh, string label)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                var item = new GameObject(label);
                item.transform.SetParent(transform, false);
                item.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = item.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                slots[i].Renderer = renderer;
            }
        }

        internal void Show(Vector3 point, Vector3 normal, Vector3 incoming, float size)
        {
            GroundFinish finish = Surfaces.Sample(ref point, ref normal);
            Emit(point,normal,incoming,size,finish);
        }

        internal void ShowContact(PrototypeRuntime game, Collider collider, Vector3 point, Vector3 normal, Vector3 incoming, float size)
        {
            if (collider == null || collider.gameObject == game.TerrainCollider.gameObject) return;
            GroundFinish finish;
            var t = collider.transform;
            if (Surfaces.Fittings.TryGetValue(collider,out finish))
            {
                Emit(point,normal,incoming,size,finish);
                return;
            }
            if (t.parent == game.transform && Surfaces.Facades.TryGetValue(new Vector2(t.position.x,t.position.z),out var boxes))
            {
                // Collision uses a coarse footprint. Project onto its visible bays, ribs and boards.
                var ray = new Ray(point + normal*4f,-normal);
                float nearest = 8f;
                finish = GroundFinish.Masonry;
                foreach (var box in boxes)
                    if (box.Cast(ray,out float distance,out Vector3 faceNormal) && distance < nearest)
                    { nearest = distance; normal = faceNormal; finish = box.Finish; }
                if (nearest == 8f) return;
                point = ray.GetPoint(nearest);
            }
            else if (collider.GetComponentInParent<PrototypePlayer>() != null ||
                collider.GetComponentInParent<PrototypeBot>() != null || collider.GetComponentInParent<PrototypeRemotePlayer>() != null)
                finish = GroundFinish.Soft;
            else if (collider.attachedRigidbody != null || collider.GetComponentInParent<PrototypeAmmoSupplyPoint>() != null ||
                PrototypeVehicleHit.Find(collider) != null)
                finish = GroundFinish.LooseMetal;
            else finish = GroundFinish.Masonry;
            Emit(point,normal,incoming,size,finish);
        }

        private void Emit(Vector3 point, Vector3 normal, Vector3 incoming, float size, GroundFinish finish)
        {
            variation = unchecked(1664525u * variation + 1013904223u);
            float seed = (variation >> 8) * (1f / 16777216f);
            Vector3 forward = Vector3.ProjectOnPlane(incoming,normal);
            if (forward.sqrMagnitude < .0001f)
                forward = Vector3.ProjectOnPlane(Mathf.Abs(normal.y) < .9f ? Vector3.up : Vector3.forward,normal);
            Quaternion orientation = Quaternion.LookRotation(forward,normal);
            float now = Time.time;
            var hit = new PrototypeLanGroundHit { seq = ++sequence, point = point + normal * .009f,
                turn = orientation, size = size, seed = seed, finish = (int)finish };
            Paint(hit, now);
        }

        private void Paint(PrototypeLanGroundHit hit, float now)
        {
            var point = hit.point;
            var orientation = hit.turn;
            properties.SetVector(ImpactId, new Vector4(now,hit.seed,hit.size,hit.finish));
            marks[nextMark].Hit = hit;
            Place(ref marks[nextMark],point,orientation,now+MarkSeconds);
            // Moving or destructible targets receive only a short contact burst.
            marks[nextMark].Renderer.enabled = hit.finish < (int)GroundFinish.LooseMetal;
            Place(ref bursts[nextBurst],point,orientation,now+BurstSeconds);
            nextMark = (nextMark + 1) % marks.Length;
            nextBurst = (nextBurst + 1) % bursts.Length;
        }

        // Send a short overlapping window because the client consumes only the latest world snapshot.
        internal PrototypeLanGroundHit[] CaptureRecent()
        {
            float now = Time.time;
            int count = 0;
            while (count < MaxSnapshotHits)
            {
                int index = (nextMark - 1 - count + marks.Length) % marks.Length;
                if (marks[index].Hit.seq == 0 || now - (marks[index].Ends - MarkSeconds) > ReplayWindow) break;
                count++;
            }
            if (count == 0) return null;
            var hits = new PrototypeLanGroundHit[count];
            for (int i = 0; i < count; i++)
            {
                int index = (nextMark - count + i + marks.Length) % marks.Length;
                hits[i] = marks[index].Hit;
                hits[i].age = Mathf.Max(0, now - (marks[index].Ends - MarkSeconds));
            }
            return hits;
        }

        internal void ResetReplica() => lastReceived = 0;

        internal void ApplyRecent(PrototypeLanGroundHit[] hits)
        {
            if (hits == null) return;
            float now = Time.time;
            foreach (var hit in hits)
            {
                if (hit.seq <= lastReceived) continue;
                lastReceived = hit.seq;
                Paint(hit,now - Mathf.Clamp(hit.age,0,ReplayWindow));
            }
        }

        private void Place(ref Slot slot, Vector3 point, Quaternion orientation, float ends)
        {
            slot.Renderer.transform.SetPositionAndRotation(point,orientation);
            slot.Renderer.SetPropertyBlock(properties);
            slot.Renderer.enabled = true;
            slot.Ends = ends;
        }

        private void LateUpdate()
        {
            float now = Time.time;
            Expire(bursts,now);
            Expire(marks,now);
        }

        private static void Expire(Slot[] slots, float now)
        {
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Ends > 0f && now >= slots[i].Ends)
                {
                    slots[i].Renderer.enabled = false;
                    slots[i].Ends = 0f;
                }
        }

        private void OnDestroy()
        {
            if (markMesh != null) Destroy(markMesh);
            if (burstMesh != null) Destroy(burstMesh);
            if (material != null) Destroy(material);
        }
    }
}
