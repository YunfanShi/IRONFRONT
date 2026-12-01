using System;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeSoldierArtRig
    {
        // The semantic hand and forearm drivers have different import offsets.
        // Their common Vector3.down is NOT a shared anatomical wrist axis.
        // Read immutable mesh bind frames, never the previous animation sample.
        public const float ViewWristBendLimit = 30f;
        private sealed class WristFrame
        {
            public Quaternion ForearmInHand;
            public Vector3 ForearmAxis, UpperAxis;
        }
        private readonly WristFrame[] wristFrames = new WristFrame[2];

        private WristFrame Wrist(bool left)
        {
            int side=left?0:1;
            if(wristFrames[side]!=null)return wristFrames[side];
            int ui=left?3:4,ei=left?5:6,hi=left?7:8;
            foreach(var skin in Arms)
            {
                if(skin==null || skin.sharedMesh==null)continue;
                int u=Array.IndexOf(skin.bones,Bindings[ui].Bone);
                int e=Array.IndexOf(skin.bones,Bindings[ei].Bone);
                int h=Array.IndexOf(skin.bones,Bindings[hi].Bone);
                if(u<0 || e<0 || h<0)continue;
                var binds=skin.sharedMesh.bindposes;
                Matrix4x4 upper=binds[u].inverse,forearm=binds[e].inverse,hand=binds[h].inverse;
                Vector3 up=upper.MultiplyPoint3x4(Vector3.zero),ep=forearm.MultiplyPoint3x4(Vector3.zero),hp=hand.MultiplyPoint3x4(Vector3.zero);
                return wristFrames[side]=new WristFrame {
                    ForearmInHand=Quaternion.Inverse(hand.rotation)*forearm.rotation,
                    ForearmAxis=Quaternion.Inverse(forearm.rotation)*(hp-ep).normalized,
                    UpperAxis=Quaternion.Inverse(upper.rotation)*(ep-up).normalized
                };
            }
            throw new InvalidOperationException("First-person arm has no wrist bind frame: "+name);
        }

        public Quaternion NeutralViewHand(bool left,Quaternion forearmDriver)
        {
            return forearmDriver*Bindings[left?5:6].RotationOffset*
                Quaternion.Inverse(Wrist(left).ForearmInHand)*Quaternion.Inverse(Bindings[left?7:8].RotationOffset);
        }

        // The held palm stays at its authored contact. Camera-only shoulders
        // absorb the reach correction, preserving both limb lengths. Forearm
        // roll follows the neutral wrist frame, eliminating axial skin collapse.
        public void ConstrainViewWrist(bool left,Transform upper,Transform forearm,Transform hand)
        {
            SolveViewWrist(left,upper,forearm,hand,true);
        }

        private void ConstrainViewWrist(bool left)
        {
            SolveViewWrist(left,Bindings[left?3:4].Bone,Bindings[left?5:6].Bone,Bindings[left?7:8].Bone,false);
        }

        private void SolveViewWrist(bool left,Transform upper,Transform forearm,Transform hand,bool semantic)
        {
            var frame=Wrist(left);
            Quaternion uOffset=semantic?Bindings[left?3:4].RotationOffset:Quaternion.identity;
            Quaternion eOffset=semantic?Bindings[left?5:6].RotationOffset:Quaternion.identity;
            Quaternion hOffset=semantic?Bindings[left?7:8].RotationOffset:Quaternion.identity;
            Vector3 wrist=hand.position,oldElbow=forearm.position,shoulder=upper.position;
            Quaternion handRotation=hand.rotation,upperRotation=upper.rotation*uOffset;
            float lowerLength=Vector3.Distance(wrist,oldElbow),upperLength=Vector3.Distance(shoulder,oldElbow);
            Quaternion neutralForearm=handRotation*hOffset*frame.ForearmInHand;
            Vector3 neutralAxis=neutralForearm*frame.ForearmAxis;
            Vector3 requested=(wrist-oldElbow).normalized;
            // At the antipodal pole there is no unique bend direction. Fade
            // toward a straight wrist there instead of flipping around the cone.
            float cone=ViewWristBendLimit*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-1f,-.5f,Vector3.Dot(neutralAxis,requested)));
            Vector3 direction=Vector3.RotateTowards(neutralAxis,requested,cone*Mathf.Deg2Rad,0f).normalized;
            Vector3 elbow=wrist-direction*lowerLength;
            Vector3 shoulderDirection=(shoulder-elbow).normalized;
            if(shoulderDirection.sqrMagnitude<.5f)shoulderDirection=-(upperRotation*frame.UpperAxis);
            shoulder=elbow+shoulderDirection*upperLength;
            upperRotation=Quaternion.FromToRotation(upperRotation*frame.UpperAxis,elbow-shoulder)*upperRotation;
            Quaternion elbowRotation=Quaternion.FromToRotation(neutralAxis,direction)*neutralForearm;
            // Parent-to-child writes must finish with the original world palm.
            upper.SetPositionAndRotation(shoulder,upperRotation*Quaternion.Inverse(uOffset));
            forearm.SetPositionAndRotation(elbow,elbowRotation*Quaternion.Inverse(eOffset));
            hand.SetPositionAndRotation(wrist,handRotation);
        }
    }
}
