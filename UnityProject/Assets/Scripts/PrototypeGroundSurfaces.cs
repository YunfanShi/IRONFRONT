using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    internal enum GroundFinish { Soil, Pavement, Ballast, Timber, Metal, Masonry, Board, Plate, Glass, LooseMetal, Soft }

    // The map batches its roads, aprons and tracks into render meshes above the terrain collider.
    // Index just their upper faces, using the same diagonal as the rendered quad.
    internal sealed class PrototypeGroundSurfaces
    {
        internal readonly Dictionary<Vector2, List<FacadeBox>> Facades = new Dictionary<Vector2, List<FacadeBox>>();
        internal readonly Dictionary<Collider, GroundFinish> Fittings = new Dictionary<Collider, GroundFinish>();

        internal readonly struct FacadeBox
        {
            private readonly Vector3 center;
            private readonly Quaternion rotation;
            private readonly Bounds bounds;
            public readonly GroundFinish Finish;

            public FacadeBox(Vector3 center, Vector3 size, Quaternion rotation, GroundFinish finish)
            {
                this.center = center;
                this.rotation = rotation;
                bounds = new Bounds(Vector3.zero, size);
                Finish = finish;
            }

            public bool Cast(Ray ray, out float distance, out Vector3 normal)
            {
                Quaternion inv = Quaternion.Inverse(rotation);
                var local = new Ray(inv * (ray.origin-center), inv * ray.direction);
                normal = Vector3.zero;
                if (!bounds.IntersectRay(local, out distance) || distance < 0f) return false;
                Vector3 hit = local.GetPoint(distance);
                Vector3 gap = bounds.extents - new Vector3(Mathf.Abs(hit.x), Mathf.Abs(hit.y), Mathf.Abs(hit.z));
                Vector3 axis = gap.x <= gap.y && gap.x <= gap.z ? Vector3.right * Mathf.Sign(hit.x) :
                    gap.y <= gap.z ? Vector3.up * Mathf.Sign(hit.y) : Vector3.forward * Mathf.Sign(hit.z);
                normal = rotation * axis;
                return Vector3.Dot(normal, ray.direction) < 0f;
            }
        }

        private readonly struct Face
        {
            public readonly Vector3 A, B, C, Normal;
            public readonly GroundFinish Finish;

            public Face(Vector3 a, Vector3 b, Vector3 c, GroundFinish finish)
            {
                A = a; B = b; C = c; Finish = finish;
                Normal = Vector3.Cross(b - a, c - a).normalized;
                if (Normal.y < 0) Normal = -Normal;
            }

            public bool Contains(float x, float z)
            {
                float Side(Vector3 a, Vector3 b) => (b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x);
                float ab = Side(A, B), bc = Side(B, C), ca = Side(C, A);
                return (ab >= -.0001f && bc >= -.0001f && ca >= -.0001f) ||
                    (ab <= .0001f && bc <= .0001f && ca <= .0001f);
            }
        }

        private readonly Dictionary<Vector2Int,List<Face>> cells = new Dictionary<Vector2Int,List<Face>>();
        private static int Cell(float coordinate) => Mathf.FloorToInt(coordinate / 12f);

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, GroundFinish finish)
        {
            Add(new Face(a,b,c,finish));
            Add(new Face(a,c,d,finish));
        }

        private void Add(Face face)
        {
            Vector3 min = Vector3.Min(face.A, Vector3.Min(face.B, face.C));
            Vector3 max = Vector3.Max(face.A, Vector3.Max(face.B, face.C));
            for (int x = Cell(min.x); x <= Cell(max.x); x++)
                for (int z = Cell(min.z); z <= Cell(max.z); z++)
                {
                    var key = new Vector2Int(x,z);
                    if (!cells.TryGetValue(key, out var faces)) cells.Add(key, faces = new List<Face>());
                    faces.Add(face);
                }
        }

        public GroundFinish Sample(ref Vector3 point, ref Vector3 normal)
        {
            var finish = GroundFinish.Soil;
            if (!cells.TryGetValue(new Vector2Int(Cell(point.x),Cell(point.z)), out var faces)) return finish;
            foreach (var face in faces)
            {
                if (!face.Contains(point.x,point.z)) continue;
                Vector3 n = face.Normal;
                float y = face.A.y - (n.x * (point.x - face.A.x) + n.z * (point.z - face.A.z)) / n.y;
                if (y < point.y) continue;
                point.y = y;
                normal = n;
                finish = face.Finish;
            }
            return finish;
        }
    }
}
