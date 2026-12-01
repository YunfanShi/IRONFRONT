using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeWorldVisual
    {
        // A continuous apron starts at the playable terrain edge, then rises into two ridgelines.
        private void BuildValleyRim()
        {
            const int samples = 160;
            float[] offsets = { 0, 25, 68, 111, 160, 222, 281, 350 };
            float[] heights = { 0, 3, 15, 33, 15, 45, 68, 27 };
            var rings = new Vector3[offsets.Length, samples];
            for (int ring = 0; ring < offsets.Length; ring++)
                for (int i = 0; i < samples; i++)
                {
                    float a = 2f * Mathf.PI * i / samples;
                    Vector2 ray = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Vector2 edge = ray * (PrototypeLayout.HalfMap / Mathf.Max(Mathf.Abs(ray.x), Mathf.Abs(ray.y)));
                    float ripple = Mathf.PerlinNoise(edge.x * .008f + 33f, edge.y * .008f + ring * .47f);
                    Vector2 p = edge + ray * (offsets[ring] * (.9f + ripple * .2f));
                    float crest = .36f + 1.6f * ripple + .28f * Mathf.Sin(a * 5f + ring * .31f);
                    rings[ring, i] = new Vector3(p.x, Floor(edge.x, edge.y) + heights[ring] * crest - .10f, p.y);
                }
            // Thin belts of silhouette trees give the distant slopes a readable scale.
            var forest = new System.Random(884);
            for (int i = 0; i < samples; i++)
                for (int stand = 0; stand < 5; stand++)
                {
                    int ring = 1 + forest.Next(3), next = (i + 1) % samples;
                    float t = (float)forest.NextDouble();
                    Vector3 root = Vector3.Lerp(rings[ring, i], rings[ring, next], t);
                    float height = 5f + (float)forest.NextDouble() * 6f;
                    Vector3 right = Vector3.Cross(root.normalized, Vector3.up).normalized;
                    MeshBatch trees = Batch(ridgeline);
                    for (int tier = 0; tier < 3; tier++)
                    {
                        Vector3 basePoint = root + Vector3.up * (tier * height * .21f);
                        Vector3 span = right * height * (.24f - tier * .055f);
                        Vector3 peak = basePoint + Vector3.up * height * (.65f - tier * .035f);
                        trees.Triangle(basePoint - span, peak, basePoint + span);
                        trees.Triangle(basePoint + span, peak, basePoint - span);
                    }
                }
            for (int ring = 0; ring < offsets.Length - 1; ring++)
                for (int i = 0; i < samples; i++)
                {
                    int next = (i + 1) % samples;
                    MeshBatch face = Batch(ring < 2 ? heath : ridgeline);
                    Vector3 a = rings[ring, i], b = rings[ring + 1, i];
                    Vector3 c = rings[ring + 1, next], d = rings[ring, next];
                    face.Triangle(a, d, c); face.Triangle(a, c, b);
                }
        }

        // Jagged skirts break up the repeating conical silhouette at the horizon.
        private void Fir(float x, float y, float z, float scale, System.Random random)
        {
            const int sides = 14;
            float turn = (float)random.NextDouble() * 6.28f;
            for (int layer = 0; layer < 5; layer++)
            {
                var batch = Batch(layer > 2 ? needlesLight : needles);
                Vector3 center = new Vector3(x, y + (2.7f + layer * 1.9f) * scale, z);
                float radius = (3.8f - layer * .57f) * scale;
                Vector3 tip = center + Vector3.up * ((5.4f - layer * .37f) * scale);
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = turn + i * 2f * Mathf.PI / sides;
                    float r = radius * (i % 2 == 0 ? 1f : .7f) * (.9f + .2f * (float)random.NextDouble());
                    ring[i] = center + new Vector3(Mathf.Cos(a) * r,
                        (i % 2 == 0 ? -.48f : .33f) * scale, Mathf.Sin(a) * r);
                }
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = ring[i], b = ring[(i + 1) % sides];
                    batch.Triangle(a, tip, b);
                    batch.Triangle(a, b, center);
                }
                turn += .47f;
            }
        }

        private void PlantVerges(System.Random random)
        {
            for (int i = 0; i < 1900; i++)
            {
                float x = ((float)random.NextDouble() - .5f) * (PrototypeLayout.MapSize - 12);
                float z = ((float)random.NextDouble() - .5f) * (PrototypeLayout.MapSize - 12);
                Vector2 p = new Vector2(x, z);
                if (NearRoad(p) || PrototypeLayout.Collides(p, 2f) ||
                    Mathf.Abs(z - 47f) < 7 || Mathf.Abs(z - 132f) < 7) continue;
                for (int tuft = 0; tuft < 4; tuft++)
                {
                    float px = x + (float)random.NextDouble() * 2f;
                    float pz = z + (float)random.NextDouble() * 2f;
                    Vector3 foot = new Vector3(px, Floor(px, pz), pz);
                    Vector3 tip = foot + new Vector3(.13f, .36f + .32f * (float)random.NextDouble(), .1f);
                    Vector3 span = new Vector3(.075f, 0, .03f);
                    Batch(verge).Triangle(foot - span, tip, foot + span);
                    Batch(verge).Triangle(foot + span, tip, foot - span);
                }
            }
        }
    }
}
