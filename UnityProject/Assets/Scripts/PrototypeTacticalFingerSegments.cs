using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeSoldierVisual
    {
        private Transform[] tacticalDistalFingers;
        private Transform[,] tacticalDigitTips;
        private PrototypeSoldierArtRig tacticalSegmentRig;
        private readonly List<Mesh> tacticalHandMeshes = new List<Mesh>();
        private readonly Dictionary<SkinnedMeshRenderer,Mesh> tacticalSkins = new Dictionary<SkinnedMeshRenderer,Mesh>();
        private void OnDestroy()
        { foreach(var mesh in tacticalHandMeshes)if(mesh!=null)Destroy(mesh); }

        // This tactical rig clones the skin before adding a second
        // hinge to the legacy four-finger row. Source meshes and firearm rigs
        // retain their original weights. The pivot is measured in bind space.
        private void TacticalPrepareFingerSegments()
        {
            if (artRig == null) return;
            // ApplyLoadout recreates the character skin. A cached array from
            // the previous soldier is non-null even after its bones disappear;
            // reusing it silently left every later prop with rigid fingers.
            if(tacticalSegmentRig!=artRig)
            {
                foreach(var old in tacticalHandMeshes)if(old!=null)Destroy(old);
                tacticalHandMeshes.Clear();tacticalSkins.Clear();tacticalDistalFingers=null;
                tacticalSegmentRig=artRig;
            }
            if(tacticalDistalFingers!=null)
            {
                foreach(var entry in tacticalSkins)if(entry.Key!=null)entry.Key.sharedMesh=entry.Value;
                return;
            }
            tacticalDistalFingers = new Transform[2];
            tacticalDigitTips = new Transform[2,4];
            var pivots = new Vector3[2];
            for (int side=0;side<2;side++)
            {
                var skin = TacticalHandSkin(side==1);
                if (skin == null) continue;
                Mesh mesh=skin.sharedMesh;
                int bone=Array.IndexOf(skin.bones,artRig.Fingers[side]);
                if (bone<0) continue;
                var vertices=mesh.vertices;var weights=mesh.boneWeights;
                Vector3 mean=Vector3.zero;float total=0f;
                for(int i=0;i<vertices.Length;i++)
                {
                    float w=TacticalBoneWeight(weights[i],bone);
                    if(w<.9f)continue;
                    mean+=mesh.bindposes[bone].MultiplyPoint3x4(vertices[i])*w;total+=w;
                }
                if(total<1f)continue;
                Vector3 direction=(mean/total).normalized;float length=0f;
                for(int i=0;i<vertices.Length;i++)
                    if(TacticalBoneWeight(weights[i],bone)>.9f)
                        length=Mathf.Max(length,Vector3.Dot(mesh.bindposes[bone].MultiplyPoint3x4(vertices[i]),direction));
                pivots[side]=direction*length*.48f;
                var joint=new GameObject(side==0?"Tactical left distal fingers":"Tactical right distal fingers").transform;
                joint.SetParent(artRig.Fingers[side],false);joint.localPosition=pivots[side];
                tacticalDistalFingers[side]=joint;
                for(int digit=0;digit<4;digit++)
                {
                    var tip=new GameObject("Tactical distal digit "+side+" "+digit).transform;
                    tip.SetParent(joint,false);tacticalDigitTips[side,digit]=tip;
                }
            }
            foreach(var skin in artRig.Arms)
            {
                if(skin==null || skin.sharedMesh==null)continue;
                Mesh original=skin.sharedMesh;var sourceBones=skin.bones;
                var bones=new List<Transform>(sourceBones);var bind=new List<Matrix4x4>(original.bindposes);
                var weights=original.boneWeights;var vertices=original.vertices;
                bool changed=false;
                for(int side=0;side<2;side++)
                {
                    int finger=Array.IndexOf(sourceBones,artRig.Fingers[side]);
                    if(finger<0 || tacticalDistalFingers[side]==null)continue;
                    int distal=bones.Count;bones.Add(tacticalDistalFingers[side]);
                    bind.Add(Matrix4x4.Translate(-pivots[side])*original.bindposes[finger]);
                    int firstTip=bones.Count;
                    for(int digit=0;digit<4;digit++)
                    { bones.Add(tacticalDigitTips[side,digit]);bind.Add(bind[distal]); }
                    Vector3 rowAxis=(side==0?new Vector3(.096511f,.027319f,-.994957f):new Vector3(-.109828f,.032130f,-.993431f)).normalized;
                    float rowMin=float.PositiveInfinity,rowMax=float.NegativeInfinity;
                    for(int i=0;i<vertices.Length;i++)if(TacticalBoneWeight(weights[i],finger)>.9f)
                    {
                        float across=Vector3.Dot(original.bindposes[finger].MultiplyPoint3x4(vertices[i]),rowAxis);
                        rowMin=Mathf.Min(rowMin,across);rowMax=Mathf.Max(rowMax,across);
                    }
                    Vector3 direction=pivots[side].normalized;float hinge=pivots[side].magnitude;
                    for(int i=0;i<vertices.Length;i++)
                    {
                        float w=TacticalBoneWeight(weights[i],finger);
                        if(w<.001f)continue;
                        float along=Vector3.Dot(original.bindposes[finger].MultiplyPoint3x4(vertices[i]),direction);
                        float bend=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(hinge*.82f,hinge*1.30f,along));
                        if(bend<=0f)continue;
                        var influence=new List<(int bone,float weight)>();
                        BoneWeight old=weights[i];
                        int[] ids={old.boneIndex0,old.boneIndex1,old.boneIndex2,old.boneIndex3};
                        float[] ws={old.weight0,old.weight1,old.weight2,old.weight3};
                        for(int j=0;j<4;j++)if(ws[j]>.00001f)influence.Add((ids[j],ws[j]*(ids[j]==finger?1f-bend:1f)));
                        float lateral=Vector3.Dot(original.bindposes[finger].MultiplyPoint3x4(vertices[i]),rowAxis);
                        int digitIndex=Mathf.Clamp(Mathf.FloorToInt(Mathf.InverseLerp(rowMin,rowMax,lateral)*4f),0,3);
                        // All tips share the old hinge until an explicit digit
                        // offset is authored, preserving existing deformation.
                        influence.Add((firstTip+digitIndex,w*bend));influence.Sort((a,b)=>b.weight.CompareTo(a.weight));
                        float sum=0f;for(int j=0;j<Mathf.Min(4,influence.Count);j++)sum+=influence[j].weight;
                        while(influence.Count<4)influence.Add((0,0f));
                        weights[i]=new BoneWeight {boneIndex0=influence[0].bone,weight0=influence[0].weight/sum,
                            boneIndex1=influence[1].bone,weight1=influence[1].weight/sum,
                            boneIndex2=influence[2].bone,weight2=influence[2].weight/sum,
                            boneIndex3=influence[3].bone,weight3=influence[3].weight/sum};
                        changed=true;
                    }
                }
                if(!changed)continue;
                Mesh copy=Instantiate(original);copy.name=original.name+" tactical finger segments";
                tacticalHandMeshes.Add(copy);tacticalSkins[skin]=copy;
                copy.bindposes=bind.ToArray();copy.boneWeights=weights;skin.bones=bones.ToArray();skin.sharedMesh=copy;
            }
        }

        private static float TacticalBoneWeight(BoneWeight w,int bone) =>
            (w.boneIndex0==bone?w.weight0:0f)+(w.boneIndex1==bone?w.weight1:0f)+
            (w.boneIndex2==bone?w.weight2:0f)+(w.boneIndex3==bone?w.weight3:0f);

    }
}
