using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ironfront.UnityPrototype.Editor
{
    public static class LauncherArtAssetSetup
    {
        private const string Art = "Assets/Art/Equipment/";
        private const string Prefabs = "Assets/Resources/Equipment/";

        [MenuItem("IRONFRONT/Art/Build Launcher Prefabs")]
        public static void Build()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var report = new List<string>();
            foreach (string key in new[] { "AntiArmorLauncher", "AntiAirLauncher" })
                BuildOne(key, report);
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("../art/equipment/launcher-integration-2026-10-31/import.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllLines(output, report);
            Debug.Log("IRONFRONT_LAUNCHER_IMPORT_PASS\n" + string.Join("\n", report));
        }

        public static void BuildPlayer()
        {
            Build();
            PrototypeOptimizationBuild.Build();
        }

        private static void BuildOne(string key, List<string> report)
        {
            string folder = Art + key;
            var color = Texture(folder + "/Textures/BaseColor.png", true, false);
            var normal = Texture(folder + "/Textures/Normal.png", false, true);
            var mask = Texture(folder + "/Textures/Unity_MetallicSmoothness.png", false, false);
            string materialPath = folder + "/" + key + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader unavailable");
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BaseMap", color);
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", mask);
            material.SetFloat("_Metallic", 1f);
            material.SetFloat("_Smoothness", 1f);
            material.SetFloat("_WorkflowMode", 1f);
            material.SetFloat("_SmoothnessTextureChannel", 0f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.DisableKeyword("_SPECULAR_SETUP");
            material.SetFloat("_Surface", 0f);
            material.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(material);

            var root = new GameObject(key);
            try
            {
                var marker = root.AddComponent<PrototypeEquipmentArt>();
                marker.AssetKey = key;
                var rig = root.AddComponent<PrototypeLauncherArt>();
                var lods = new List<LOD>();
                Quaternion correction = Quaternion.identity;
                float scale = 1f;
                Vector3 offset = Vector3.zero;
                for (int level = 0; level < 3; level++)
                {
                    string path = folder + "/Models/" + key + "_LOD" + level + ".fbx";
                    var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (importer == null) throw new InvalidOperationException("Missing model: " + path);
                    importer.globalScale = 1f;
                    importer.useFileUnits = true;
                    importer.bakeAxisConversion = false;
                    importer.importAnimation = false;
                    importer.animationType = ModelImporterAnimationType.None;
                    importer.importCameras = false;
                    importer.importLights = false;
                    importer.addCollider = false;
                    importer.isReadable = false;
                    importer.importNormals = ModelImporterNormals.Import;
                    importer.importTangents = ModelImporterTangents.CalculateMikk;
                    importer.materialImportMode = ModelImporterMaterialImportMode.None;
                    importer.meshCompression = ModelImporterMeshCompression.Off;
                    importer.SaveAndReimport();
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    var instance = UnityEngine.Object.Instantiate(source, root.transform, false);
                    instance.name = "LOD" + level;
                    if (level == 0)
                    {
                        Transform origin = Find(instance, "MountTubeOrigin");
                        correction = Quaternion.Inverse(Quaternion.LookRotation(
                            Find(instance, "MountTubeForward").position - origin.position,
                            Find(instance, "MountTubeUp").position - origin.position));
                        instance.transform.rotation = correction * instance.transform.rotation;
                        correction = instance.transform.localRotation;
                        float length = Vector3.Distance(Find(instance, "MountMuzzle").position,
                            Find(instance, "MountRear").position);
                        scale = 1.16f / length;
                        instance.transform.localScale *= scale;
                        offset = new Vector3(0f, -.20f, .02f) - Find(instance, "MountRightGrip").position;
                    }
                    else
                    {
                        instance.transform.localRotation = correction;
                        instance.transform.localScale *= scale;
                    }
                    instance.transform.localPosition += offset;
                    var renderers = instance.GetComponentsInChildren<Renderer>();
                    foreach (var renderer in renderers) renderer.sharedMaterial = material;
                    lods.Add(new LOD(level == 0 ? .18f : level == 1 ? .055f : .003f, renderers));
                    Bounds bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    if (level == 0)
                    {
                        marker.LocalBounds = bounds;
                        rig.RightGrip = Anchor(root, "RightGrip", Find(instance, "MountRightGrip").position);
                        rig.LeftGrip = Anchor(root, "LeftGrip", Find(instance, "MountLeftGrip").position);
                        rig.Muzzle = Anchor(root, "Muzzle", Find(instance, "MountMuzzle").position);
                    }
                    int triangles = instance.GetComponentsInChildren<MeshFilter>().Sum(m =>
                        Enumerable.Range(0, m.sharedMesh.subMeshCount).Sum(s => (int)m.sharedMesh.GetIndexCount(s) / 3));
                    report.Add(key + " LOD" + level + " triangles=" + triangles + " bounds=" + bounds);
                }
                var group = root.AddComponent<LODGroup>();
                group.SetLODs(lods.ToArray());
                group.RecalculateBounds();
                report.Add(key + " right=" + rig.RightGrip.localPosition + " left=" + rig.LeftGrip.localPosition +
                    " muzzle=" + rig.Muzzle.localPosition + " correction=" + correction.eulerAngles + " scale=" + scale);
                if (root.GetComponentsInChildren<Collider>(true).Length != 0)
                    throw new InvalidOperationException("Visual launcher must not add gameplay colliders");
                Directory.CreateDirectory(Prefabs);
                PrefabUtility.SaveAsPrefabAsset(root, Prefabs + key + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static Transform Find(GameObject root, string name)
        {
            var result = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            if (result == null) throw new InvalidOperationException(root.name + " missing " + name);
            return result;
        }

        private static Transform Anchor(GameObject root, string name, Vector3 position)
        {
            var anchor = new GameObject(name).transform;
            anchor.SetParent(root.transform, false);
            anchor.localPosition = position;
            return anchor;
        }

        private static Texture2D Texture(string path, bool srgb, bool normal)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing texture: " + path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb;
            importer.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.isReadable = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
