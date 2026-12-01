using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Marker and factory for imported visual-only equipment prefabs.
    // Gameplay colliders, cooldowns, charges and projectile ownership stay outside.
    public sealed class PrototypeEquipmentArt : MonoBehaviour
    {
        public string AssetKey;
        public Bounds LocalBounds;
        private static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();

        public static string ForRole(PrototypeInfantryClass role)
        {
            switch (role)
            {
                case PrototypeInfantryClass.Medic: return "MedicalKit";
                case PrototypeInfantryClass.Recon: return "Beacon";
                case PrototypeInfantryClass.Engineer: return "RepairTool";
                default: return "SupplyBag";
            }
        }

        public static GameObject Create(Transform parent, string key)
        {
            if (!Prefabs.TryGetValue(key, out GameObject prefab) || prefab == null)
            {
                prefab = Resources.Load<GameObject>("Equipment/" + key);
                if (prefab == null) return null;
                Prefabs[key] = prefab;
            }
            GameObject instance = Instantiate(prefab, parent, false);
            instance.name = key + " optimized model";
            return instance;
        }

        public static void ForceNearLod(GameObject model)
        {
            foreach (LODGroup group in model.GetComponentsInChildren<LODGroup>()) group.ForceLOD(0);
        }

        public static bool BuildClassGear(Transform parent, PrototypeInfantryClass role, PrototypeRuntime game)
        {
            GameObject model = Create(parent, ForRole(role));
            if (model == null) return false;
            if (role == PrototypeInfantryClass.Engineer) PrototypeEquipmentVisual.BuildStowedLauncher(parent, game);
            return true;
        }
    }
}
