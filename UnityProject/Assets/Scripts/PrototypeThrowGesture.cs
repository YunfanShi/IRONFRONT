using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeSoldierVisual
    {
        internal const float ThrowReleasePhase = 60f / 140f;

        // Hand paths are in metres relative to the middle of the shoulder line.
        // Curves are baked once. SmoothTangents gives continuous velocity across
        // the release key, so the hand carries on as the held mesh disappears.
        private sealed class HandPath
        {
            private readonly AnimationCurve x = new AnimationCurve(), y = new AnimationCurve(), z = new AnimationCurve();
            public HandPath(params (float t, float x, float y, float z)[] keys)
            {
                foreach (var k in keys) { x.AddKey(k.t,k.x); y.AddKey(k.t,k.y); z.AddKey(k.t,k.z); }
                for (int i = 1; i < keys.Length-1; i++)
                {
                    x.SmoothTangents(i,0f); y.SmoothTangents(i,0f); z.SmoothTangents(i,0f);
                }
            }
            public Vector3 At(float t) => new Vector3(x.Evaluate(t),y.Evaluate(t),z.Evaluate(t));
        }

        private static readonly HandPath CarryHand = new HandPath(
            (0f, .212f,-.115f,.295f), (.12f,.171f,-.085f,.29f),
            (.28f,.31f,.055f,.058f), (.35f,.33f,.145f,-.055f),
            (.39f,.305f,.20f,.08f), (ThrowReleasePhase,.228f,.15f,.345f),
            (.53f,.045f,.005f,.47f), (.66f,-.055f,-.14f,.33f),
            (.84f,.065f,-.22f,.23f), (1f,.15f,-.24f,.22f));
        private static readonly HandPath FreeHand = new HandPath(
            (0f,-.125f,-.225f,.23f), (.13f,-.042f,-.13f,.312f),
            (.28f,-.18f,-.065f,.36f), (.36f,-.24f,-.045f,.39f),
            (ThrowReleasePhase,-.22f,-.10f,.35f), (.54f,-.17f,-.15f,.26f),
            (.70f,-.15f,-.20f,.24f), (1f,-.14f,-.18f,.32f));
        private static readonly AnimationCurve ShoulderTurn = new AnimationCurve(
            new Keyframe(0f,3f), new Keyframe(.13f,7f,70f,70f),
            new Keyframe(.31f,27f), new Keyframe(ThrowReleasePhase,-5f,-190f,-190f),
            new Keyframe(.54f,-22f),new Keyframe(.76f,-9f,70f,70f),new Keyframe(1f,0f));

        private void PoseThrowGesture(float phase)
        {
            bool view = player.IsFirstPerson;
            var contact = TacticalContactFor(player.Loadout.throwable == PrototypeThrowableId.Smoke ? "smoke" : "frag");
            if (contact == null) return;
            SizeThrowable(contact);
            var actor = model.transform;
            float twist = ShoulderTurn.Evaluate(phase);
            Quaternion gaze = head.rotation;
            if (!view && !player.IsProne)
                ShiftThrowWeight(twist,(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.35f,motion)))*(1f-.55f*crouchWeight));
            torso.rotation = Quaternion.AngleAxis(twist*(1f-.7f*proneWeight),actor.up)*torso.rotation;
            head.rotation = gaze;
            Transform frame = view ? player.ViewCamera.transform : actor;
            Vector3 center = (leftArm.position+rightArm.position)*.5f;
            Vector3 right = CarryHand.At(phase), left = FreeHand.At(phase);
            float swing = Mathf.Clamp01(twist/27f);
            if (view)
            {
                center = frame.TransformPoint(new Vector3(0f,-.145f,.27f));
                // Reserve room for the arc on the near side of the game camera.
                right.x *= .78f;
                right.y = right.y*.80f+.018f;
                right.z = right.z*.71f+.080f*swing;
                left = Vector3.Scale(left,new Vector3(.85f,.78f,.72f));
                float lower = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.74f,.98f,phase));
                right.y -= .19f*lower;
                left.y -= .16f*lower;
                rightArm.position = frame.TransformPoint(new Vector3(.22f,-.26f,-.055f));
                leftArm.position = frame.TransformPoint(new Vector3(-.22f,-.26f,-.055f));
            }
            var rightTarget = center+frame.rotation*right;
            var leftTarget = center+frame.rotation*left;
            // A lying avatar uses the same hand contact in a smaller vertical envelope.
            if (!view && player.IsProne)
            {
                float minY = PrototypeWorldVisual.InfantrySurfaceAt(actor.position.x,actor.position.z)+.16f;
                rightTarget.y = Mathf.Max(minY,rightTarget.y);
                leftTarget.y = Mathf.Max(minY,leftTarget.y);
            }
            float turnOver = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.39f,.58f,phase)) *
                (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.68f,1f,phase)));
            PoseGestureArm(false,rightTarget,frame,new Vector3(.36f+.23f*swing,-.64f+.36f*swing,-.30f),swing,46f*turnOver);
            PoseGestureArm(true,leftTarget,frame,new Vector3(-.40f,-.69f,-.23f),swing,0f);
            // The imported prop uses +Y for its top. The new palm frame reads
            // from the opposite side of the glove to the source-clip preview.
            Quaternion grip = Quaternion.Euler(contact.right.euler)*Quaternion.AngleAxis(180f,Vector3.forward);
            float relax = .30f-.15f*swing;
            Vector3 centerInPalm = contact.right.contact + grip * (Vector3.up * .021f) - Vector3.forward*.006f;
            AttachThrowableAndPoseFingers(contact,phase,ThrowReleasePhase,centerInPalm,grip,relax);
        }

        private void ShiftThrowWeight(float twist, float weight)
        {
            if (weight <= 0f) return;
            var actor = model.transform;
            Vector3 left = actor.InverseTransformPoint(leftFoot.position), right = actor.InverseTransformPoint(rightFoot.position);
            Quaternion leftRotation = leftFoot.rotation, rightRotation = rightFoot.rotation;
            float back = Mathf.Clamp01((twist-3f)/24f)*weight, forward = Mathf.Clamp01(-twist/22f)*weight;
            pelvis.localPosition += new Vector3(.043f*back-.033f*forward,-.034f*back-.018f*forward,
                .059f*forward-.037f*back);
            float lean = 12f*forward-7f*back;
            spine.rotation = Quaternion.AngleAxis(lean*.55f,actor.right)*spine.rotation;
            torso.position = spine.position + spine.up*SpineLength;
            torso.rotation = Quaternion.AngleAxis(lean*.45f,actor.right)*torso.rotation;
            PoseLegToTarget(leftLeg,leftKnee,leftFoot,left,Vector3.forward,-1f);
            PoseLegToTarget(rightLeg,rightKnee,rightFoot,right,Vector3.forward,-1f);
            leftFoot.rotation = leftRotation;
            rightFoot.rotation = rightRotation;
        }

        private void PoseGestureArm(bool left,Vector3 target,Transform frame,Vector3 pole,float swing,float wristRoll)
        {
            Transform upper = left ? leftArm : rightArm, elbow = left ? leftElbow : rightElbow, hand = left ? leftHand : rightHand;
            var actor = model.transform;
            PoseArm(upper,elbow,hand,actor.InverseTransformPoint(target),actor.InverseTransformDirection(frame.TransformDirection(pole)));
            // Keep the wrist in the imported forearm's bind frame. Turn the glove
            // about its long axis so the palm and the held silhouette read together.
            Vector3 axis = (hand.position-elbow.position).normalized;
            Quaternion neutral = artRig.NeutralViewHand(left,elbow.rotation);
            Vector3 desired = frame.TransformDirection(left ? new Vector3(.72f,.36f,-.48f) :
                new Vector3(-.94f,.19f+.14f*swing,-.24f));
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(neutral*Vector3.forward,axis),
                Vector3.ProjectOnPlane(desired,axis),axis);
            Quaternion turn = Quaternion.AngleAxis(roll+wristRoll,axis);
            elbow.rotation = turn*elbow.rotation;
            hand.rotation = turn*neutral;
        }
    }
}
