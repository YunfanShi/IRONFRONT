using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypePlayer
    {
        private Vector3 travelVelocity;
        internal const float SprintReadySeconds = .10f;
        private float sprintReleasedAt = -10f, switchAt = -10f, seatChangedAt = -10f;
        private bool queuedShot, switchRequested, requestedSecondary;
        private float swapStartLower;
        private float downCameraAt = -10f;
        private Vector3 downCameraFrom;
        private Quaternion downCameraRotation;
        internal float EquipmentLower
        {
            get
            {
                float age = Time.time - switchAt;
                if (age < .12f) return Mathf.Lerp(swapStartLower, 1f, Mathf.SmoothStep(0, 1, age / .12f));
                return 1f - Mathf.SmoothStep(0, 1, (age - .12f) / .18f);
            }
        }

        internal static Vector3 ApproachTravel(Vector3 current, Vector3 target, float dt)
        {
            float rate = target.sqrMagnitude < current.sqrMagnitude || Vector3.Dot(current, target) < 0f ? 62f : 46f;
            return Vector3.MoveTowards(current, target, rate * dt);
        }

        private void RequestWeaponSwitch(bool secondary)
        {
            if (TacticalActionActive || placingCrate) return;
            if (switchRequested && requestedSecondary == secondary) return;
            if (!switchRequested && secondaryEquipped == secondary)
            {
                EquipSecondary(secondary);
                return;
            }
            swapStartLower = EquipmentLower;
            switchAt = Time.time;
            switchRequested = true;
            requestedSecondary = secondary;
            queuedShot = false;
            InterruptSprint();
        }

        private void UpdateWeaponSwitch()
        {
            if (!switchRequested || Time.time < switchAt + .12f) return;
            switchRequested = false;
            EquipSecondary(requestedSecondary);
            if (firstPersonWeapon != null)
            {
                firstPersonWeapon.transform.localPosition += new Vector3(.035f, -.26f, -.04f);
                firstPersonWeapon.transform.localRotation = Quaternion.Euler(38f, -9f, -12f);
            }
        }

        private float resuppliedAt = -10f;
        private Vector3 supplyReachPoint;
        internal Vector3 SupplyReachPoint => supplyReachPoint;
        internal float SupplyReach
        {
            get
            {
                float age = Time.time - resuppliedAt;
                return Mathf.SmoothStep(0f, 1f, age / .18f) *
                    (1f - Mathf.SmoothStep(0f, 1f, (age - .22f) / .24f));
            }
        }

        internal void ReachForSupply(Vector3 point)
        {
            if (TacticalActionActive || placingCrate || Reloading || IsSliding) return;
            Vector3 local = transform.InverseTransformPoint(point);
            // At the far edge of the interaction range, keep the gesture within arm's reach.
            supplyReachPoint = transform.TransformPoint(new Vector3(Mathf.Clamp(local.x, -.48f, .20f),
                IsProne ? .21f : .83f, Mathf.Clamp(local.z, .20f, .53f)));
            resuppliedAt = Time.time;
        }

        private bool placingCrate, cratePlaced;
        private float crateAt;
        private Vector3 crateSite, crateStart;
        private Quaternion crateFacing;
        private Transform carriedCase;
        internal float CrateHandsBusy => placingCrate ? Mathf.SmoothStep(0,1,(Time.time-crateAt)/.25f) *
            (1f-Mathf.SmoothStep(0,1,(Time.time-crateAt-.70f)/.30f)) : 0f;
        internal float CrateBend => CrateHandsBusy * Mathf.SmoothStep(0f, 1f, (Time.time - crateAt - .025f) / .6f);
        internal Vector3 CrateHandPoint => (carriedCase != null ? carriedCase.position : crateSite) +
            crateFacing * new Vector3(-.25f,.23f,0);

        internal Vector3 CrateRightHandPoint => CrateHandPoint + crateFacing * Vector3.right * .50f;

        private void BeginCratePlacement()
        {
            if (placingCrate || TacticalActionActive || switchRequested || Reloading || IsSliding || IsProne || !controller.isGrounded) return;
            crateFacing = transform.rotation;
            crateStart = transform.position;
            crateSite = transform.position + transform.forward * 1.04f;
            var site = new Vector2(crateSite.x,crateSite.z);
            if (!runtime.Supplies.PlaceAt(this, site, .47f, false, out string reason)) { ShowSupplyStatus(reason); return; }
            crateSite.y = PrototypeWorldVisual.InfantrySurfaceAt(site.x,site.y)+.025f;
            queuedShot = false;
            ClearHeldEquipment(); InterruptSprint();
            carriedCase = PrototypeAmmoSupplyPoint.CreateCase(null, Resources.Load<Material>("Equipment/RailSupply/TransitFinish"));
            carriedCase.localScale = new Vector3(.475f,.45f,.39f);
            placingCrate = true; cratePlaced = false; crateAt = Time.time;
            UpdateCratePlacement();
        }

        private void UpdateCratePlacement()
        {
            if (!placingCrate) return;
            float elapsed = Time.time-crateAt;
            if (!cratePlaced && (IsProne || IsSliding || Vector3.Distance(crateStart,transform.position)>.45f ||
                Quaternion.Angle(crateFacing,transform.rotation)>40f))
            { CancelCratePlacement(); return; }
            if (carriedCase != null)
            {
                Vector3 from = crateStart + crateFacing * new Vector3(.03f,.66f,.36f);
                float reach = Mathf.SmoothStep(0,1,elapsed/.70f);
                carriedCase.SetPositionAndRotation(Vector3.Lerp(from,crateSite,reach)+Vector3.up*(.09f*Mathf.Sin(Mathf.PI*reach)),
                    crateFacing * Quaternion.Euler(13f*(1f-reach),0f,0f));
            }
            if (!cratePlaced && elapsed >= .70f)
            {
                bool ok = runtime.Supplies.PlaceAt(this,new Vector2(crateSite.x,crateSite.z),.47f,true,out string reason, crateFacing);
                ShowSupplyStatus(reason);
                if (!ok) { CancelCratePlacement(); return; }
                cratePlaced = true;
                carriedCase.gameObject.SetActive(false); Destroy(carriedCase.gameObject); carriedCase=null;
            }
            if (elapsed >= 1f) CancelCratePlacement();
        }

        private void CancelCratePlacement()
        {
            placingCrate = cratePlaced = false;
            if (carriedCase != null) { carriedCase.gameObject.SetActive(false); Destroy(carriedCase.gameObject); carriedCase=null; }
        }

        private void ResetActionMotion()
        {
            resuppliedAt = -10f;
            travelVelocity = Vector3.zero;
            queuedShot = switchRequested = false;
            switchAt = sprintReleasedAt = seatChangedAt = downCameraAt = -10f;
            CancelCratePlacement();
        }

        private void PoseDownedCamera()
        {
            float weight = Mathf.SmoothStep(0f, 1f, (Time.time - downCameraAt) / .48f);
            viewCamera.transform.localPosition = Vector3.Lerp(downCameraFrom, new Vector3(.35f,.42f,-1.3f), weight);
            viewCamera.transform.localRotation = Quaternion.Slerp(downCameraRotation,
                Quaternion.Euler(pitch, downedLookYaw, 12f), weight);
        }
    }
}
