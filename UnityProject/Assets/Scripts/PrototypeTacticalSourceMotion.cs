using System;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Runtime retargeting from the validated v108 tactical laboratory.
    public sealed partial class PrototypeSoldierVisual
    {
        [Serializable] private sealed class TacticalSourceLibrary { public TacticalSourceClip[] clips; }
        [Serializable] private sealed class TacticalSourceClip
        {
            public string name;
            public float duration;
            public TacticalSourceFrame[] frames;
        }
        [Serializable] private struct TacticalSourceFrame
        {
            public Vector3 leftShoulder, leftElbow, leftHand;
            public Vector3 rightShoulder, rightElbow, rightHand;
            public Vector3 hips, chest, head, leftHip, leftKnee, rightHip, rightKnee;
            public Quaternion leftRotation, rightRotation;
        }
        private static TacticalSourceLibrary tacticalSource;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetTacticalLibraries() { tacticalSource=null; tacticalContacts=null; tacticalContactsLoaded=false; }
        public float TacticalSupportPrimaryPalmError { get; private set; }
        public float TacticalPrimaryGrasp { get; private set; }
        public float TacticalPrimaryContact { get; private set; }
        public Vector3 TacticalRightHandPosition => rightHand != null ? rightHand.position : transform.position;
        public Quaternion TacticalRightHandRotation => rightHand != null ? rightHand.rotation : transform.rotation;
        public Vector3 TacticalLeftHandPosition => leftHand != null ? leftHand.position : transform.position;
        public Vector3 TacticalLeftFootPosition => leftFoot != null ? leftFoot.position : transform.position;
        public Vector3 TacticalRightFootPosition => rightFoot != null ? rightFoot.position : transform.position;
        public float TacticalHeadRecoilOffset => Vector3.Distance(head.localPosition,
            new Vector3(0f,artRig!=null?.60f-SpineLength:.61f,0f));
        public Vector3[] TacticalInspectionJoints => new[] {rightArm.position,rightElbow.position,rightHand.position,
            leftArm.position,leftElbow.position,leftHand.position};
        public Quaternion[] TacticalInspectionRotations => new[] {rightArm.rotation,rightElbow.rotation,rightHand.rotation,
            leftArm.rotation,leftElbow.rotation,leftHand.rotation};
        public bool TacticalExperimentLauncherOffset(Vector3 offset, float torsoYaw = 0f)
        {
            if (model == null || artRig == null || heldEquipment == null ||
                (heldEquipmentKind != PrototypeHeldEquipment.Launcher && heldEquipmentKind != PrototypeHeldEquipment.AntiAirLauncher)) return false;
            Vector3 leftPole = model.transform.InverseTransformDirection(leftElbow.position - leftArm.position);
            Vector3 rightPole = model.transform.InverseTransformDirection(rightElbow.position - rightArm.position);
            Quaternion headRotation = head.rotation;
            Quaternion basis = model.transform.rotation;
            torso.rotation = basis * Quaternion.Euler(0f,Mathf.Clamp(torsoYaw,-45f,45f),0f) * Quaternion.Inverse(basis) * torso.rotation;
            head.rotation = headRotation;
            weaponMount.localPosition += offset;
            Transform prop = heldEquipment.transform;
            Vector3 rightTarget = model.transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0f,-.20f,.02f)));
            Vector3 leftTarget = model.transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0f,-.15f,.34f)));
            PoseArm(leftArm,leftElbow,leftHand,leftTarget,leftPole);
            PoseArm(rightArm,rightElbow,rightHand,rightTarget,rightPole);
            artRig.Synchronize();
            return true;
        }

        public bool TacticalPreviewLauncherRecoil(string action, float phase)
        {
            if (model == null || tacticalSource == null) return false;
            var clip=Array.Find(tacticalSource.clips,c=>c.name==action);
            if (clip==null || clip.frames==null || clip.frames.Length<2) return false;
            float sample=Mathf.Clamp01(phase)*(clip.frames.Length-1);
            int i=Mathf.Min(Mathf.FloorToInt(sample),clip.frames.Length-2);
            float t=sample-i;
            var first=clip.frames[0];
            if ((first.head-first.chest).sqrMagnitude < .01f) return false;
            Vector3 chest=Vector3.Lerp(clip.frames[i].chest,clip.frames[i+1].chest,t);
            Vector3 headPoint=Vector3.Lerp(clip.frames[i].head,clip.frames[i+1].head,t);
            Vector3 chestDelta=chest-first.chest;
            Vector3 headDelta=headPoint-first.head;
            // Pose() resets the torso but only rotates the head. Restore the
            // head's driver offset before adding this sample, otherwise a
            // full sequence accumulates translation and stretches the neck.
            head.localPosition=new Vector3(0f,artRig!=null?.60f-SpineLength:.61f,0f);
            torso.position += model.transform.TransformVector(Vector3.ClampMagnitude(chestDelta,.08f));
            head.position += model.transform.TransformVector(Vector3.ClampMagnitude(headDelta-chestDelta,.04f));
            return true;
        }

        public bool TacticalPreviewThrowBody(float phase)
        {
            if (model == null || artRig == null) return false;
            if (tacticalSource == null)
            {
                var asset = Resources.Load<TextAsset>("Animation/TacticalSourceSamples");
                if (asset == null) return false;
                tacticalSource = JsonUtility.FromJson<TacticalSourceLibrary>(asset.text);
            }
            var clip = Array.Find(tacticalSource.clips,c => c.name == "HumanM@ThrowGrenade01_L");
            if (clip == null || clip.frames == null || clip.frames.Length < 2) return false;
            float sample = Mathf.Clamp01(phase) * (clip.frames.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(sample),clip.frames.Length - 2);
            float t = sample - i;
            var a = MirrorTacticalFrame(clip.frames[i]);
            var b = MirrorTacticalFrame(clip.frames[i+1]);
            var first = MirrorTacticalFrame(clip.frames[0]);
            if ((first.chest - first.hips).sqrMagnitude < .01f) return false;
            Vector3 hips = Vector3.Lerp(a.hips,b.hips,t);
            Vector3 chest = Vector3.Lerp(a.chest,b.chest,t);
            // The source starts in a staggered stance, while this preview
            // starts with feet level. Reusing its lateral knee poles with the
            // new foot anchors splays the knees; keep them facing forward.
            Vector3 leftPole = Vector3.forward, rightPole = Vector3.forward;
            Vector3 leftContact = model.transform.InverseTransformPoint(leftFoot.position);
            Vector3 rightContact = model.transform.InverseTransformPoint(rightFoot.position);
            Quaternion leftFootRotation = leftFoot.rotation, rightFootRotation = rightFoot.rotation;
            Quaternion headRotation = head.rotation;
            Vector3 shift = hips - first.hips;
            pelvis.localPosition += new Vector3(Mathf.Clamp(shift.x,-.03f,.03f),
                Mathf.Clamp(shift.y*.55f,-.09f,.02f),Mathf.Clamp(shift.z*.6f,-.06f,.08f));
            float lean = Mathf.DeltaAngle(
                Mathf.Atan2(first.chest.z-first.hips.z,first.chest.y-first.hips.y)*Mathf.Rad2Deg,
                Mathf.Atan2(chest.z-hips.z,chest.y-hips.y)*Mathf.Rad2Deg);
            lean = Mathf.Clamp(lean,-10f,18f);
            Quaternion basis = model.transform.rotation;
            spine.rotation = basis * Quaternion.Euler(lean*.45f,0f,0f) * Quaternion.Inverse(basis) * spine.rotation;
            torso.position = spine.position + spine.up * SpineLength;
            torso.rotation = basis * Quaternion.Euler(lean,0f,0f) * Quaternion.Inverse(basis) * torso.rotation;
            head.rotation = headRotation;
            PoseLegToTarget(leftLeg,leftKnee,leftFoot,leftContact,leftPole,-1f);
            PoseLegToTarget(rightLeg,rightKnee,rightFoot,rightContact,rightPole,-1f);
            leftFoot.rotation = leftFootRotation; rightFoot.rotation = rightFootRotation;
            return true;
        }

        private SkinnedMeshRenderer TacticalHandSkin(bool isRight)
        {
            if (artRig == null || artRig.Arms == null || artRig.Bindings == null || artRig.Bindings.Length <= 8) return null;
            int index = isRight ? 1 : 0;
            var right = new System.Collections.Generic.HashSet<Transform> { artRig.Bindings[isRight ? 8 : 7].Bone };
            if (artRig.Fingers != null && artRig.Fingers.Length > index) right.Add(artRig.Fingers[index]);
            if (artRig.Thumbs != null && artRig.Thumbs.Length > index) right.Add(artRig.Thumbs[index]);
            if (artRig.Digits != null) foreach (var digit in artRig.Digits) if (digit.Left != isRight) right.Add(digit.Bone);
            SkinnedMeshRenderer best = null; float bestWeight = 0f;
            foreach (var skin in artRig.Arms)
            {
                if (skin == null || skin.sharedMesh == null || !skin.name.Contains("LOD0_Arm")) continue;
                var indices = new System.Collections.Generic.HashSet<int>();
                for (int i=0; i<skin.bones.Length; i++) if (right.Contains(skin.bones[i])) indices.Add(i);
                float sum = 0f;
                foreach (BoneWeight w in skin.sharedMesh.boneWeights)
                {
                    if (indices.Contains(w.boneIndex0)) sum += w.weight0;
                    if (indices.Contains(w.boneIndex1)) sum += w.weight1;
                    if (indices.Contains(w.boneIndex2)) sum += w.weight2;
                    if (indices.Contains(w.boneIndex3)) sum += w.weight3;
                }
                if (sum > bestWeight) { bestWeight = sum; best = skin; }
            }
            return best;
        }

        public bool PreviewTacticalSource(string action, float phase)
        {
            if (model == null || artRig == null || heldEquipment == null) return false;
            if (tacticalSource == null)
            {
                var asset = Resources.Load<TextAsset>("Animation/TacticalSourceSamples");
                if (asset == null) return false;
                tacticalSource = JsonUtility.FromJson<TacticalSourceLibrary>(asset.text);
            }
            var clip = Array.Find(tacticalSource.clips, c => c.name == action);
            if (clip == null || clip.frames == null || clip.frames.Length < 2) return false;
            float sample = Mathf.Clamp01(phase) * (clip.frames.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(sample), clip.frames.Length - 2);
            float t = sample - i;
            TacticalSourceFrame a = clip.frames[i], b = clip.frames[i + 1];
            bool mirroredThrow = heldEquipmentKind == PrototypeHeldEquipment.Throwable && action == "HumanM@ThrowGrenade01_L";
            if (mirroredThrow) { a = MirrorTacticalFrame(a); b = MirrorTacticalFrame(b); }
            Vector3 lShoulder = Vector3.Lerp(a.leftShoulder, b.leftShoulder, t);
            Vector3 lElbow = Vector3.Lerp(a.leftElbow, b.leftElbow, t);
            Vector3 lHand = Vector3.Lerp(a.leftHand, b.leftHand, t);
            Vector3 rShoulder = Vector3.Lerp(a.rightShoulder, b.rightShoulder, t);
            Vector3 rElbow = Vector3.Lerp(a.rightElbow, b.rightElbow, t);
            Vector3 rHand = Vector3.Lerp(a.rightHand, b.rightHand, t);

            // Throwing uses the source shoulder line as a guide for body turn.
            // Retargeting hands alone leaves the throwing arm behind the vest.
            // Keep the original locomotion root and constrain the added twist.
            if (heldEquipmentKind == PrototypeHeldEquipment.Throwable)
            {
                Vector3 sourceLine = rShoulder - lShoulder;
                TacticalSourceFrame first = mirroredThrow ? MirrorTacticalFrame(clip.frames[0]) : clip.frames[0];
                Vector3 firstLine = first.rightShoulder - first.leftShoulder;
                float sourceYaw = -Mathf.Atan2(sourceLine.z, sourceLine.x) * Mathf.Rad2Deg;
                float initialYaw = -Mathf.Atan2(firstLine.z, firstLine.x) * Mathf.Rad2Deg;
                float bodyYaw = Mathf.Clamp(Mathf.DeltaAngle(initialYaw, sourceYaw), -45f, 45f);
                torso.rotation = model.transform.rotation * Quaternion.Euler(0f, bodyYaw, 0f) *
                    Quaternion.Inverse(model.transform.rotation) * torso.rotation;
            }

            // Use each character's own shoulder and arm lengths, not the source
            // mannequin's root translation. SolveJoint clamps unreachable wrists.
            Vector3 leftOrigin = model.transform.InverseTransformPoint(leftArm.position);
            Vector3 rightOrigin = model.transform.InverseTransformPoint(rightArm.position);
            Vector3 leftTarget = leftOrigin + (lHand - lShoulder);
            Vector3 rightTarget = rightOrigin + (rHand - rShoulder);
            if(player!=null && player.IsProne && heldEquipmentKind==PrototypeHeldEquipment.Throwable)
            {
                float floor=model.transform.InverseTransformPoint(new Vector3(transform.position.x,PrototypeWorldVisual.InfantrySurfaceAt(transform.position.x,transform.position.z)+.18f,transform.position.z)).y;
                leftTarget.y=Mathf.Max(leftTarget.y,floor);rightTarget.y=Mathf.Max(rightTarget.y,floor);
            }

            if (heldEquipmentKind == PrototypeHeldEquipment.Launcher ||
                heldEquipmentKind == PrototypeHeldEquipment.AntiAirLauncher)
            {
                // Place the launcher from the source right-hand path and then
                // solve the arm against the actual grip on the game's prop.
                // Using independent sampled wrists leaves both hands floating.
                Transform prop = heldEquipment.transform;
                Vector3 rightSocket = prop.TransformPoint(new Vector3(0f, -.20f, .02f));
                Vector3 rightWorld = model.transform.TransformPoint(rightTarget);
                Vector3 delta = rightWorld - rightSocket;
                weaponMount.position += delta;
                // Keep both fixed sockets inside the character's usable arm
                // range. A max-only reach clamp had left one elbow almost
                // locked and the other folded beyond 140 degrees.
                float maxReach = Mathf.Sqrt(UpperArmLength * UpperArmLength + ForearmLength * ForearmLength +
                    2f * UpperArmLength * ForearmLength * Mathf.Cos(45f * Mathf.Deg2Rad));
                float minReach = Mathf.Sqrt(UpperArmLength * UpperArmLength + ForearmLength * ForearmLength +
                    2f * UpperArmLength * ForearmLength * Mathf.Cos(105f * Mathf.Deg2Rad));
                for (int pass = 0; pass < 8; pass++)
                {
                    Vector3 rightModel = model.transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0f, -.20f, .02f)));
                    weaponMount.localPosition += TacticalReachCorrection(rightOrigin, rightModel, minReach, maxReach);
                    if (!action.Contains("Reload"))
                    {
                        Vector3 leftModel = model.transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0f, -.15f, .34f)));
                        weaponMount.localPosition += TacticalReachCorrection(leftOrigin, leftModel, minReach, maxReach);
                    }
                }
                rightTarget = model.transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0f, -.20f, .02f)));
                if (!action.Contains("Reload"))
                    leftTarget = model.transform.InverseTransformPoint(prop.TransformPoint(new Vector3(0f, -.15f, .34f)));
            }
            PoseArm(leftArm, leftElbow, leftHand, leftTarget, lElbow - lShoulder);
            PoseArm(rightArm, rightElbow, rightHand, rightTarget, rElbow - rShoulder);

            if (heldEquipmentKind == PrototypeHeldEquipment.Throwable)
            {
                // Evaluate the relative source wrist pose from the fixed model
                // frame. PoseArm seeds hands from the held prop; that prop was
                // written from the hand on the previous sample. Multiplying
                // the delta into that seed feeds rotation back into itself and
                // makes both wrists spin according to sampling history.
                // Item-specific grip calibration is applied once afterwards
                // by TacticalApplyThrowableContact.
                Quaternion sourceRight = Quaternion.Slerp(a.rightRotation, b.rightRotation, t);
                Quaternion sourceLeft = Quaternion.Slerp(a.leftRotation, b.leftRotation, t);
                TacticalSourceFrame first = mirroredThrow ? MirrorTacticalFrame(clip.frames[0]) : clip.frames[0];
                Quaternion rightDelta = sourceRight * Quaternion.Inverse(first.rightRotation);
                Quaternion leftDelta = sourceLeft * Quaternion.Inverse(first.leftRotation);
                Quaternion basis = model.transform.rotation;
                TacticalOrientThrowForearm(rightElbow,rightHand,first.rightHand-first.rightShoulder,
                    first.rightElbow-first.rightShoulder,rightDelta);
                rightHand.rotation = basis * rightDelta;
                leftHand.rotation = basis * leftDelta;
                artRig.Synchronize();

                // The driver is at the wrist, not the palm. Knuckle and thumb
                // bones provide a diagnostic starting point for grip alignment.
                if (artRig.Fingers != null && artRig.Fingers.Length > 1 &&
                    artRig.Thumbs != null && artRig.Thumbs.Length > 1)
                {
                    Vector3 palm = Vector3.Lerp(artRig.Fingers[1].position, artRig.Thumbs[1].position, .5f);
                    heldEquipment.transform.position = palm;
                }
                else heldEquipment.transform.position = rightHand.position;
                return true;
            }
            artRig.Synchronize();
            return true;
        }

        private void TacticalOrientThrowForearm(Transform elbow, Transform hand,
            Vector3 firstTarget, Vector3 firstPole, Quaternion sourceDelta)
        {
            Vector3 firstElbow=SolveJoint(Vector3.zero,firstTarget,UpperArmLength,ForearmLength,firstPole,-1f,out Vector3 firstWrist);
            Vector3 forearm=hand.position-elbow.position;
            // A fresh FromToRotation(down, boneDirection) has an arbitrary
            // roll near an overhead, antiparallel direction. Anchor the throwing
            // forearm to the source orientation before aligning its length axis.
            // Keep humeral roll independent of wrist pronation and preserve
            // the already solved shoulder/elbow/wrist path.
            Quaternion forearmReference=model.transform.rotation*sourceDelta*Quaternion.FromToRotation(Vector3.down,firstWrist-firstElbow);
            elbow.rotation=Quaternion.FromToRotation(forearmReference*Vector3.down,forearm)*forearmReference;
        }

        private static Vector3 TacticalReachCorrection(Vector3 shoulder, Vector3 contact, float minReach, float maxReach)
        {
            Vector3 d = contact - shoulder;
            float length = d.magnitude;
            Vector3 direction = length > .0001f ? d / length : Vector3.forward;
            float target = Mathf.Clamp(length, minReach, maxReach);
            return direction * (target - length);
        }

        private static Vector3 MirrorTacticalVector(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        private static Quaternion MirrorTacticalRotation(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

        private static TacticalSourceFrame MirrorTacticalFrame(TacticalSourceFrame f) => new TacticalSourceFrame {
            hips = MirrorTacticalVector(f.hips), chest = MirrorTacticalVector(f.chest), head = MirrorTacticalVector(f.head),
            leftHip = MirrorTacticalVector(f.rightHip), leftKnee = MirrorTacticalVector(f.rightKnee),
            rightHip = MirrorTacticalVector(f.leftHip), rightKnee = MirrorTacticalVector(f.leftKnee),
            leftShoulder = MirrorTacticalVector(f.rightShoulder), leftElbow = MirrorTacticalVector(f.rightElbow),
            leftHand = MirrorTacticalVector(f.rightHand), leftRotation = MirrorTacticalRotation(f.rightRotation),
            rightShoulder = MirrorTacticalVector(f.leftShoulder), rightElbow = MirrorTacticalVector(f.leftElbow),
            rightHand = MirrorTacticalVector(f.leftHand), rightRotation = MirrorTacticalRotation(f.leftRotation)
        };

    }
}
