using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Deliberately not a soldier or vehicle: neutral supplies block and take
    // real rounds, but never generate combat score or team-ticket losses.
    public sealed class PrototypeAmmoSupplyPoint : MonoBehaviour
    {
        public const float MaxHealth = 120f;
        private PrototypeRuntime runtime;
        private BoxCollider hull;
        public bool Alive => Health > 0f && gameObject.activeInHierarchy;
        public float Health { get; private set; } = MaxHealth;
        public bool IsDeployable { get; private set; }
        public PrototypePlayer Owner { get; private set; }
        public PrototypeTeam SourceTeam { get; private set; }
        public string DisplayName { get; private set; }
        public Vector2 MapPosition => new Vector2(transform.position.x, transform.position.z);

        public void Initialize(PrototypeRuntime game, Vector2 position, string name,
            PrototypePlayer owner = null)
        {
            runtime = game; Owner = owner; IsDeployable = owner != null;
            SourceTeam = owner != null ? owner.Team : PrototypeTeam.Blue;
            DisplayName = name; Health = MaxHealth;
            transform.position = new Vector3(position.x,
                PrototypeWorldVisual.InfantrySurfaceAt(position.x, position.y) + .025f, position.y);
            transform.rotation = owner != null ? Quaternion.Euler(0f, owner.transform.eulerAngles.y, 0f) : Quaternion.identity;

            Material finish = Resources.Load<Material>("Equipment/RailSupply/TransitFinish");
            if (!IsDeployable) AddModel("SupplyDock", finish);
            Transform caseModel = CreateCase(transform, finish);
            caseModel.localPosition = IsDeployable ? Vector3.zero : Vector3.up * .129f;
            caseModel.localScale = IsDeployable ? new Vector3(.475f, .45f, .39f) : Vector3.one;

            hull = gameObject.AddComponent<BoxCollider>();
            hull.size = IsDeployable ? new Vector3(.70f, .42f, .37f) : new Vector3(1.48f, 1f, 1.10f);
            hull.center = Vector3.up * (hull.size.y * .5f);
        }

        internal static Transform CreateCase(Transform parent, Material finish)
        {
            return MakeModel("TransitCase", finish, parent);
        }

        private Transform AddModel(string asset, Material finish) => MakeModel(asset, finish, transform);

        private static Transform MakeModel(string asset, Material finish, Transform parent)
        {
            GameObject instance = Instantiate(Resources.Load<GameObject>("Equipment/RailSupply/" + asset), parent, false);
            instance.name = asset;
            instance.GetComponentInChildren<MeshRenderer>().sharedMaterial = finish;
            return instance.transform;
        }

        public void TakeDamage(float amount)
        {
            if (runtime == null || runtime.IsNetworkReplica || !runtime.MatchStarted ||
                runtime.Match.Winner.HasValue || !IsDeployable || !Alive || float.IsNaN(amount) ||
                float.IsInfinity(amount) || amount <= 0f) return;
            Health = Mathf.Max(0f, Health - amount);
            if (Health <= 0f) Retire();
        }

        public void Retire()
        {
            Health = 0f;
            if (hull != null) hull.enabled = false;
            gameObject.SetActive(false);
        }
    }
}
