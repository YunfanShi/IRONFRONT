using System;
using System.IO;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeSoldierVisual
    {
        [Serializable] private sealed class TacticalContactLibrary { public TacticalContactPose[] poses; }
        [Serializable] private sealed class TacticalContactPose
        {
            public string item;
            public Vector3 wristEuler;
            public Vector3 propOffset;
            public Vector3 readyOffset;
            public Vector3 storedOffset;
            public Vector3 storedEuler;
            public float sideClearance;
            public float sideHeightOffset;
            public float propScale;
            public Vector3 propAxisScale=Vector3.one;
            public float wristStraighten;
            public TacticalHandContact left, right;
        }
        [Serializable] private sealed class TacticalHandContact
        {
            public Vector3 contact, euler, palmOffset, pole;
            public Vector3 restOffset;
            public Vector3 restPole;
            public Vector3 approachOffset;
            public float approachEnd=1f;
            public Vector3 sidePole;
            public float approachClearance = .10f;
            public float forearmRoll = .35f;
            public float upperArmRoll;
            public float curl = 55f;
            public float distalCurl;
            public Vector4 distalOffsets;
            public Vector3 thumb;
            public float thumbOpposition;
            public float thumbOpenOpposition;
            public float thumbLatchStart;
        }
        private static TacticalContactLibrary tacticalContacts;
        private static bool tacticalContactsLoaded;
        public Vector2 TacticalContactError { get; private set; }

        private TacticalContactPose TacticalContactFor(string item)
        {
            if (!tacticalContactsLoaded)
            {
                tacticalContactsLoaded = true;
                var resource = Resources.Load<TextAsset>("Animation/TacticalHandContacts");
                string json = resource != null ? resource.text : null;
                if (json != null)
                {
                    tacticalContacts = JsonUtility.FromJson<TacticalContactLibrary>(json);
                }
            }
            return tacticalContacts?.poses == null ? null : Array.Find(tacticalContacts.poses, p => p.item == item);
        }

        // The grip anchor is on the palm pad or curled finger hook, independent
        // of the knuckle/thumb bone origins. Its complete frame stays locked
        // to the prop during a grasp; finger closing is applied after Sync.
        private float TacticalPoseContact(bool left, Transform prop, TacticalHandContact pose,
            Vector3 rest, float weight, float openClearance = 0f, Vector3? localContact = null)
        {
            Transform hand = left ? leftHand : rightHand;
            Transform shoulder = left ? leftArm : rightArm, elbow = left ? leftElbow : rightElbow;
            Quaternion grip = prop.rotation * Quaternion.Euler(pose.euler);
            Quaternion relaxed = model.transform.rotation * Quaternion.Euler(0f,left?70f:-70f,0f);
            Quaternion rotation = Quaternion.Slerp(relaxed, grip, weight);
            Vector3 offset = Vector3.Scale(pose.palmOffset, hand.lossyScale);
            Vector3 contact = prop.TransformPoint(localContact ?? pose.contact);
            Vector3 target = model.transform.InverseTransformPoint(contact - grip * offset);
            target += Vector3.up*openClearance;
            target = Vector3.Lerp(rest + pose.restOffset, target, weight);
            // Approach from outside the palm-facing surface before closing;
            // retrace this short arc when returning to the relaxed pose.
            float approachArc=Mathf.Sin(Mathf.PI*Mathf.Clamp01(weight/Mathf.Max(.1f,pose.approachEnd)));
            target += model.transform.InverseTransformVector(grip * Vector3.back) *
                (pose.approachClearance*approachArc);
            target += pose.approachOffset*approachArc;
            Vector3 pole = pose.pole.sqrMagnitude>.0001f ? pose.pole : new Vector3(left ? -.20f : .20f, -.22f, -.08f);
            if(pose.sidePole.sqrMagnitude>.0001f)
            {
                float front=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.10f,.30f,model.transform.InverseTransformPoint(prop.position).z));
                pole=Vector3.Lerp(pose.sidePole,pole,front);
            }
            if(pose.restPole.sqrMagnitude>.0001f)pole=Vector3.Lerp(pose.restPole,pole,weight);
            if(player!=null && player.IsFirstPerson)
            {
                // Camera-only shoulder seams can move below the frame, just
                // like the firearm view rig. Preserve both bone lengths while
                // keeping a world-space placement grip reachable through the
                // crouch/camera transition.
                Vector3 worldTarget=model.transform.TransformPoint(target);
                Vector3 reach=worldTarget-shoulder.position;
                float maximum=UpperArmLength+ForearmLength-.01f;
                if(reach.magnitude>maximum)shoulder.position=worldTarget-reach.normalized*maximum;
            }
            PoseArm(shoulder, elbow, hand, target, pole);
            if(pose.upperArmRoll!=0f)
            {
                // Humeral twist changes the armour orientation without moving
                // the solved elbow or wrist. Preserve forearm world rotation.
                Quaternion forearmRotation=elbow.rotation;
                Vector3 upper=(elbow.position-shoulder.position).normalized;
                shoulder.rotation=Quaternion.AngleAxis(pose.upperArmRoll,upper)*shoulder.rotation;
                elbow.rotation=forearmRotation;
            }
            Vector3 forearm = (hand.position-elbow.position).normalized;
            Quaternion alignedRest = Quaternion.FromToRotation(relaxed * Vector3.down, forearm) * relaxed;
            relaxed = Quaternion.Slerp(relaxed, alignedRest, .65f);
            if(player!=null && player.IsFirstPerson)
                relaxed=artRig.NeutralViewHand(left,player.ViewCamera.transform.rotation*Quaternion.Euler(-65f,0f,0f));
            float orient = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.80f,weight));
            rotation = Quaternion.Slerp(relaxed, grip, orient);
            elbow.rotation = Quaternion.Slerp(elbow.rotation,Quaternion.FromToRotation(rotation*Vector3.down,forearm)*rotation,Mathf.Clamp01(pose.forearmRoll));
            hand.rotation = rotation;
            if(player!=null && player.IsFirstPerson)artRig.ConstrainViewWrist(left,shoulder,elbow,hand);
            return Vector3.Distance(hand.position + grip * offset, contact);
        }

        private void TacticalCurlContact(int side, TacticalHandContact pose, float weight, float thumbWeight = -1f, float contactWeight = -1f)
        {
            TacticalPrepareFingerSegments();
            // Both driver frames have the palm on +Z (blue hand plate on -Z).
            // The imported bone bases are mirrored: left flex is positive,
            // right flex is negative around these measured hinge lines.
            Vector3 axis = side == 0 ? new Vector3(.096511f,.027319f,-.994957f) : new Vector3(-.109828f,.032130f,-.993431f);
            float direction = side==0?1f:-1f;
            artRig.Fingers[side].localRotation = artRig.FingerRest[side] * Quaternion.AngleAxis(direction*Mathf.Lerp(8f,Mathf.Abs(pose.curl),weight),axis.normalized);
            if(tacticalDistalFingers[side]!=null)
                tacticalDistalFingers[side].localRotation=Quaternion.AngleAxis(direction*Mathf.Lerp(4f,Mathf.Abs(pose.distalCurl),weight),axis.normalized);
            if(tacticalDigitTips!=null)
                for(int digit=0;digit<4;digit++)if(tacticalDigitTips[side,digit]!=null)
                    tacticalDigitTips[side,digit].localRotation=Quaternion.AngleAxis(direction*pose.distalOffsets[digit]*weight,axis.normalized);
            float thumb = thumbWeight < 0f ? weight : thumbWeight;
            artRig.Thumbs[side].localRotation = artRig.ThumbRest[side] * Quaternion.Euler(pose.thumb * thumb);
            Transform hand = side == 0 ? leftHand : rightHand;
            float opposition=pose.thumbOpposition*thumb;
            if(pose.thumbOpenOpposition!=0f)
            {
                float spread=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.5f,contactWeight<0f?weight:contactWeight));
                opposition=Mathf.Lerp(pose.thumbOpenOpposition,pose.thumbOpposition,thumb)*spread;
            }
            artRig.Thumbs[side].rotation = hand.rotation * Quaternion.AngleAxis(opposition,Vector3.right) * Quaternion.Inverse(hand.rotation) * artRig.Thumbs[side].rotation;
        }

        private bool TacticalApplySupportContacts(string kind, float phase, Transform prop, Vector3 leftRest, Vector3 rightRest)
        {
            var pose = TacticalContactFor(kind);
            if (pose == null || artRig.Fingers.Length < 2 || artRig.Thumbs.Length < 2) return false;
            bool deploy = kind == "Beacon", leftPrimary = kind == "MedicalKit";
            // Contact and finger closure are distinct from load transfer. The
            // prop remains on the pickup stand until both are complete.
            float reach = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.02f,.12f,phase));
            float release = 1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(deploy?.77f:.95f,deploy?.90f:1f,phase));
            float closing = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.12f,.19f,phase));
            float opening = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(deploy?.67f:.88f,deploy?.74f:.94f,phase));
            float support = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.30f,.45f,phase));
            float auxiliaryOpen = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(deploy?.49f:.64f,deploy?.54f:.69f,phase));
            support *= 1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(deploy?.55f:.70f,deploy?.62f:.77f,phase));
            float lw = reach * release * (leftPrimary ? 1f : support);
            float rw = reach * release * (leftPrimary ? support : 1f);
            float grasp = closing*(1f-opening);
            float unhook = Mathf.SmoothStep(0f,1f,1f-grasp);
            float le = TacticalPoseContact(true,prop,pose.left,leftRest,lw,leftPrimary?.045f*unhook:0f);
            float re = TacticalPoseContact(false,prop,pose.right,rightRest,rw,leftPrimary?0f:.045f*unhook);
            artRig.Synchronize();
            float auxiliary = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.30f,.45f,phase))*(1f-auxiliaryOpen);
            // Open fully while the wrist is still at its contact frame; only
            // then lift the palm away. Do not derive curl from withdrawal IK.
            TacticalCurlContact(0,pose.left,leftPrimary?grasp:auxiliary,leftPrimary?Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.35f,1f,grasp)):-1f,lw);
            TacticalCurlContact(1,pose.right,leftPrimary?auxiliary:grasp,leftPrimary?-1f:Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.35f,1f,grasp)),rw);
            TacticalPrimaryGrasp = grasp;
            TacticalPrimaryContact = reach*release;
            TacticalContactError = new Vector2(le,re);
            TacticalSupportPrimaryPalmError = leftPrimary ? le : re;
            return true;
        }

        public bool TacticalApplyLauncherContacts(string kind)
        {
            var pose = TacticalContactFor(kind);
            if (pose == null || heldEquipment == null) return true;
            weaponMount.position += model.transform.TransformVector(pose.propOffset);
            var launcherArt = heldEquipment.GetComponent<PrototypeLauncherArt>();
            float le = TacticalPoseContact(true,heldEquipment.transform,pose.left,Vector3.zero,1f,
                localContact: launcherArt != null ? launcherArt.PalmContact(true) : (Vector3?)null);
            float re = TacticalPoseContact(false,heldEquipment.transform,pose.right,Vector3.zero,1f,
                localContact: launcherArt != null ? launcherArt.PalmContact(false) : (Vector3?)null);
            artRig.Synchronize();
            TacticalCurlContact(0,pose.left,1f);
            TacticalCurlContact(1,pose.right,1f);
            TacticalContactError = new Vector2(le,re);
            return true;
        }

        public bool TacticalApplyThrowableContact(string kind, float phase, float releasePhase)
        {
            var pose = TacticalContactFor(kind);
            if (pose == null || heldEquipment == null) return true;
            SizeThrowable(pose);
            rightHand.rotation *= Quaternion.Euler(pose.wristEuler);
            // Retain the authored palm roll while distributing the sharp
            // wrist kink along the forearm. A zero blend preserves old probes.
            Vector3 forearm = (rightHand.position-rightElbow.position).normalized;
            Quaternion straight = Quaternion.FromToRotation(rightHand.rotation*Vector3.down,forearm)*rightHand.rotation;
            Quaternion wrist=Quaternion.Slerp(rightHand.rotation,straight,Mathf.Clamp01(pose.wristStraighten));
            bool view=player!=null && player.IsFirstPerson;
            // In camera space the anatomical solver below handles wrist bend.
            // Blending toward a generic down-axis frame crosses a 180-degree
            // quaternion branch during overhead throws and flips the palm.
            if(view)wrist=rightHand.rotation;
            if(!view && pose.wristStraighten>0f)
                rightElbow.rotation=Quaternion.Slerp(rightElbow.rotation,
                    Quaternion.FromToRotation(wrist*Vector3.down,forearm)*wrist,
                    Mathf.Clamp01(pose.right.forearmRoll));
            // The wrist is a child of the elbow: write its world-space target
            // after distributing forearm roll, so it is not rotated twice.
            rightHand.rotation=wrist;
            if(view)
            {
                artRig.ConstrainViewWrist(false,rightArm,rightElbow,rightHand);
                leftHand.rotation=artRig.NeutralViewHand(true,player.ViewCamera.transform.rotation*Quaternion.Euler(-65f,0f,0f));
                artRig.ConstrainViewWrist(true,leftArm,leftElbow,leftHand);
            }
            AttachThrowableAndPoseFingers(pose,phase,releasePhase,pose.right.contact,Quaternion.Euler(pose.right.euler),0f);
            return true;
        }

        private void SizeThrowable(TacticalContactPose pose)
        {
            Transform prop = heldEquipment.transform;
            if (pose.propScale > 0f)
            {
                Vector3 scale = prop.parent.lossyScale;
                prop.localScale = Vector3.Scale(pose.propAxisScale,new Vector3(pose.propScale/scale.x,pose.propScale/scale.y,pose.propScale/scale.z));
            }
        }

        private void AttachThrowableAndPoseFingers(TacticalContactPose pose, float phase, float releasePhase,
            Vector3 centerInPalm, Quaternion grip, float freeHandCurl)
        {
            artRig.Synchronize();
            heldEquipment.transform.SetPositionAndRotation(rightHand.TransformPoint(centerInPalm),
                rightHand.rotation * grip);
            // Keep the calibrated grasp through the last attached sample.
            // Opening earlier swept the thumb through the now correctly sized
            // body. Unfurl as the released prop starts moving out of the palm.
            float opening = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(releasePhase+.015f,releasePhase+.115f,phase));
            TacticalCurlContact(1,pose.right,1f-opening);
            TacticalCurlContact(0,pose.left,freeHandCurl);
        }

    }
}
