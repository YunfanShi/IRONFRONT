using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // A signed pose shared by the eye, the articulated rig and the host's hit queries.
    public sealed class PrototypeInfantryLean : MonoBehaviour
    {
        private const float Reach = .40f;
        private const float Drop = .065f;
        private const float Radius = .16f;
        private SphereCollider head;
        private Transform actor;
        public float Amount { get; private set; }
        public Vector3 Offset => actor.right * (Reach * Amount) - Vector3.up * (Drop * Mathf.Abs(Amount));
        public Vector3 TargetPoint => Amount == 0f ? actor.position + Vector3.up * 1.1f : transform.position;

        internal static PrototypeInfantryLean Create(Transform actor)
        {
            var pivot = new GameObject("Infantry lean head");
            pivot.layer = 2;
            pivot.transform.SetParent(actor, false);
            var lean = pivot.AddComponent<PrototypeInfantryLean>();
            lean.actor = actor;
            lean.head = pivot.AddComponent<SphereCollider>();
            lean.head.radius = Radius;
            lean.head.isTrigger = true;
            lean.head.enabled = false;
            return lean;
        }

        internal void Advance(int intent, bool crouched, float dt)
        {
            float next = Mathf.MoveTowards(Amount, Mathf.Clamp(intent, -1, 1), dt * 7f);
            if (next != 0f)
            {
                Vector3 eye = actor.position + Vector3.up * EyeHeight(crouched);
                Vector3 travel = (Mathf.Sign(next) * actor.right * Reach - Vector3.up * Drop);
                // The foot capsule already clears static cover at the neutral eye. Hulls
                // are walk-through, so also catch an eye already inside one.
                if (Physics.CheckSphere(eye, Radius, 1 << PrototypeVehicleContact.HullLayer, QueryTriggerInteraction.Ignore))
                    next = 0f;
                else if (Physics.SphereCast(eye, Radius, travel.normalized, out RaycastHit hit,
                    travel.magnitude * Mathf.Abs(next), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    next = Mathf.Sign(next) * Mathf.Max(0f, hit.distance - .015f) / travel.magnitude;
            }
            SetPose(next, crouched);
        }

        internal void SetPose(float amount, bool crouched)
        {
            if (amount == 0f && Amount == 0f) return;
            Amount = float.IsFinite(amount) ? Mathf.Clamp(amount, -1f, 1f) : 0f;
            transform.localPosition = new Vector3(Reach * Amount, EyeHeight(crouched) - Drop * Mathf.Abs(Amount), 0);
            head.enabled = Amount != 0f;
        }

        private static float EyeHeight(bool crouched) => crouched ? 1.05f : 1.65f;
    }
}
