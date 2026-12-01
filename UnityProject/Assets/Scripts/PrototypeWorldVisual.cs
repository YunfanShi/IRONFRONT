using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ironfront.UnityPrototype
{
    // Decorative geometry follows the browser map. PrototypeLayout remains the
    // single source of collision, line-of-sight and navigation footprints.
    public sealed partial class PrototypeWorldVisual : MonoBehaviour
    {
        private sealed class MeshBatch
        {
            public Action<Vector3,Vector3,Quaternion> RecordBox;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();

            // World-space metres keep brick courses and sheet seams aligned across adjoining faces.
            private static Vector2 FaceUV(Vector3 p, Vector3 normal)
            {
                if (Mathf.Abs(normal.y) >= Mathf.Max(Mathf.Abs(normal.x), Mathf.Abs(normal.z)))
                    return new Vector2(p.x, p.z);
                return Mathf.Abs(normal.z) >= Mathf.Abs(normal.x)
                    ? new Vector2(p.x, p.y) : new Vector2(p.z, p.y);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                UV.Add(FaceUV(a, normal)); UV.Add(FaceUV(b, normal)); UV.Add(FaceUV(c, normal));
                int start = Vertices.Count;
                Vertices.Add(a); Vertices.Add(b); Vertices.Add(c);
                Triangles.Add(start); Triangles.Add(start + 1); Triangles.Add(start + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                UV.Add(FaceUV(a, normal)); UV.Add(FaceUV(b, normal)); UV.Add(FaceUV(c, normal));
                int start = Vertices.Count;
                Vertices.Add(a); Vertices.Add(b); Vertices.Add(c); Vertices.Add(d); UV.Add(FaceUV(d, normal));
                Triangles.Add(start); Triangles.Add(start + 1); Triangles.Add(start + 2);
                Triangles.Add(start); Triangles.Add(start + 2); Triangles.Add(start + 3);
            }

            public void Box(Vector3 center, Vector3 size, float angle = 0f) =>
                Box(center, size, Quaternion.Euler(0f, angle, 0f));

            public void Box(Vector3 center, Vector3 size, Quaternion turn)
            {
                RecordBox?.Invoke(center,size,turn);
                Vector3 half = size * .5f;
                Vector3 Point(float x, float y, float z) =>
                    center + turn * new Vector3(x * half.x, y * half.y, z * half.z);
                Vector3 a = Point(-1f, -1f, -1f), b = Point(1f, -1f, -1f);
                Vector3 c = Point(1f, -1f, 1f), d = Point(-1f, -1f, 1f);
                Vector3 e = Point(-1f, 1f, -1f), f = Point(1f, 1f, -1f);
                Vector3 g = Point(1f, 1f, 1f), h = Point(-1f, 1f, 1f);
                Quad(a, b, c, d); Quad(e, h, g, f);
                Quad(b, a, e, f); Quad(d, c, g, h);
                Quad(a, d, h, e); Quad(c, b, f, g);
            }


        }

        // Visual footing must include the rendered road/pad surfaces. Gameplay
        // collision/navigation remain owned by PrototypeLayout.
        public static float InfantrySurfaceAt(float x,float z)
        {
            float terrain=PrototypeLayout.HeightAt(x,z), surface=terrain;
            for(int team=0;team<2;team++)
            {
                Vector2 origin=team==0?PrototypeLayout.BlueBase:PrototypeLayout.RedBase;
                if(Mathf.Abs(x-origin.x)<=20f && Mathf.Abs(z-(origin.y-21f))<=8f)
                    surface=Mathf.Max(surface,PrototypeLayout.HeightAt(origin.x,origin.y)+.37f);
            }
            Vector2 point=new Vector2(x,z);
            foreach(var line in PrototypeLayout.Roads)
            for(int i=1;i<line.Length;i++)
            {
                Vector2 direction=line[i]-line[i-1];
                float t=Mathf.Clamp01(Vector2.Dot(point-line[i-1],direction)/direction.sqrMagnitude);
                float distance=Vector2.Distance(point,line[i-1]+direction*t);
                if(distance<=7f)surface=Mathf.Max(surface,terrain+(distance<=5.5f?.12f:.09f));
            }
            return surface;
        }

        private readonly Dictionary<Material, MeshBatch> batches =
            new Dictionary<Material, MeshBatch>();
        private Material brick, ochre, enamel, ridgeline, heath, verge;
        private Material concrete, plaster, olive, roof, roofLight, trim;
        private Material glass, metal, paleMetal, timber, ballast, road, dirt;
        private Material trunk, needles, needlesLight, stone, lamp, bluePad, redPad;

        private List<PrototypeGroundSurfaces.FacadeBox> facade;
        private GroundFinish Finish(Material mat) =>
            mat == timber || mat == trunk ? GroundFinish.Board : mat == glass ? GroundFinish.Glass :
            mat == concrete || mat == brick || mat == stone || mat == plaster ? GroundFinish.Masonry : GroundFinish.Plate;

        private PrototypeGroundSurfaces groundSurfaces;
        public void Initialize() => Initialize(null);

        internal void Initialize(PrototypeGroundSurfaces surfaces)
        {
            groundSurfaces = surfaces;
            concrete = MakeMaterial(new Color(.59f, .58f, .52f), "Aggregate", .28f);
            plaster = MakeMaterial(new Color(.80f, .72f, .58f), "Aggregate", .33f);
            olive = MakeMaterial(new Color(.48f, .51f, .40f), "SheetMetal", .42f);
            roof = MakeMaterial(new Color(.31f, .38f, .38f), "SheetMetal", .35f, .33f, .21f);
            roofLight = MakeMaterial(new Color(.53f, .56f, .53f), "SheetMetal", .35f, .31f, .16f);
            trim = MakeMaterial(new Color(.29f, .31f, .29f));
            glass = MakeMaterial(new Color(.19f, .34f, .36f), null, 1f, .78f, .42f);
            metal = MakeMaterial(new Color(.29f, .36f, .38f));
            paleMetal = MakeMaterial(new Color(.56f, .55f, .49f));
            timber = MakeMaterial(new Color(.52f, .43f, .30f));
            ballast = MakeMaterial(new Color(.43f, .42f, .38f), "Aggregate", .52f);
            road = MakeMaterial(new Color(.36f, .36f, .33f), "Aggregate", .66f);
            dirt = MakeMaterial(new Color(.55f, .50f, .41f), "Aggregate", .45f);
            trunk = MakeMaterial(new Color(.31f, .27f, .20f));
            needles = MakeMaterial(new Color(.20f, .36f, .28f));
            needlesLight = MakeMaterial(new Color(.27f, .42f, .32f));
            stone = MakeMaterial(new Color(.42f, .43f, .39f));
            lamp = MakeMaterial(new Color(.89f, .72f, .48f));
            bluePad = MakeMaterial(new Color(.22f, .43f, .51f));
            redPad = MakeMaterial(new Color(.50f, .32f, .28f));

            brick = MakeMaterial(Color.white, "KilnBrick", .44f);
            ochre = MakeMaterial(new Color(.81f, .49f, .23f), "SheetMetal", .45f);
            enamel = MakeMaterial(Color.white, "EnamelSigns", 1f);
            ridgeline = MakeMaterial(new Color(.43f, .48f, .47f), "Aggregate", .045f);
            heath = MakeMaterial(new Color(.43f, .45f, .33f), "Aggregate", .13f);
            verge = MakeMaterial(new Color(.42f, .42f, .26f));
            BuildValleyRim();
            BuildRoads();
            BuildRailway();
            BuildBuildings();
            foreach (Vector2 station in PrototypeLayout.Platforms) Platform(station);
            BuildLandmarks();
            BuildFoliage();
            Flush();
        }

        private static Material MakeMaterial(Color color, string texture = null, float tilesPerMetre = 1f, float smoothness = .18f, float metallic = 0f)
        {
            Material template = Resources.Load<Material>("Materials/PrototypeLit");
            Shader shader = template == null ?
                Shader.Find("Universal Render Pipeline/Lit") : null;
            if (template == null && shader == null) shader = Shader.Find("Standard");
            if (template == null && shader == null)
                throw new InvalidOperationException("Map material shader is unavailable.");
            var material = template == null ? new Material(shader) : new Material(template);
            material.name = "Map " + ColorUtility.ToHtmlStringRGB(color);
            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (texture != null)
            {
                material.SetTexture("_BaseMap", Resources.Load<Texture2D>("GreyRidge/" + texture));
                material.SetTextureScale("_BaseMap", Vector2.one * tilesPerMetre);
            }
            return material;
        }

        private MeshBatch Batch(Material material)
        {
            if (!batches.TryGetValue(material, out MeshBatch batch))
            {
                batch = new MeshBatch();
                if (groundSurfaces != null)
                {
                    GroundFinish finish = Finish(material);
                    batch.RecordBox = (center,size,turn) => facade?.Add(
                        new PrototypeGroundSurfaces.FacadeBox(center,size,turn,finish));
                }
                batches.Add(material, batch);
            }
            return batch;
        }

        private void Box(Material material, float x, float y, float z,
            float width, float height, float depth, float yaw = 0f)
        {
            Batch(material).Box(new Vector3(x, y, z), new Vector3(width, height, depth), yaw);
            if (material == bluePad || material == redPad)
                RegisterGroundTop(new Vector3(x,y + height / 2f,z), Quaternion.Euler(0,yaw,0), width, depth, GroundFinish.Pavement);
        }

        private void RegisterGroundTop(Vector3 center, Quaternion rotation, float width, float depth, GroundFinish finish)
        {
            Vector3 x = rotation * Vector3.right * (width / 2f);
            Vector3 z = rotation * Vector3.forward * (depth / 2f);
            groundSurfaces?.AddQuad(center-x-z, center-x+z, center+x+z, center+x-z, finish);
        }

        private static float Floor(float x, float z) => PrototypeLayout.HeightAt(x, z);

        private void Ribbon(Vector2 from, Vector2 to, float width,
            float lift, Material material)
        {
            Vector2 direction = to - from;
            float length = direction.magnitude;
            if (length < .01f) return;
            Vector2 side = new Vector2(-direction.y, direction.x) / length * (width / 2f);
            int steps = Mathf.CeilToInt(length / 4f);
            for (int i = 0; i < steps; i++)
            {
                Vector2 a = Vector2.Lerp(from, to, (float)i / steps);
                Vector2 b = Vector2.Lerp(from, to, (float)(i + 1) / steps);
                Vector2 al = a + side, ar = a - side;
                Vector2 bl = b + side, br = b - side;
                Vector3 Lift(Vector2 p) => new Vector3(p.x, Floor(p.x,p.y) + lift, p.y);
                Vector3 p0 = Lift(al), p1 = Lift(bl), p2 = Lift(br), p3 = Lift(ar);
                Batch(material).Quad(p0,p1,p2,p3);
                GroundFinish finish = material == dirt ? GroundFinish.Soil :
                    material == ballast ? GroundFinish.Ballast : GroundFinish.Pavement;
                groundSurfaces?.AddQuad(p0,p1,p2,p3,finish);
            }
        }

        private void BuildRoads()
        {
            foreach (Vector2[] line in PrototypeLayout.Roads)
                for (int i = 0; i < line.Length - 1; i++)
                {
                    Ribbon(line[i], line[i + 1], 14f, .09f, dirt);
                    Ribbon(line[i], line[i + 1], 11f, .12f, road);
                }
            // The main road and its branches use the same coordinates as main.
            Vector2 blue = PrototypeLayout.BlueBase;
            Vector2 red = PrototypeLayout.RedBase;
            Box(bluePad, blue.x, Floor(blue.x, blue.y) + .19f,
                blue.y - 21f, 40f, .36f, 16f);
            Box(redPad, red.x, Floor(red.x, red.y) + .19f,
                red.y - 21f, 40f, .36f, 16f);
        }

        private void BuildRailway()
        {
            foreach (float z in new[] { 47f, 132f })
            {
                Ribbon(new Vector2(PrototypeLayout.TrackStart, z), new Vector2(PrototypeLayout.TrackEnd, z),
                    10.4f, .13f, ballast);
                foreach (float side in new[] { -2.6f, 2.6f })
                {
                    float railZ = z + side;
                    for (float x = PrototypeLayout.TrackStart; x < PrototypeLayout.TrackEnd; x += 5f)
                    {
                        float end = Mathf.Min(x + 5f, PrototypeLayout.TrackEnd);
                        Vector3 a = new Vector3(x, Floor(x, railZ) + .48f, railZ);
                        Vector3 b = new Vector3(end, Floor(end, railZ) + .48f, railZ);
                        Vector3 center = (a + b) / 2;
                        Quaternion incline = Quaternion.FromToRotation(Vector3.right, b - a);
                        Batch(metal).Box(center, new Vector3((b - a).magnitude, .24f, .14f), incline);
                        Batch(paleMetal).Box(center + Vector3.up * .14f,
                            new Vector3((b - a).magnitude, .09f, .29f), incline);
                        RegisterGroundTop(center + Vector3.up * .14f + incline * (Vector3.up * .045f),
                            incline, (b-a).magnitude, .29f, GroundFinish.Metal);
                    }
                }
                for (float x = PrototypeLayout.TrackStart; x < PrototypeLayout.TrackEnd; x += 2.55f)
                {
                    float y = Floor(x,z) + .25f;
                    Box(timber, x, y, z, .46f, .22f, 7.4f);
                    RegisterGroundTop(new Vector3(x,y+.11f,z), Quaternion.identity, .46f, 7.4f, GroundFinish.Timber);
                }
            }
        }

        private void BuildBuildings()
        {
            foreach (PrototypeLayout.Block block in PrototypeLayout.Blocks)
            {
                float x = block.Position.x, z = block.Position.y;
                float y = Floor(x, z), w = block.Width, d = block.Depth;
                float h = block.Height;
                if (block.Kind == "transfer" || block.Kind == "factory" || block.Kind == "waterworks")
                    PavedApron(x, z, w + 17f, d + 13f);
                if (groundSurfaces != null)
                    groundSurfaces.Facades[block.Position] = facade = new List<PrototypeGroundSurfaces.FacadeBox>();
                switch (block.Kind)
                {
                    case "yardLight":
                        Box(concrete, x, y + .5f, z, .76f, 1f, .76f);
                        Box(metal, x, y + h / 2, z, .24f, h, .24f);
                        Box(ochre, x, y + 1.62f, z, .28f, 1.2f, .28f);
                        Box(metal, x, y + h, z, 4.5f, .19f, .22f);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Box(roof, x + side * 1.9f, y + h - .10f, z, .88f, .35f, .76f);
                            Box(lamp, x + side * 1.9f, y + h - .30f, z, .73f, .08f, .62f);
                        }
                        break;
                    case "platformPost":
                        Box(metal, x, y + h / 2, z, w, h, d);
                        Box(ochre, x, y + .81f, z, w + .05f, 1.3f, d + .05f);
                        break;
                    case "transfer": TransferHall(x, y, z, w, h, d); break;
                    case "signal": SignalBox(x, y, z, w, h, d); break;
                    case "waterworks": WaterWorks(x, y, z, w, h, d); break;
                    case "house": House(x, y, z, w, h, d); break;
                    case "factory": Factory(x, y, z, w, h, d); break;
                    case "barracks": Barracks(x, y, z, w, h, d); break;
                    case "container": Container(x, y, z, w, h, d); break;
                    case "railcar": Railcar(x, y, z, w, h, d); break;
                    case "crate": Crate(x, y, z, w, h, d); break;
                    case "wall":
                        Box(concrete, x, y + h / 2f, z, w, h, d);
                        Box(paleMetal, x, y + h + .13f, z,
                            w + .18f, .26f, d + .18f);
                        break;
                    case "shedpost":
                        Box(metal, x, y + h / 2f, z, w, h, d);
                        Box(trim, x, y + .30f, z, w + .3f, .6f, d + .3f);
                        break;
                }
                facade = null;
            }
            foreach (Vector2 center in new[] { new Vector2(-7f,-16f),
                         new Vector2(-40f,146f), new Vector2(116f,-160f) })
            {
                float width = center.x == 116f ? 32f : 29f;
                float depth = center.x == -7f ? 24f : center.x == -40f ? 23f : 32f;
                float height = center.x == -7f ? 7.6f : center.x == -40f ? 7.3f : 7f;
                float y = Floor(center.x, center.y);
                Box(roof, center.x, y + height + .4f, center.y,
                    width + 1f, .8f, depth + 1f);
                Box(concrete, center.x, y + .10f, center.y,
                    width - .8f, .2f, depth - .8f);
            }
            foreach (Vector2 center in new[] { new Vector2(-29f,189f),
                         new Vector2(96f,-201f) })
                Box(roofLight, center.x, Floor(center.x, center.y) + 7.55f,
                    center.y, 31f, 1.1f, 24f);
        }

        private void Door(float x, float y, float front)
        {
            Box(metal, x, y + 1.55f, front + .14f, 2.2f, 3.1f, .22f);
            Box(paleMetal, x, y + 3.15f, front + .23f, 2.7f, .18f, .30f);
            Box(lamp, x + .71f, y + 1.45f, front + .29f, .10f, .12f, .08f);
        }

        private void Windows(float x, float y, float z, float w,
            float h, float d, int count)
        {
            float centerY = y + Mathf.Min(5f, h - 2f);
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < count; i++)
                {
                    float wx = x + (i - (count - 1) * .5f) * w / (count + .3f);
                    float wz = z + side * (d / 2f + .08f);
                    Box(glass, wx, centerY, wz, 2.65f, 1.9f, .14f);
                    Box(paleMetal, wx, centerY - 1.06f, wz + side * .10f,
                        2.96f, .17f, .24f);
                    Box(trim, wx, centerY, wz + side * .13f,
                        .11f, 1.9f, .07f);
                }
        }

        private void House(float x, float y, float z, float w, float h, float d)
        {
            Box(plaster, x, y + h / 2f, z, w, h, d);
            Plinth(x, y, z, w, d);
            for (int end = -1; end <= 1; end += 2)
            {
                float sideX = x + end * (w / 2f + .11f);
                Box(brick, sideX, y + 1.1f, z, .24f, 2.2f, d);
                for (int bay = -1; bay <= 1; bay++)
                {
                    float wz = z + bay * d * .3f;
                    Box(trim, sideX, y + 5.4f, wz, .23f, 2.8f, 3.1f);
                    Box(glass, sideX + end * .13f, y + 5.4f, wz, .15f, 2.52f, 2.76f);
                    Box(paleMetal, sideX + end * .22f, y + 5.4f, wz, .08f, 2.52f, .1f);
                }
                Box(trim, sideX, y + h - .08f, z, .36f, .33f, d + 1f);
            }
            float rise = 2.6f, slope = Mathf.Atan2(rise, w / 2f) * Mathf.Rad2Deg;
            float length = Mathf.Sqrt(w * w / 4f + rise * rise) + 1.1f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 center = new Vector3(x + side * w / 4f,
                    y + h + rise / 2f, z);
                Batch(roof).Box(center, new Vector3(length, .32f, d + 1.3f),
                    Quaternion.Euler(0f, 0f, -side * slope));
            }
            for (int end = -1; end <= 1; end += 2)
            {
                float facade = z + end * d / 2f;
                Batch(plaster).Triangle(
                    new Vector3(x - w / 2f, y + h, facade),
                    new Vector3(x, y + h + rise, facade),
                    new Vector3(x + w / 2f, y + h, facade));
                Batch(plaster).Triangle(
                    new Vector3(x + w / 2f, y + h, facade),
                    new Vector3(x, y + h + rise, facade),
                    new Vector3(x - w / 2f, y + h, facade));
            }
            Windows(x, y, z, w, h, d, 3);
            Door(x, y, z + d / 2f);
            Box(trim, x - w / 2f, y + h / 2f,
                z + d / 2f, .32f, h, .34f);
            Box(trim, x + w / 2f, y + h / 2f,
                z + d / 2f, .32f, h, .34f);
            Box(stone, x + w * .28f, y + h + rise * .65f,
                z - d * .22f, 1.45f, rise * 1.6f, 1.3f);
        }

        private void Factory(float x, float y, float z, float w, float h, float d)
        {
            Box(brick, x, y + h / 2f, z, w, h, d);
            Plinth(x, y, z, w, d);
            FactoryBays(x, y, z, w, h, d);
            Sign(x, y + h - 1.6f, z - d / 2f - .21f, Mathf.Min(11f, w * .53f), 3, -1);
            Box(roof, x, y + h + .30f, z, w + 1.5f, .6f, d + 1.5f);
            Windows(x, y, z, w, h, d, w > 35f ? 4 : 3);
            Door(x, y, z + d / 2f);
            for (int i = 0; i < 3; i++)
            {
                float vx = x - w * .29f + i * w * .29f;
                Box(metal, vx, y + h + 1.5f, z - d * .25f,
                    1.8f, 2.4f, 1.8f);
                Box(trim, vx, y + h + 2.8f, z - d * .25f,
                    2.1f, .25f, 2.1f);
            }
            for (int side = -1; side <= 1; side += 2)
                Box(trim, x, y + h + .65f, z + side * d / 2f,
                    w + 1.2f, .25f, .46f);
        }

        private void Barracks(float x, float y, float z, float w, float h, float d)
        {
            Box(olive, x, y + h / 2f, z, w, h, d);
            Plinth(x, y, z, w, d);
            for (int end = -1; end <= 1; end += 2)
                for (int i = 0; i < 5; i++)
                    Box(trim, x + end * (w / 2f + .09f), y + h * .61f + i * .32f,
                        z, .24f, .17f, d * .54f);
            Box(roofLight, x, y + h + .24f, z,
                w + 1.4f, .48f, d + 1.4f);
            Windows(x, y, z, w, h, d, w > 35f ? 4 : 3);
            Door(x, y, z + d / 2f);
            for (int i = -1; i <= 1; i++)
                Box(metal, x + i * w / 4f, y + h + .84f,
                    z, 2.4f, .72f, 2.0f);
        }

        private void Container(float x, float y, float z, float w, float h, float d)
        {
            Material shell = Mathf.FloorToInt(x) % 3 == 0 ? ochre : olive;
            Box(shell, x, y + h / 2f, z, w, h, d);
            Box(trim, x, y + h - .12f, z, w + .12f, .22f, d + .12f);
            for (int i = 0; i < 6; i++)
                for (int side = -1; side <= 1; side += 2)
                    Box(shell, x + (i - 2.5f) * w / 6f,
                        y + h / 2f, z + side * (d / 2f + .04f),
                        .12f, h - .3f, .09f);
            Box(trim, x + w / 2f + .05f, y + h / 2f,
                z, .12f, h - .2f, d - .2f);
        }

        private void Railcar(float x, float y, float z, float w, float h, float d)
        {
            float sill = y + 1.8f;
            Box(trim, x, sill, z, w, .44f, d - .24f);
            Box(roofLight, x, (sill + y + h) / 2, z, w, h - 1.8f, d);
            Box(roof, x, y + h + .16f, z, w + .44f, .32f, d + .40f);
            for (int side = -1; side <= 1; side += 2)
            {
                float front = z + side * (d / 2f + .09f);
                for (int i = -4; i <= 4; i++)
                    Box(paleMetal, x + i * w * .108f, sill + (h - 1.8f) / 2,
                        front, .12f, h - 1.8f, .13f);
                Box(olive, x, sill + (h - 1.8f) / 2, front + side * .11f, w * .29f, h - 2f, .16f);
                Box(ochre, x, y + h - .64f, front + side * .19f, w * .30f, .22f, .20f);
                for (int bogie = -1; bogie <= 1; bogie += 2)
                {
                    float truck = x + bogie * w * .30f;
                    Box(trim, truck, y + 1.25f, z + side * 2.60f, w * .24f, .72f, .65f);
                    for (int axle = -1; axle <= 1; axle += 2)
                    {
                        // Wheel faces are inset beneath the sill; their rims ride the rail heads.
                        Vector3 hub = new Vector3(truck + axle * 1.18f, y + 1.23f, z + side * 2.6f);
                        MeshBatch wheel = Batch(metal);
                        for (int sector = 0; sector < 14; sector++)
                        {
                            float a = sector * 2f * Mathf.PI / 14, b = (sector + 1) * 2f * Mathf.PI / 14;
                            Vector3 u = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * .66f;
                            Vector3 v = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0) * .66f;
                            Vector3 lip = Vector3.forward * .19f;
                            wheel.Quad(hub + u - lip, hub + v - lip, hub + v + lip, hub + u + lip);
                            wheel.Triangle(hub + lip, hub + u + lip, hub + v + lip);
                            wheel.Triangle(hub - lip, hub + v - lip, hub + u - lip);
                        }
                    }
                }
            }
        }

        private void Crate(float x, float y, float z, float w, float h, float d)
        {
            Box(timber, x, y + h / 2f, z, w, h, d);
            Box(trim, x, y + h * .72f, z + d / 2f + .07f,
                w + .06f, .17f, .16f);
            Box(trim, x, y + h * .28f, z - d / 2f - .07f,
                w + .06f, .17f, .16f);
            for (int side = -1; side <= 1; side += 2)
                Box(paleMetal, x + side * (w / 2f - .20f), y + h / 2f,
                    z + d / 2f + .08f, .16f, h - .16f, .12f);
        }

        private void BuildLandmarks()
        {
            float x = -185f, z = 244f, y = Floor(x, z);
            Box(metal, x, y + 34.5f, z, .90f, 69f, .90f);
            for (int h = 10; h < 70; h += 13)
            {
                Box(trim, x, y + h, z, 18f, .45f, .55f);
                Box(trim, x, y + h, z, .55f, .45f, 18f);
            }
            Box(lamp, x, y + 69.5f, z, 1.4f, 1f, 1.4f);
            foreach (Vector2 tower in new[] { new Vector2(-177f,246f),
                         new Vector2(289f,-235f), new Vector2(155f,253f) })
            {
                float baseY = Floor(tower.x, tower.y);
                Box(metal, tower.x, baseY + 20f, tower.y,
                    .68f, 40f, .68f);
                for (int h = 4; h < 40; h += 4)
                {
                    Box(h % 8 == 0 ? timber : trim,
                        tower.x, baseY + h, tower.y, 7f, .20f, .35f);
                    if (h % 8 == 0)
                        for (int side = -1; side <= 1; side += 2)
                            Box(metal, tower.x + side * 2.3f,
                                baseY + h - 2f, tower.y,
                                .18f, 4.2f, .18f);
                }
            }
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float lengthSquared = d.sqrMagnitude;
            float t = lengthSquared < .01f ? 0f :
                Mathf.Clamp01(Vector2.Dot(point - a, d) / lengthSquared);
            return Vector2.Distance(point, a + d * t);
        }

        internal static bool NearRoad(Vector2 position)
        {
            foreach (Vector2[] line in PrototypeLayout.Roads)
                for (int i = 0; i < line.Length - 1; i++)
                    if (DistanceToSegment(position, line[i], line[i + 1]) < 9f)
                        return true;
            return false;
        }

        private void BuildFoliage()
        {
            var random = new System.Random(22305);
            int planted = 0;
            for (int attempt = 0; attempt < 1200 && planted < 360; attempt++)
            {
                float x = ((float)random.NextDouble() - .5f) * (PrototypeLayout.MapSize - 18f);
                float z = ((float)random.NextDouble() - .5f) * (PrototypeLayout.MapSize - 18f);
                var position = new Vector2(x, z);
                if (PrototypeLayout.Collides(position, 5f) || NearRoad(position) ||
                    Mathf.Abs(z - 47f) < 12f || Mathf.Abs(z - 132f) < 12f ||
                    Vector2.Distance(position, PrototypeLayout.BlueBase) < 36f ||
                    Vector2.Distance(position, PrototypeLayout.RedBase) < 36f)
                    continue;
                bool nearObjective = false;
                foreach (PrototypeLayout.Objective objective in PrototypeLayout.Objectives)
                    if (Vector2.Distance(position, objective.Position) < 34f)
                        nearObjective = true;
                if (nearObjective) continue;
                float scale = .72f + (float)random.NextDouble() * .9f;
                float y = Floor(x, z);
                Box(trunk, x, y + 2.0f * scale, z,
                    .70f * scale, 4f * scale, .70f * scale);
                Fir(x, y, z, scale, random);
                planted++;
            }
            PlantVerges(random);
            for (int i = 0; i < 140; i++)
            {
                float x = -330f + (float)random.NextDouble() * 660f;
                float z = -330f + (float)random.NextDouble() * 660f;
                if (PrototypeLayout.Collides(new Vector2(x, z), 2f) ||
                    NearRoad(new Vector2(x, z))) continue;
                float s = .55f + (float)random.NextDouble() * 1.3f;
                Box(stone, x, Floor(x, z) + .22f * s, z,
                    1.5f * s, .45f * s, 1.1f * s,
                    (float)random.NextDouble() * 180f);
            }
        }

        private void Flush()
        {
            foreach (KeyValuePair<Material, MeshBatch> entry in batches)
            {
                if (entry.Value.Vertices.Count == 0) continue;
                var mesh = new Mesh { name = "IRONFRONT " + entry.Key.name };
                mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(entry.Value.Vertices);
                mesh.SetUVs(0, entry.Value.UV);
                mesh.SetTriangles(entry.Value.Triangles, 0);
                mesh.RecalculateNormals();
                var layer = new GameObject("Map detail " + entry.Key.name);
                layer.transform.SetParent(transform, false);
                layer.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = layer.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = entry.Key;
                renderer.shadowCastingMode = entry.Key == road ||
                    entry.Key == dirt || entry.Key == ballast ||
                    entry.Key == ridgeline || entry.Key == verge ?
                    ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            batches.Clear();
        }
    }
}
