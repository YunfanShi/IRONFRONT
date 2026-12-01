using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Ironfront.UnityPrototype.Editor
{
    // Staging comes from art/weapons/if27/accessories/prepare.py.
    public static class IF27AttachmentImporter
    {
        const string Art = "Assets/Art/Weapons/IF27/Accessories";
        const string ResourcesDir = "Assets/Resources/Weapons/Accessories";
        [Serializable] class Surface
        {
            public string name, normal, baseMap, orm;
            public float[] color;
            public float metallic, roughness, bump;
        }
        [Serializable] class Manifest { public Surface[] materials; }

        public static void Import()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-attachmentSource");
            if (index < 0) throw new ArgumentException("-attachmentSource is required");
            string stage = args[index + 1];
            Directory.CreateDirectory(Art);
            Directory.CreateDirectory(ResourcesDir);
            foreach (string image in Directory.GetFiles(stage, "*.png"))
                File.Copy(image, Path.Combine(Art, Path.GetFileName(image)), true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string key in new[] {"Prism", "L1", "S2", "Q25", "M40"})
            {
                var spec = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(stage, key + ".json")));
                using var r = new BinaryReader(File.OpenRead(Path.Combine(stage, key + ".bin")));
                int count = r.ReadInt32();
                var mesh = new Mesh { name = key };
                var pos = new Vector3[count]; var normals = new Vector3[count]; var uv = new Vector2[count];
                for (int i=0;i<count;i++)
                {
                    pos[i] = new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    normals[i] = new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    uv[i] = new Vector2(r.ReadSingle(),r.ReadSingle());
                }
                mesh.vertices=pos; mesh.normals=normals; mesh.uv=uv;
                mesh.subMeshCount=r.ReadInt32();
                for (int s=0;s<mesh.subMeshCount;s++)
                {
                    var indices=new int[r.ReadInt32()];
                    for(int i=0;i<indices.Length;i++) indices[i]=r.ReadInt32();
                    mesh.SetTriangles(indices,s);
                }
                mesh.RecalculateBounds(); mesh.RecalculateTangents();
                var root = new GameObject(key);
                root.AddComponent<MeshFilter>().sharedMesh = Store(mesh, Art+"/"+key+".asset");
                root.AddComponent<MeshRenderer>().sharedMaterials = spec.materials.Select(MaterialFor).ToArray();
                PrefabUtility.SaveAsPrefabAsset(root,ResourcesDir+"/"+key+".prefab");
                UnityEngine.Object.DestroyImmediate(root);
            }
            foreach (string variant in new[] {"View","World"})
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Weapons/IF27"+variant+".prefab");
                foreach (MeshFilter mf in prefab.transform.Find("Body").GetComponentsInChildren<MeshFilter>())
                {
                    var mesh=UnityEngine.Object.Instantiate(mf.sharedMesh);
                    var local= prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                    var vertices=mesh.vertices.Select(v=>local.MultiplyPoint3x4(v)).ToArray();
                    int removed=0;
                    for(int s=0;s<mesh.subMeshCount;s++)
                    {
                        var triangles=mesh.GetTriangles(s);
                        var kept=new System.Collections.Generic.List<int>(triangles.Length);
                        for(int i=0;i<triangles.Length;i+=3)
                        {
                            var c=(vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3f;
                            if(c.y>.079f && c.z>-.184f && c.z<.165f) { removed++; continue; }
                            kept.Add(triangles[i]);kept.Add(triangles[i+1]);kept.Add(triangles[i+2]);
                        }
                        mesh.SetTriangles(kept,s);
                    }
                    if(removed==0) throw new InvalidDataException("No factory optic found on "+mf.name);
                    Store(mesh,ResourcesDir+"/Bare"+mf.name+".asset");
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("IF27 accessory assets imported");
        }

        static T Store<T>(T source,string path) where T:UnityEngine.Object
        {
            var asset=AssetDatabase.LoadAssetAtPath<T>(path);
            if(!asset) {AssetDatabase.CreateAsset(source,path);return source;}
            EditorUtility.CopySerialized(source,asset);EditorUtility.SetDirty(asset);
            UnityEngine.Object.DestroyImmediate(source);return asset;
        }

        static Texture2D Texture(string filename,bool normal=false,bool linear=false)
        {
            if(string.IsNullOrEmpty(filename))return null;
            string path=Art+"/"+filename;
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            if(importer.textureType!=type || importer.sRGBTexture==linear || (linear&&!normal&&!importer.isReadable))
            {
                importer.textureType=type;importer.sRGBTexture=!linear;
                importer.isReadable=linear&&!normal;importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static Material MaterialFor(Surface config)
        {
            string path=Art+"/"+config.name.Replace(" | ","-").Replace(" ","_")+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",new Color(config.color[0],config.color[1],config.color[2],1).gamma);
            m.SetFloat("_Metallic",config.metallic);m.SetFloat("_Smoothness",1-config.roughness);
            m.SetTexture("_BaseMap",Texture(config.baseMap));
            var normal=Texture(config.normal,true,true);
            if(normal){m.SetTexture("_BumpMap",normal);m.SetFloat("_BumpScale",config.bump);m.EnableKeyword("_NORMALMAP");}
            var orm=Texture(config.orm,false,true);
            if(orm)
            {
                string maskPath=Art+"/"+Path.GetFileNameWithoutExtension(config.orm)+"_metal.asset";
                var mask=AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
                if(!mask)
                {
                    var px=orm.GetPixels32();
                    for(int i=0;i<px.Length;i++)px[i]=new Color32(px[i].b,0,0,(byte)(255-px[i].g));
                    mask=new Texture2D(orm.width,orm.height,TextureFormat.RGBA32,true,true);
                    mask.SetPixels32(px);mask.Apply();AssetDatabase.CreateAsset(mask,maskPath);
                }
                m.SetTexture("_MetallicGlossMap",mask);m.EnableKeyword("_METALLICSPECGLOSSMAP");m.SetFloat("_Smoothness",1);
            }
            EditorUtility.SetDirty(m);return m;
        }
    }
}
