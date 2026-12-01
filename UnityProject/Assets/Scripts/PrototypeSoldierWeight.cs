using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeSoldierVisual
    {
        private float lastTravelSpeed, loadPitch, previousBikeSpeed;
        private float leftYaw, rightYaw, stepFrom, stepTo, turnPhase = 1f;
        private bool steppingLeft;
        private float airWeight, landing, fallingSpeed, airSpeed, hitWeight;
        private bool wasAirborne;
        private float rescueAt = -10f;
        public float MovementWeight => motion;
        public float AirWeight => airWeight;
        public float LandingWeight => landing;
        public float StanceHeight => Mathf.Lerp(Mathf.Lerp(1.65f, 1.05f, crouchWeight), .65f, proneWeight);
        public float BraceWeight => BraceAt(proneWeight);
        public int Footfall { get; private set; }
        private static float Ramp(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        private static float BraceAt(float p) => Ramp(.17f, .51f, p) * (1f - Ramp(.78f, .99f, p));

        internal void ResetBodyMotion()
        {
            lastStanceFrame = -1;
            lastPosition = transform.position;
            lastTravelSpeed = loadPitch = previousBikeSpeed = 0f;
            airWeight = landing = airSpeed = fallingSpeed = hitWeight = 0f;
            wasAirborne = false;
            leftYaw = rightYaw = transform.eulerAngles.y;
            turnPhase = 1f;
            rescueAt = -10f;
            gait = motion = runWeight = sprintMotionWeight = proneWeight = crouchWeight = 0f;
        }

        internal void SampleGroundContact(bool grounded, float vertical, float dt)
        {
            if (dt <= 0f) return;
            if (!grounded) fallingSpeed = Mathf.Max(fallingSpeed, -vertical);
            if (grounded && wasAirborne) landing = Mathf.InverseLerp(1f, 8f, fallingSpeed);
            else landing = Mathf.MoveTowards(landing, 0f, dt * 3.8f);
            if (grounded) fallingSpeed = 0f;
            airSpeed = vertical;
            airWeight = Mathf.MoveTowards(airWeight, grounded ? 0f : 1f, dt * (grounded ? 10f : 7f));
            wasAirborne = !grounded;
        }

        internal void ReactToHit(float loss) => hitWeight = Mathf.Clamp01(loss / 40f);
        internal void SignalRescue() => rescueAt = Time.time;

        private void TrackBalance(float speed, float dt, bool warp)
        {
            float yaw = transform.eulerAngles.y;
            hitWeight = Mathf.MoveTowards(hitWeight, 0f, dt * 4f);
            float acceleration = (speed - lastTravelSpeed) / Mathf.Max(.001f, dt);
            loadPitch = warp ? 0f : Mathf.Lerp(loadPitch, Mathf.Clamp(acceleration * .45f, -8f, 7f), 1f - Mathf.Exp(-11f * dt));
            lastTravelSpeed = speed;
            if (warp || speed > .18f || downed || proneWeight > .25f || wasAirborne || SlidePose?.Active == true)
            {
                leftYaw = rightYaw = yaw;
                turnPhase = 1f;
                return;
            }
            if (turnPhase >= 1f)
            {
                float leftError = Mathf.DeltaAngle(leftYaw, yaw), rightError = Mathf.DeltaAngle(rightYaw, yaw);
                if (Mathf.Max(Mathf.Abs(leftError), Mathf.Abs(rightError)) < 23f) return;
                steppingLeft = Mathf.Abs(leftError) == Mathf.Abs(rightError) ? leftError < 0f : Mathf.Abs(leftError) > Mathf.Abs(rightError);
                stepFrom = steppingLeft ? leftYaw : rightYaw;
                stepTo = stepFrom + Mathf.Clamp(Mathf.DeltaAngle(stepFrom, yaw), -75f, 75f);
                turnPhase = 0f;
            }
            turnPhase = Mathf.MoveTowards(turnPhase, 1f, dt / .16f);
            float angle = Mathf.LerpAngle(stepFrom, stepTo, Mathf.SmoothStep(0, 1, turnPhase));
            if (steppingLeft) leftYaw = angle; else rightYaw = angle;
            if (turnPhase >= 1f) Footfall++;
        }

        private void SupportArm(float weight, Vector3 target)
        {
            if (weight <= 0f) return;
            Transform frame = model.transform;
            Vector3 start = frame.InverseTransformPoint(leftHand.position);
            Quaternion handRotation = leftHand.rotation;
            PoseArm(leftArm, leftElbow, leftHand, Vector3.Lerp(start, target, weight), new Vector3(-.6f, -.75f, -.20f));
            leftHand.rotation = Quaternion.Slerp(handRotation, frame.rotation * Quaternion.Euler(66f, -7f, -70f), weight);
        }
    }
}
