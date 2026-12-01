using UnityEngine;
using UnityEngine.Rendering;

namespace Ironfront.UnityPrototype
{
    // Each shot uses two faces of one shared mesh. The shader orients them for each camera.
    public sealed class PrototypeMuzzleFlashPool : MonoBehaviour
    {
        private const int Capacity = 24;
        private static readonly int PulseId = Shader.PropertyToID("_Pulse");
        private readonly Flash[] slots = new Flash[Capacity];
        private Mesh mesh;
        private MaterialPropertyBlock properties;
        private uint variation = 17;
        private int next;

        private struct Flash
        {
            public MeshRenderer Renderer;
            public Transform Socket;
            public Vector3 SocketDirection;
            public float Started, Duration, Length, Seed;
        }

        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            Material material = Resources.Load<Material>("Effects/MuzzleFlare");
            mesh = new Mesh { name = "Muzzle ribbon and face" };
            // Coordinates index the ribbon and end face. Bounds include the shader expansion.
            mesh.vertices = new[] {
                new Vector3(0,-1,0), new Vector3(1,-1,0), new Vector3(1,1,0), new Vector3(0,1,0),
                new Vector3(-1,-1,1), new Vector3(1,-1,1), new Vector3(1,1,1), new Vector3(-1,1,1)
            };
            mesh.triangles = new[] { 0,1,2,0,2,3,4,5,6,4,6,7 };
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 6f);
            for (int i = 0; i < Capacity; i++)
            {
                var item = new GameObject("Muzzle flare");
                item.transform.SetParent(transform, false);
                item.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = item.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                slots[i].Renderer = renderer;
            }
        }

        public void Show(Vector3 point, Vector3 direction, float length, Transform socket)
        {
            if (direction.sqrMagnitude < .000001f) return;
            ref Flash flash = ref slots[next];
            next = (next + 1) % Capacity;
            // Local variation leaves gameplay random state untouched.
            variation = unchecked(1664525u * variation + 1013904223u);
            flash.Seed = (variation >> 8) * (1f / 16777216f);
            flash.Length = length * Mathf.Lerp(.85f, 1.14f, flash.Seed);
            flash.Started = Time.time;
            flash.Duration = length > 1f ? .104f : .071f;
            flash.Socket = socket;
            if (socket != null)
            {
                point = socket.position;
                flash.SocketDirection = socket.InverseTransformDirection(direction);
            }
            flash.Renderer.transform.SetPositionAndRotation(point, Quaternion.LookRotation(direction));
            Paint(ref flash, 0f);
            flash.Renderer.enabled = true;
        }

        private void Paint(ref Flash flash, float age)
        {
            properties.SetVector(PulseId, new Vector4(flash.Length, flash.Seed, age, 0));
            flash.Renderer.SetPropertyBlock(properties);
        }

        private void LateUpdate()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                ref Flash flash = ref slots[i];
                if (!flash.Renderer.enabled) continue;
                float age = (Time.time - flash.Started) / flash.Duration;
                if (age >= 1f || (flash.Socket != null && !flash.Socket.gameObject.activeInHierarchy))
                {
                    flash.Renderer.enabled = false;
                    flash.Socket = null;
                    continue;
                }
                if (flash.Socket != null)
                    flash.Renderer.transform.SetPositionAndRotation(flash.Socket.position,
                        Quaternion.LookRotation(flash.Socket.TransformDirection(flash.SocketDirection)));
                Paint(ref flash, age);
            }
        }

        private void OnDestroy() { if (mesh != null) Destroy(mesh); }
    }
}
