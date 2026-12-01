using System;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public enum IF27Optic { Factory, Prism }
    public enum IF27Grip { Factory, L1, S2 }
    public enum IF27Magazine { Factory, Q25, M40 }

    [Serializable]
    public struct IF27Attachments
    {
        public IF27Optic optic;
        public IF27Grip grip;
        public IF27Magazine magazine;

        public int Count => (optic != 0 ? 1 : 0) + (grip != 0 ? 1 : 0) + (magazine != 0 ? 1 : 0);
        public int Key => (int)optic * 9 + (int)grip * 3 + (int)magazine;
        public float Strafe => grip == IF27Grip.L1 ? 1.12f : grip == IF27Grip.S2 ? .9f : 1f;

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(IF27Optic), optic)) optic = IF27Optic.Factory;
            if (!Enum.IsDefined(typeof(IF27Grip), grip)) grip = IF27Grip.Factory;
            if (!Enum.IsDefined(typeof(IF27Magazine), magazine) || Count > 2) magazine = IF27Magazine.Factory;
        }

        public PrototypeWeaponDefinition Resolve(PrototypeWeaponId id)
        {
            var stock = PrototypeInfantryRoles.GetWeapon(id);
            if (id != PrototypeWeaponId.Carbine || (magazine == IF27Magazine.Factory && grip == IF27Grip.Factory))
                return stock;
            int capacity = magazine == IF27Magazine.Q25 ? 25 : magazine == IF27Magazine.M40 ? 40 : stock.Magazine;
            float reloadScale = magazine == IF27Magazine.Q25 ? .82f : magazine == IF27Magazine.M40 ? 1.2f : 1f;
            return new PrototypeWeaponDefinition(id, stock.Name, stock.ChineseName, stock.Damage, stock.FireInterval,
                capacity, stock.Reserve + stock.Magazine - capacity, stock.ReloadSeconds * reloadScale,
                stock.EffectiveRange, stock.MaxRange, stock.HipSpread * (grip == IF27Grip.L1 ? 1.08f : 1f),
                stock.AdsSpread * (grip == IF27Grip.S2 ? .88f : 1f), stock.Automatic, stock.MuzzleVelocity);
        }

        static Transform Mount(string name, Transform parent, Vector3 offset, float scale)
        {
            var prefab = Resources.Load<GameObject>("Weapons/Accessories/" + name);
            var part = UnityEngine.Object.Instantiate(prefab, parent, false).transform;
            part.name = name;
            part.localPosition = offset;
            part.localScale = Vector3.one * scale;
            return part;
        }

        public void Dress(PrototypeWeaponArtRig rig)
        {
            var frame = rig.Sight.parent;
            if (optic == IF27Optic.Prism)
            {
                foreach (var body in frame.Find("Body").GetComponentsInChildren<MeshFilter>())
                    body.sharedMesh = Resources.Load<Mesh>("Weapons/Accessories/Bare" + body.name);
                rig.Sight.Find("Sight aiming dot").gameObject.SetActive(false);
                var basePosition = new Vector3(0, .077f, -.013f);
                var prism = Mount("Prism", frame, basePosition, .067f);
                rig.Sight.localPosition = basePosition + new Vector3(0, .087f, -.103f);
                rig.ConfigurePrism(prism.GetComponent<MeshRenderer>());
            }
            if (grip != IF27Grip.Factory)
            {
                var anchor = new Vector3(0, -.042f, .345f);
                Mount(grip.ToString(), frame, anchor, .083f);
                rig.LeftGrip.localPosition += new Vector3(.012f, -.047f, grip == IF27Grip.L1 ? -.059f : -.024f);
                rig.LeftHandRotation *= Quaternion.Euler(grip == IF27Grip.L1 ? -18f : -38f, 0, 0);
            }
            if (magazine != IF27Magazine.Factory)
            {
                foreach (var stock in rig.Magazine.GetComponentsInChildren<MeshRenderer>())
                    stock.gameObject.SetActive(false);
                Mount(magazine.ToString(), rig.Magazine, new Vector3(0, .029f, 0), .107f);
            }
        }
    }
}
