using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeWorldVisual
    {
        private void Plinth(float x, float y, float z, float w, float d)
        {
            float bottom = y;
            foreach (int side in new[] { -1, 1 })
                foreach (int end in new[] { -1, 1 })
                    bottom = Mathf.Min(bottom, Floor(x + side * w / 2, z + end * d / 2));
            bottom -= .2f;
            Box(concrete, x, (bottom + y + .85f) / 2f, z, w + .24f, y + .85f - bottom, d + .24f);
        }

        private void Beam(Material material, Vector3 a, Vector3 b, float width, float depth)
        {
            Batch(material).Box((a + b) * .5f, new Vector3(width, (b - a).magnitude, depth),
                Quaternion.FromToRotation(Vector3.up, b - a));
        }

        private void Sign(float x, float y, float z, float width, int row, int side)
        {
            float halfHeight = width / 16f;
            Box(trim, x, y, z, width + .24f, halfHeight * 2f + .16f, .16f);
            Vector3 center = new Vector3(x, y, z + side * .092f);
            Vector3 right = Vector3.left * (side * width * .5f), up = Vector3.up * halfHeight;
            MeshBatch batch = Batch(enamel);
            int i = batch.UV.Count;
            batch.Quad(center - right - up, center - right + up, center + right + up, center + right - up);
            float top = 1f - row * .25f - .002f, bottom = top - .246f;
            batch.UV[i] = new Vector2(0, bottom); batch.UV[i + 1] = new Vector2(0, top);
            batch.UV[i + 2] = new Vector2(1, top); batch.UV[i + 3] = new Vector2(1, bottom);
        }

        private void FactoryBays(float x, float y, float z, float w, float h, float d)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float sz = z + side * (d / 2f + .12f);
                for (int bay = 0; bay <= 4; bay++)
                    Box(concrete, x + (bay / 4f - .5f) * (w - .65f), y + h / 2f,
                        sz, .62f, h, .54f);
                float sx = x + side * (w / 2f + .08f);
                Box(trim, sx, y + 3.05f, z, .22f, 6.1f, d * .62f + .4f);
                Box(roofLight, sx + side * .14f, y + 3f, z, .22f, 5.8f, d * .62f);
                for (int rib = 1; rib < 12; rib++)
                    Box(metal, sx + side * .28f, y + rib * .5f, z, .09f, .07f, d * .62f);
                Box(ochre, sx + side * .3f, y + 6.18f, z, .64f, .26f, d * .66f);
            }
        }

        // Three asymmetric northlights: a long sheet roof and a short glazed face per bay.
        private void TransferHall(float x, float y, float z, float w, float h, float d)
        {
            Box(brick, x, y + h / 2, z, w, h, d);
            Plinth(x, y, z, w, d);
            FactoryBays(x, y, z, w, h, d);
            for (int end = -1; end <= 1; end += 2)
            {
                float face = z + end * (d / 2 + .11f);
                for (int bayIndex = 0; bayIndex < 4; bayIndex++)
                {
                    float wx = x + (bayIndex - 1.5f) * (w - .65f) / 4;
                    float span = w * .196f;
                    Box(trim, wx, y + 5.1f, face, span + .36f, 3.55f, .3f);
                    Box(glass, wx, y + 5.1f, face + end * .18f, span, 3.19f, .11f);
                    for (int m = -1; m <= 1; m++)
                        Box(paleMetal, wx + m * span / 4, y + 5.1f, face + end * .28f, .11f, 3.24f, .12f);
                    Box(paleMetal, wx, y + 5.54f, face + end * .29f, span, .12f, .12f);
                    Box(concrete, wx, y + 3.33f, face + end * .22f, span + .62f, .22f, .50f);
                }
            }
            float eaves = y + h, bay = w / 3f, rise = 4.3f;
            for (int i = 0; i < 3; i++)
            {
                float left = x - w / 2 + i * bay, high = left + .18f * bay, right = left + bay;
                RoofPanel(glass, left, eaves, high, eaves + rise, z, d + .8f);
                RoofPanel(roof, high, eaves + rise, right, eaves, z, d + .8f);
                Box(paleMetal, high, eaves + rise + .12f, z, .42f, .25f, d + 1.1f);
                for (int frame = 0; frame <= 8; frame++)
                {
                    float wz = z + (frame / 8f - .5f) * d;
                    Beam(metal, new Vector3(left, eaves + .15f, wz),
                        new Vector3(high, eaves + rise + .16f, wz), .20f, .22f);
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    float end = z + side * d / 2;
                    Vector3 a = new Vector3(left, eaves, end), b = new Vector3(high, eaves + rise, end);
                    Vector3 c = new Vector3(right, eaves, end);
                    if (side < 0) Batch(brick).Triangle(a, b, c);
                    else Batch(brick).Triangle(c, b, a);
                }
            }
            for (int end = -1; end <= 1; end += 2)
                Sign(x, y + h - 1.55f, z + end * (d / 2f + .49f), w * .45f, 0, end);
        }

        private void RoofPanel(Material material, float x1, float y1, float x2, float y2, float z, float depth)
        {
            Vector2 edge = new Vector2(x2 - x1, y2 - y1);
            Vector3 center = new Vector3((x1 + x2) / 2, (y1 + y2) / 2, z);
            Vector3 size = new Vector3(edge.magnitude + .18f, .26f, depth);
            Quaternion rotation = Quaternion.Euler(0, 0, Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg);
            Batch(material).Box(center, size, rotation);
            var panel = new GameObject("Northlight roof");
            panel.transform.SetParent(transform, false);
            panel.transform.SetPositionAndRotation(center, rotation);
            var surface = panel.AddComponent<BoxCollider>();
            surface.size = size;
            if (groundSurfaces != null) groundSurfaces.Fittings[surface] = Finish(material);
        }

        private void SignalBox(float x, float y, float z, float w, float h, float d)
        {
            Box(brick, x, y + h / 2, z, w, h, d);
            Plinth(x, y, z, w, d);
            float cabin = y + h - 2.2f;
            Box(ochre, x, cabin - 1.7f, z, w + .44f, .72f, d + .44f);
            Box(glass, x, cabin, z, w + .32f, 2.8f, d + .32f);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int mullion = 0; mullion <= 7; mullion++)
                    Box(paleMetal, x + (mullion / 7f - .5f) * w, cabin,
                        z + side * (d / 2 + .21f), .18f, 2.82f, .16f);
                for (int mullion = 0; mullion <= 4; mullion++)
                    Box(paleMetal, x + side * (w / 2 + .21f), cabin,
                        z + (mullion / 4f - .5f) * d, .16f, 2.82f, .18f);
                Sign(x, y + h - 4.6f, z + side * (d / 2 + .13f), w * .64f, 1, side);
            }
            Door(x, y, z + d / 2);
            // Service entrance and louvres face the tracks beneath the glazed control room.
            float front = z - d / 2;
            Box(trim, x - w * .23f, y + 1.8f, front - .12f, 2.35f, 3.6f, .22f);
            Box(olive, x - w * .23f, y + 1.73f, front - .28f, 2.04f, 3.32f, .14f);
            Box(glass, x - w * .23f, y + 2.58f, front - .37f, 1.35f, .94f, .08f);
            Box(roofLight, x - w * .23f, y + 3.8f, front - .5f, 2.85f, .19f, 1.1f);
            Box(trim, x + w * .21f, y + 2.05f, front - .11f, 2.75f, 1.68f, .2f);
            for (int slat = 0; slat < 6; slat++)
                Box(paleMetal, x + w * .21f, y + 1.47f + slat * .22f, front - .25f, 2.48f, .10f, .12f);
            for (int end = -1; end <= 1; end += 2)
                Box(roofLight, x + end * (w / 2 - .36f), y + h * .48f, front - .20f, .22f, h * .96f, .23f);
            Box(roof, x, y + h - .22f, z, w + 1.5f, .48f, d + 1.6f);
            Box(paleMetal, x, y + h + .05f, z, w + 1.62f, .13f, d + 1.72f);
            float pole = x - w * .34f;
            Box(metal, pole, y + h + 2.3f, z, .18f, 4.6f, .18f);
            for (int bar = 0; bar < 3; bar++)
                Box(paleMetal, pole, y + h + 3.4f + bar * .5f, z, 2.4f - bar * .42f, .08f, .10f);
        }

        private void Drum(Material material, Vector3 center, float lowRadius, float highRadius, float height) =>
            Drum(Batch(material), center, lowRadius, highRadius, height);

        private static void Drum(MeshBatch faces, Vector3 center, float lowRadius, float highRadius, float height)
        {
            const int sides = 28;
            Vector3 bottom = center - Vector3.up * (height / 2), top = bottom + Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides, b = 2 * Mathf.PI * (i + 1) / sides;
                Vector3 u = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), v = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                faces.Quad(bottom + u * lowRadius, top + u * highRadius, top + v * highRadius, bottom + v * lowRadius);
                faces.Triangle(top, top + v * highRadius, top + u * highRadius);
                faces.Triangle(bottom, bottom + u * lowRadius, bottom + v * lowRadius);
            }
        }

        private void PavedApron(float x, float z, float width, float depth)
        {
            // Match the terrain grid closely enough to keep the concrete just above the earth.
            int strips = Mathf.CeilToInt(width / 4f);
            for (int i = 0; i < strips; i++)
            {
                float lane = x + ((i + .5f) / strips - .5f) * width;
                Ribbon(new Vector2(lane, z - depth / 2), new Vector2(lane, z + depth / 2),
                    width / strips, .058f, concrete);
            }
        }

        private void Platform(Vector2 station)
        {
            float x = station.x, z = station.y, y = Floor(x, z);
            PavedApron(x, z, 36, 10);
            // The canopy follows the elevation of its three supports along the track.
            for (int bay = -1; bay <= 1; bay++)
            {
                float bx = x + bay * 12, by = Floor(bx, z);
                for (int end = -1; end <= 1; end += 2)
                    Beam(metal, new Vector3(bx, by + 3.35f, z),
                        new Vector3(bx, by + 5.1f, z + end * 3.9f), .22f, .24f);
                Box(lamp, bx, by + 4.82f, z + 1.9f, 2.1f, .15f, .27f);
            }
            float pitch = Mathf.Atan2(Floor(x + 12, z) - Floor(x - 12, z), 24f) * Mathf.Rad2Deg;
            Quaternion tilt = Quaternion.Euler(0, 0, pitch);
            for (int end = -1; end <= 1; end += 2)
            {
                Quaternion wing = tilt * Quaternion.Euler(-end * 5f, 0, 0);
                Vector3 center = new Vector3(x, y + 5.13f, z + end * 2.18f);
                Vector3 size = new Vector3(32.5f, .27f, 4.55f);
                Batch(roofLight).Box(center, size, wing);
                Batch(ochre).Box(new Vector3(x, y + 5.28f, z + end * 4.43f),
                    new Vector3(32.55f, .35f, .17f), tilt);
                var roofWing = new GameObject("Platform canopy");
                roofWing.transform.SetParent(transform, false);
                roofWing.transform.SetPositionAndRotation(center, wing);
                var surface = roofWing.AddComponent<BoxCollider>();
                surface.size = size;
                if (groundSurfaces != null) groundSurfaces.Fittings[surface] = GroundFinish.Plate;
            }
            for (int i = -7; i <= 7; i++)
            {
                float bx = x + i * 2.1f;
                Box(ochre, bx, Floor(bx, z - 3.8f) + .12f, z - 3.8f, 1.6f, .04f, .22f);
            }
        }

        private void WaterWorks(float x, float y, float z, float w, float h, float d)
        {
            Box(brick, x, y + h / 2, z, w, h, d);
            Plinth(x, y, z, w, d);
            Windows(x, y, z, w, h, d, 4);
            Box(roof, x, y + h, z, w + .5f, .38f, d + .5f);
            Vector3 foot = new Vector3(x + w * .15f, y + h, z);
            Vector3 gallery = foot + Vector3.up * 11;
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f, b = (i + 1) * Mathf.PI / 3f;
                Vector3 u = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 v = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                Beam(metal, foot + u * 5.3f, gallery + u * 4.3f, .48f, .48f);
                Beam(paleMetal, foot + u * 5.3f, gallery + v * 4.3f, .2f, .2f);
                Beam(paleMetal, foot + v * 5.3f, gallery + u * 4.3f, .2f, .2f);
            }
            Drum(metal, gallery + Vector3.up, 3.5f, 5.7f, 2f);
            Drum(roofLight, gallery + Vector3.up * 5.1f, 5.7f, 5.7f, 6.2f);
            for (int band = 0; band < 4; band++)
                Drum(band == 2 ? ochre : paleMetal, gallery + Vector3.up * (2.1f + band * 2f),
                    5.8f, 5.8f, band == 2 ? .94f : .18f);
            Drum(roof, gallery + Vector3.up * 9.1f, 6f, .45f, 1.8f);
            // A convex hull follows the reservoir, leaving the space between its legs open.
            var hull = new MeshBatch();
            var mesh = new Mesh { name = "Elevated reservoir hull" };
            Drum(hull, gallery + Vector3.up, 3.5f, 5.7f, 2f);
            Drum(hull, gallery + Vector3.up * 5.1f, 5.7f, 5.7f, 6.2f);
            Drum(hull, gallery + Vector3.up * 9.1f, 6f, .45f, 1.8f);
            mesh.SetVertices(hull.Vertices); mesh.SetTriangles(hull.Triangles, 0);
            var tank = new GameObject("Water tower tank"); tank.transform.SetParent(transform, false);
            var collider = tank.AddComponent<MeshCollider>(); collider.sharedMesh = mesh; collider.convex = true;
            if (groundSurfaces != null) groundSurfaces.Fittings[collider] = GroundFinish.Plate;
            for (int end = -1; end <= 1; end += 2)
                Sign(x - w * .18f, y + h - 1.4f, z + end * (d / 2 + .18f), 10, 2, end);
        }
    }
}
