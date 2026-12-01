using UnityEngine;

namespace Ironfront.UnityPrototype
{
    // Cosmetic weapon articulation. Ammo, timings and ballistics stay in the kit.
    public sealed class PrototypeWeaponArtRig : MonoBehaviour
    {
        public Transform RightGrip, LeftGrip, Muzzle, Sight, Magazine, ChargingHandle, Bolt;
        public Transform MagazineGrip, ChargingGrip;
        public Vector3 HipPosition = new Vector3(.25f, -.23f, .60f);
        public Quaternion LeftHandRotation = Quaternion.Euler(0f, 0f, 75f);
        public Vector3 MagazineTravel = new Vector3(-.035f, -.30f, -.055f);
        public float ChargingTravel = .095f, BoltTravel = .075f, EyeRelief = .45f;
        public bool CycleHandleOnShot;
        public bool UsesScope;
        public bool ScopeViewActive { get; private set; }
        Renderer[] scopedRenderers;
        bool[] scopedEnabled;
        static Texture2D scopeMask;
        Vector3 magazineHome, chargingHome, boltHome, leftHome, rightContactLocal;
        Quaternion magazineRotation;
        PrototypeSoldierArtRig viewArms;
        bool initialized;
        bool gripsCalibrated;
        bool handCandidate;
        bool pistolCandidate;
        PrototypeSoldierPackMotion packMotion;
        Quaternion rightGripHomeRotation;
        Vector3 packLeftHome, packMagazineContact, packMagazineHome;
        Quaternion packMagazineRotation, oldMagazineOffsetRotation, newMagazineOffsetRotation;
        Vector3 oldMagazineOffset, newMagazineOffset;
        Vector3 pistolInsertionOffset;
        Quaternion pistolInsertionRotation;
        Quaternion legacyLeftBasis, legacyReloadBasis, legacyRightBasis, legacyLeftHoldAdjustment, legacyRightThumbAlign;
        Vector3 legacyHoldOffset;
        const float PistolInsertPhase = 38f / 51f;
        readonly float[] packContactPhases = { 0f, 7f/51f, 37f/51f, 1f };
        Vector3[] packContactOffsets;
        float packWeight;
        public bool UsesSoldierPack => packMotion != null && packMotion.Valid;
        public string SourceAction => UsesSoldierPack ? (ReloadActive ? packMotion.Reload.sourceAction : packMotion.Hold.sourceAction) : "";
        bool longGunReload;
        private float handlingWeight;
        internal void BraceViewHand(Transform eye, float brace, float crate, Vector3 crateHand, Vector3 crateRight, float supply, Vector3 supplyPoint)
        {
            float weight = Mathf.Max(Mathf.Max(brace, crate), supply);
            if (viewArms == null || weight <= 0f) return;
            Vector3 target = crate > brace ? crateHand : eye.TransformPoint(new Vector3(-.25f,-.39f,.46f));
            if (supply > brace && supply > crate) target = supplyPoint;
            viewArms.PoseWeaponViewArms(Vector3.Lerp(RightGrip.position, crateRight, crate), Vector3.Lerp(SupportPosition,target,weight),
                Quaternion.Slerp(RightGrip.rotation, eye.rotation * Quaternion.Euler(52f, 5f, 70f), crate), Quaternion.Slerp(SupportRotation,eye.rotation*Quaternion.Euler(66f,-7f,-70f),weight));
        }
        private Renderer[] carriedViews;
        private bool carryingCase;
        internal void SetCarryingCase(bool carry)
        {
            if (carry == carryingCase || viewArms == null) return;
            carryingCase = carry;
            if (carriedViews == null)
                carriedViews = System.Array.FindAll(GetComponentsInChildren<Renderer>(true),
                    renderer => !renderer.transform.IsChildOf(viewArms.transform));
            foreach (Renderer part in carriedViews) part.forceRenderingOff = carry;
        }
        Vector3 magazineContact, knucklesFromWrist, rightWristHome;
        Transform freshMagazine;
        Renderer[] magazineRenderers;
        public float SupportGrasp { get; private set; } = .85f;
        public float SupportPinch { get; private set; }
        public bool UsesHandCandidate => handCandidate;
        public bool UsesLegacySourceHands => viewArms != null && viewArms.UsesLegacySourceHands;
        public Vector3 ReloadViewPosition => pistolCandidate ? new Vector3(.12f,.035f,.54f) : new Vector3(.17f,-.015f,.66f);
        public Quaternion ReloadViewRotation => pistolCandidate ? Quaternion.Euler(-6f,-32f,-22f) : Quaternion.Euler(-8f,-22f,-18f);
        public float ReloadPoseWeight(float p) => Ease(p,0,.16f)*(1f-Ease(p,.90f,1f));
        Vector3 supportLocal;
        Quaternion supportLocalRotation;
        public Vector3 RightContactPosition => gripsCalibrated ? transform.TransformPoint(rightContactLocal) : RightGrip.position;
        public Vector3 SupportPosition => transform.TransformPoint(supportLocal);
        public Quaternion SupportRotation => transform.rotation * supportLocalRotation;
        public bool ReloadActive { get; private set; }
        public float VisualScale { get; private set; } = 1f;

        void Awake() => Initialize();
        void Initialize()
        {
            if (initialized || Magazine == null) return;
            magazineHome = Magazine.localPosition; magazineRotation = Magazine.localRotation;
            chargingHome = ChargingHandle.localPosition; boltHome = Bolt.localPosition;
            leftHome = LeftGrip.localPosition; initialized = true;
            SetPresentation(false, 0f, 100f);
        }
        public static PrototypeWeaponArtRig Create(Transform parent, PrototypeWeaponId id,
            bool firstPerson, PrototypeTeam team, IF27Attachments attachments = default)
        {
            string resource = id == PrototypeWeaponId.Carbine ? "IF27" : "Batch2/" + id;
            var prefab = Resources.Load<GameObject>("Weapons/" + resource + (firstPerson ? "View" : "World"));
            if (prefab == null) return null;
            var rig = Instantiate(prefab, parent, false).GetComponent<PrototypeWeaponArtRig>();
            rig.Initialize();
            rig.handCandidate = firstPerson && id == PrototypeWeaponId.Pistol;
            rig.pistolCandidate = id == PrototypeWeaponId.Pistol;
            rig.ResizeWeapon(id == PrototypeWeaponId.Pistol ? 1.55f : 1.15f);
            rig.CalibrateWristTargets(id);
            if (id == PrototypeWeaponId.Carbine && attachments.Count != 0)
            {
                attachments.Dress(rig);
                rig.leftHome = rig.LeftGrip.localPosition;
            }
            if (firstPerson)
            {
                rig.viewArms = PrototypeSoldierArtRig.CreateWeaponViewArms(rig.transform, team,
                    rig.handCandidate && !rig.pistolCandidate, rig.pistolCandidate);
                rig.freshMagazine = Instantiate(rig.Magazine.gameObject, rig.Magazine.parent, false).transform;
                rig.freshMagazine.name = "Fresh reload magazine";
                rig.freshMagazine.gameObject.SetActive(false);
                rig.magazineRenderers = rig.Magazine.GetComponentsInChildren<Renderer>(true);
                if (rig.handCandidate) rig.InitializePackMotion();
            }
            if (!rig.pistolCandidate) rig.BindLongGunReload(id);
            rig.SetPresentation(false, 0, 100);
            return rig;
        }

        void BindLongGunReload(PrototypeWeaponId id)
        {
            longGunReload = true;
            handlingWeight = id switch
            {
                PrototypeWeaponId.Smg => -.8f, PrototypeWeaponId.Carbine => 0f,
                PrototypeWeaponId.Marksman => .24f, PrototypeWeaponId.BattleRifle => .40f,
                PrototypeWeaponId.Sniper => .60f, PrototypeWeaponId.Lmg => 1f, _ => 0f
            };
            rightWristHome = RightGrip.localPosition;
            var surface = Magazine.GetComponentInChildren<MeshRenderer>();
            if (!surface) surface = Magazine.GetComponentInChildren<MeshRenderer>(true);
            var shape = surface.localBounds;
            Vector3 InMagazine(Vector3 p) => Magazine.InverseTransformPoint(surface.transform.TransformPoint(p));
            var bounds = new Bounds(InMagazine(shape.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                bounds.Encapsulate(InMagazine(shape.center + Vector3.Scale(shape.extents,corner)));
            }
            // Measure the hand-facing side on the authored mesh, including flush magazines and the H60 box.
            magazineContact = id == PrototypeWeaponId.Carbine
                ? bounds.center + new Vector3(-.029f,-.012f,-.029f)
                : bounds.center - Vector3.Scale(bounds.extents,new Vector3(.79f,.44f,.28f));

            if (viewArms != null)
            {
                // Sample the same resting hand used for this first-person skin.
                SetPresentation(false, 0, 100);
                Vector3 offset = viewArms.Fingers[0].position - SupportPosition;
                knucklesFromWrist = Quaternion.Inverse(supportLocalRotation) * transform.InverseTransformVector(offset);
            }
            else
            {
                var soldier = GetComponentInParent<PrototypeSoldierVisual>();
                if (soldier == null || soldier.ArtRig == null) return;
                var hand = soldier.ArtRig.Bindings[7];
                Quaternion wrist = hand.Bone.rotation * Quaternion.Inverse(hand.RotationOffset);
                Vector3 offset = soldier.ArtRig.Fingers[0].position - hand.Bone.position;
                knucklesFromWrist = Quaternion.Inverse(wrist) * offset / transform.lossyScale.x;
            }
        }
        void ResizeWeapon(float scale)
        {
            // Scale the authored prop and all of its sockets together. Arms are
            // instantiated afterwards, outside this node, and keep their size.
            var parts = new Transform[transform.childCount];
            for(int i=0;i<parts.Length;i++)parts[i]=transform.GetChild(i);
            var visual=new GameObject("Weapon visual size").transform;
            visual.SetParent(transform,false);
            foreach(var part in parts)part.SetParent(visual,false);
            visual.localScale=Vector3.one*scale;VisualScale=scale;
            GetComponent<LODGroup>().RecalculateBounds();
        }
        private void CalibrateWristTargets(PrototypeWeaponId id)
        {
            if (gripsCalibrated) return;
            rightContactLocal = transform.InverseTransformPoint(RightGrip.position);
            gripsCalibrated = true;
            bool pistol = id == PrototypeWeaponId.Pistol;
            // Imported anchors describe contact on the prop. The pose solver
            // needs the wrist behind that contact, not the wrist inside it.
            RightGrip.localPosition += new Vector3(.05f, .06f, -.10f)/VisualScale;
            RightGrip.localRotation = Quaternion.Euler(35f, 180f, 0f);
            if (pistol)
            {
                LeftGrip.localPosition = RightGrip.localPosition + new Vector3(-.11f, -.02f, .02f)/VisualScale;
                LeftHandRotation = Quaternion.Euler(35f, 180f, 0f);
            }
            else
            {
                // Keep the support hand on the rear of the longer handguard,
                // within the character's reach after the visual enlargement.
                Vector3 support=LeftGrip.localPosition;support.z/=VisualScale;
                LeftGrip.localPosition = support + new Vector3(-.14f, -.04f, -.035f)/VisualScale;
                LeftHandRotation = Quaternion.AngleAxis(90f,Vector3.forward)*Quaternion.Euler(10f,180f,0f);
            }
            if (pistol && handCandidate)
            {
                // The signed row comes from the actual thumb-side surface. An
                // unsigned finger-row PCA previously inverted the support palm.
                RightGrip.position=transform.TransformPoint(rightContactLocal+new Vector3(.055f,-.01f,-.155f));
                RightGrip.localRotation=Quaternion.Euler(7.354f,99.560f,-96.976f);
                // Turn the palm inward about its knuckles; move the wrist outward,
                // keeping the support contact around the right hand.
                Quaternion oldSupport=Quaternion.AngleAxis(180f,new Vector3(-.02481f,.14925f,.98849f).normalized)*Quaternion.Euler(17.907f,-108.334f,93.246f);
                Quaternion turn=Quaternion.AngleAxis(30f,Vector3.up);
                Vector3 knuckles=new Vector3(-.003829f,.023013f,.152421f);
                LeftGrip.position=transform.TransformPoint(rightContactLocal+new Vector3(-.055f,-.035f,-.205f)+knuckles-turn*knuckles);
                LeftHandRotation=turn*oldSupport;
            }
            leftHome = LeftGrip.localPosition;
            MagazineGrip.localPosition += new Vector3(-.075f, .09f, -.015f)/VisualScale;
            ChargingGrip.localPosition += new Vector3(-.025f, -.015f, -.035f)/VisualScale;
            if (handCandidate && !pistolCandidate)
            {
                RightGrip.position = transform.TransformPoint(rightContactLocal + new Vector3(.075f,.020f,-.088f));
                RightGrip.localRotation = Quaternion.Euler(10f,0f,0f);
                if (pistol)
                {
                    LeftGrip.position = transform.TransformPoint(rightContactLocal + new Vector3(-.085f,-.015f,-.083f));
                    LeftHandRotation = Quaternion.Euler(10f,0f,0f);
                }
                else { LeftHandRotation = Quaternion.LookRotation(Vector3.right,Vector3.forward); LeftGrip.localPosition += new Vector3(.045f,-.01f,0)/VisualScale; }
                MagazineGrip.localPosition += new Vector3(.005f,-.075f,-.085f)/VisualScale;
                ChargingGrip.localPosition += new Vector3(-.095f,.04f,0f)/VisualScale;
                if (pistol)
                {
                    MagazineGrip.localPosition += new Vector3(-.005f,0,-.055f)/VisualScale;
                    ChargingGrip.localPosition += new Vector3(.06f,.055f,.08f)/VisualScale;
                }
                else
                {
                    MagazineGrip.localPosition += new Vector3(-.005f,0,.055f)/VisualScale;
                    ChargingGrip.localPosition += new Vector3(.025f,-.005f,.025f)/VisualScale;
                }
                leftHome = LeftGrip.localPosition;
            }
        }
        public Vector3 AimPosition(float displayScale)
        {
            Vector3 sight = transform.InverseTransformPoint(Sight.position);
            return new Vector3(-sight.x * displayScale, -sight.y * displayScale, EyeRelief - sight.z * displayScale);
        }
        public void SetAiming(bool aiming)
        {
            bool scoped=UsesScope && viewArms!=null && aiming;
            if(scoped==ScopeViewActive)return;
            if (prismRenderer != null)
            {
                if (scoped && prismCamera == null) CreatePrismCamera();
                if (prismCamera != null) prismCamera.enabled = scoped;
                prismRenderer.sharedMaterials = scoped ? prismAimed : prismIdle;
                ScopeViewActive = scoped;
                return;
            }
            if(scoped)
            {
                scopedRenderers=GetComponentsInChildren<Renderer>();scopedEnabled=new bool[scopedRenderers.Length];
                for(int i=0;i<scopedRenderers.Length;i++){scopedEnabled[i]=scopedRenderers[i].enabled;scopedRenderers[i].enabled=false;}
            }
            else if(scopedRenderers!=null)
                for(int i=0;i<scopedRenderers.Length;i++)if(scopedRenderers[i]!=null)scopedRenderers[i].enabled=scopedEnabled[i];
            ScopeViewActive=scoped;
        }
        void OnGUI()
        {
            if(prismRenderer!=null||!ScopeViewActive||Event.current.type!=EventType.Repaint)return;
            // Use the actual aimed camera image and its existing weapon FOV.
            // The magnifying view replaces the reconstructed solid lens, while
            // the authored scope remains visible during hip fire and reloads.
            if(scopeMask==null)
            {
                const int size=512;var pixels=new Color32[size*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                {float d=Vector2.Distance(new Vector2(x+.5f,y+.5f),Vector2.one*256f);pixels[y*size+x]=new Color32(0,0,0,(byte)Mathf.RoundToInt(Mathf.Clamp01(d-232f)*255f));}
                scopeMask=new Texture2D(size,size,TextureFormat.RGBA32,false);scopeMask.SetPixels32(pixels);scopeMask.Apply(false,true);scopeMask.wrapMode=TextureWrapMode.Clamp;
            }
            int depth=GUI.depth;Color color=GUI.color;GUI.depth=100;GUI.color=Color.black;
            float side=Screen.height,left=(Screen.width-side)*.5f,cx=Screen.width*.5f,cy=Screen.height*.5f,r=side*.452f;
            GUI.DrawTexture(new Rect(0,0,Mathf.Max(0,left),Screen.height),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(left+side,0,Mathf.Max(0,left),Screen.height),Texture2D.whiteTexture);
            GUI.color=Color.white;GUI.DrawTexture(new Rect(left,0,side,side),scopeMask);
            GUI.color=Color.black;float line=Mathf.Max(1f,Screen.height/700f);
            GUI.DrawTexture(new Rect(cx-r,cy-line*.5f,r*2,line),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx-line*.5f,cy-r,line,r*2),Texture2D.whiteTexture);
            for(int n=-3;n<=3;n++)if(n!=0)
            {float step=r*.18f*n;GUI.DrawTexture(new Rect(cx+step-line*.5f,cy-4*line,line,8*line),Texture2D.whiteTexture);GUI.DrawTexture(new Rect(cx-4*line,cy+step-line*.5f,8*line,line),Texture2D.whiteTexture);}
            GUI.color=new Color(.8f,.05f,.02f);GUI.DrawTexture(new Rect(cx-line,cy-line,line*2,line*2),Texture2D.whiteTexture);GUI.color=color;GUI.depth=depth;
        }
        Renderer prismRenderer;
        Material[] prismIdle, prismAimed;
        Material prismLens;
        Camera prismCamera;
        RenderTexture prismView;
        const int FirstPersonPrismLayer = 28;
        public void ConfigurePrism(Renderer renderer)
        {
            prismRenderer=renderer;
            prismIdle=renderer.sharedMaterials;
            UsesScope=true;
            EyeRelief=.13f;
        }

        void CreatePrismCamera()
        {
            var main = GetComponentInParent<Camera>();
            var eye = new GameObject("PRISM 02 optical view");
            eye.transform.SetParent(main.transform, false);
            prismCamera = eye.AddComponent<Camera>();
            prismCamera.CopyFrom(main);
            PrototypeMenuPreview.SetLayerRecursively(transform, FirstPersonPrismLayer);
            prismCamera.cullingMask &= ~(1 << FirstPersonPrismLayer);
            prismCamera.depth = main.depth - 1;
            prismView = new RenderTexture(384, 384, 24, RenderTextureFormat.Default)
            {
                name = "PRISM 02 sight picture", wrapMode = TextureWrapMode.Clamp
            };
            prismCamera.targetTexture = prismView;
            prismCamera.aspect = 1f;
            const float captureHeight = .45f;
            prismCamera.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(76f * Mathf.Deg2Rad / 2f) * captureHeight / 2f) * Mathf.Rad2Deg;
            prismLens = new Material(Resources.Load<Shader>("Weapons/Accessories/PrismDisplay"));
            prismLens.SetTexture("_View", prismView);
            prismLens.SetFloat("_CaptureHeight", captureHeight);
            prismAimed = (Material[])prismIdle.Clone();
            for (int i = 0; i < prismIdle.Length; i++)
                if (prismIdle[i].name == "Petrol_blue_lens_coating") prismAimed[i] = prismLens;
        }

        void OnDisable()
        {
            if (prismCamera != null) SetAiming(false);
        }

        void OnDestroy()
        {
            if (prismCamera != null)
            {
                prismCamera.targetTexture = null;
                Destroy(prismCamera.gameObject);
            }
            if (prismView != null) Destroy(prismView);
            if (prismLens != null) Destroy(prismLens);
        }
        static float Ease(float t, float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
        public void SetPresentation(bool reloading, float phase, float shotAge)
        {
            Initialize(); if (!initialized) return;
            if (reloading && ScopeViewActive) SetAiming(false);
            ReloadActive = reloading;
            float p = reloading ? Mathf.Clamp01(phase) : 0f;
            float charge = longGunReload ? 0f : Ease(p,.82f,.88f)*(1f-Ease(p,.90f,.94f));
            float shot = shotAge >= 0 && shotAge < .085f ? Mathf.Sin(shotAge/.085f*Mathf.PI) : 0;
            float cycle = CycleHandleOnShot && !(longGunReload && reloading) && shotAge >= 0 && shotAge < .65f ?
                Ease(shotAge,.10f,.26f)*(1f-Ease(shotAge,.38f,.60f)) : 0f;
            ChargingHandle.localPosition = chargingHome + Vector3.back * (ChargingTravel*Mathf.Max(charge,cycle));
            Bolt.localPosition = boltHome + Vector3.back * (BoltTravel * Mathf.Max(charge,shot));
            if (longGunReload) PresentLongGunMagazine(reloading, p);
            else
            {
                float outAmount = Ease(p,.18f,.40f) * (1f-Ease(p,.52f,.72f));
                Magazine.localPosition = magazineHome + MagazineTravel * outAmount;
                Magazine.localRotation = magazineRotation * Quaternion.Euler(-12f*outAmount,0,-8f*outAmount);
                float magReach=Ease(p,.03f,.17f)*(1f-Ease(p,.73f,.80f));
                float chargeReach=Ease(p,.78f,.82f)*(1f-Ease(p,.94f,1f));
                supportLocal=Vector3.Lerp(transform.InverseTransformPoint(LeftGrip.parent.TransformPoint(leftHome)),transform.InverseTransformPoint(MagazineGrip.position),magReach);
                supportLocal=Vector3.Lerp(supportLocal,transform.InverseTransformPoint(ChargingGrip.position),chargeReach);
                Quaternion magazineWrist=Quaternion.Inverse(transform.rotation)*MagazineGrip.rotation*Quaternion.Euler(10f,180f,0f);
                supportLocalRotation=Quaternion.Slerp(LeftHandRotation,magazineWrist,magReach);
                supportLocalRotation=Quaternion.Slerp(supportLocalRotation,Quaternion.Euler(70f,180f,15f),chargeReach);
                if (handCandidate && !(pistolCandidate && UsesSoldierPack)) PresentHandReload(reloading, p, shot, cycle);
            }
            if(viewArms!=null)
            {
                viewArms.PistolPose = pistolCandidate;
                viewArms.MagazinePoseBlend = reloading ? Ease(p,.08f,.22f)*(1f-Ease(p,.92f,1f)) : 0f;
                viewArms.ChargingPoseBlend = reloading && !longGunReload && !UsesSoldierPack ? Ease(p,.76f,.82f)*(1f-Ease(p,.92f,1f)) : 0f;
                if (longGunReload) viewArms.SupportHandWeight = 1f - SupportGrasp;
                viewArms.LeftGrasp = SupportGrasp;
                viewArms.LeftPinch = SupportPinch;
                viewArms.TriggerRelease = reloading ? Ease(p,0f,.08f)*(1f-Ease(p,.94f,1f)) : 0f;
                ApplyPackMotion(reloading,p,shot);
                viewArms.PoseWeaponViewArms(RightGrip.position,SupportPosition,
                RightGrip.rotation,SupportRotation);
                if (UsesSoldierPack) viewArms.ApplySourceFingers(packMotion.Pose.fingers,packWeight);
            }
        }
        void InitializePackMotion()
        {
            packMotion = new PrototypeSoldierPackMotion(pistolCandidate);
            if (!UsesSoldierPack) return;
            viewArms.CalibrateSourceFingerDirections(packMotion.FingerRestDirections);
            rightGripHomeRotation = RightGrip.localRotation;
            packLeftHome = transform.InverseTransformPoint(LeftGrip.parent.TransformPoint(leftHome));
            packMagazineContact = transform.InverseTransformPoint(MagazineGrip.position);
            packMagazineHome = transform.InverseTransformPoint(Magazine.position);
            packMagazineRotation = Quaternion.Inverse(transform.rotation)*Magazine.rotation;
            packContactOffsets = new Vector3[packContactPhases.Length];
            var targets = new[]{packLeftHome,packMagazineContact,packMagazineContact,packLeftHome};
            Vector3 right=transform.InverseTransformPoint(RightGrip.position);
            if(UsesLegacySourceHands)
            {
                PrototypeSoldierPackMotion.Sample(packMotion.Hold,0f,packMotion.View);
                Vector3 fingerAxis=new Vector3(-.02481f,.14925f,.98849f).normalized;
                Quaternion rawSupport=Quaternion.Euler(17.907f,-108.334f,93.246f);
                Quaternion oldSupport=Quaternion.AngleAxis(180f,fingerAxis)*rawSupport;
                legacyLeftBasis=Quaternion.Inverse(packMotion.View.leftRotation)*oldSupport;
                // Keep the established two-hand hold while using a less inverted
                // palm orientation when the support hand handles the magazine.
                legacyReloadBasis=Quaternion.Inverse(packMotion.View.leftRotation)*Quaternion.AngleAxis(90f,fingerAxis)*rawSupport;
                legacyLeftHoldAdjustment=LeftHandRotation*Quaternion.Inverse(oldSupport);
                legacyRightBasis=Quaternion.Inverse(packMotion.View.rightRotation)*RightGrip.localRotation;
                legacyHoldOffset=packLeftHome-(right+packMotion.View.leftHand/.65f);
                // The support thumb uses all three source segments below,
                // in the final corrected palm frame (including insertion).
                legacyRightThumbAlign=Quaternion.FromToRotation(packMotion.View.fingers[27]*packMotion.FingerRestDirections[27],
                    Quaternion.Inverse(packMotion.View.rightRotation)*new Vector3(-.25f,.10f,1f).normalized);
            }
            if (pistolCandidate)
            {
                PrototypeSoldierPackMotion.Sample(packMotion.Reload,PistolInsertPhase,packMotion.View);
                // The source inserts with an open palm under the base plate;
                // the legacy socket was a wrist for grasping the magazine side.
                packMagazineContact+=new Vector3(-.015f,-.045f,.13f);
                pistolInsertionOffset=packMagazineContact-(right+packMotion.View.leftHand/.65f);
                pistolInsertionRotation=UsesLegacySourceHands?
                    packMotion.View.leftRotation*legacyReloadBasis:SourceLeftRotation(packMotion.View.leftRotation);
                Quaternion q=Quaternion.Inverse(pistolInsertionRotation);
                newMagazineOffset=q*(packMagazineHome-packMagazineContact);
                newMagazineOffsetRotation=q*packMagazineRotation;
                return;
            }
            for(int i=0;i<packContactPhases.Length;i++)
            {
                PrototypeSoldierPackMotion.Sample(packMotion.Reload,packContactPhases[i],packMotion.View);
                packContactOffsets[i]=targets[i]-(right+packMotion.View.leftHand/.65f);
                if(i==1 || i==2)
                {
                    Quaternion q=Quaternion.Inverse(packMotion.View.leftRotation);
                    if(i==1){oldMagazineOffset=q*(packMagazineHome-packMagazineContact);oldMagazineOffsetRotation=q*packMagazineRotation;}
                    else{newMagazineOffset=q*(packMagazineHome-packMagazineContact);newMagazineOffsetRotation=q*packMagazineRotation;}
                }
            }
        }
        Quaternion SourceLeftRotation(Quaternion rotation) => UsesLegacySourceHands?
            rotation*legacyLeftBasis:Quaternion.Euler(18f,0,0)*rotation;
        public bool TryGetReloadView(float phase,out Vector3 position,out Quaternion rotation)
        {
            if (!longGunReload) return TrySourceReloadView(phase, out position, out rotation);
            float lift = Ease(phase, 0f, .22f) * (1f - Ease(phase, .77f, .99f));
            float counterweight = Ease(phase, .19f, .39f) * (1f - Ease(phase, .48f, .69f));
            float settle = Ease(phase, .69f, .75f) * (1f - Ease(phase, .75f, .83f));
            position = HipPosition + new Vector3(-.095f - .022f*handlingWeight, .261f - .049f*handlingWeight, .094f - .025f*handlingWeight) * lift
                + new Vector3(.015f, .012f, .007f) * counterweight + new Vector3(.007f, .012f, -.008f) * settle;
            rotation = Quaternion.Euler(-6f * lift - 2f * settle, -22f * lift + 2f * counterweight,
                (-18f - 7f*handlingWeight) * lift - 4f * counterweight + (3f+handlingWeight) * settle);
            return true;
        }

        public bool TrySourceReloadView(float phase,out Vector3 position,out Quaternion rotation)
        {
            position=HipPosition;rotation=Quaternion.identity;
            if(!UsesSoldierPack)return false;
            PrototypeSoldierPackMotion.Sample(packMotion.Reload,phase,packMotion.View);
            float envelope=Ease(phase,0,.08f)*(1f-Ease(phase,.94f,1f));
            Vector3 travel=pistolCandidate?
                Vector3.Scale(packMotion.View.gunPosition,new Vector3(.15f,.4f,.25f)):
                packMotion.View.gunPosition*(.55f/.65f);
            position+=(travel+(pistolCandidate?new Vector3(-.13f,.22f,.08f):new Vector3(-.04f,.11f,0f)))*envelope;
            rotation=Quaternion.Slerp(Quaternion.identity,packMotion.View.gunRotation,envelope);
            return true;
        }
        void ApplyPackMotion(bool reloading,float phase,float shot)
        {
            if(!UsesSoldierPack)return;
            bool sourceReload=reloading;
            packMotion.Evaluate(sourceReload,phase,Time.time);
            var f=packMotion.Pose;
            packWeight=1f;
            Vector3 right=transform.InverseTransformPoint(RightGrip.position);
            Vector3 left=right+f.leftHand/.65f;
            if(sourceReload && pistolCandidate)
            {
                float contact=Ease(phase,.38f,.69f)*(1f-Ease(phase,PistolInsertPhase,.96f));
                left+=UsesLegacySourceHands?Vector3.Lerp(legacyHoldOffset,pistolInsertionOffset,contact):pistolInsertionOffset*contact;
            }
            else if(sourceReload)
            {
                int i=0;while(i<packContactPhases.Length-2 && phase>packContactPhases[i+1])i++;
                left+=Vector3.Lerp(packContactOffsets[i],packContactOffsets[i+1],Ease(phase,packContactPhases[i],packContactPhases[i+1]));
            }
            else if(!pistolCandidate || UsesLegacySourceHands)
                left+=packLeftHome-(right+packMotion.Hold.frames[0].leftHand/.65f);
            supportLocal=Vector3.Lerp(supportLocal,left,packWeight);
            // The source props use a different grip rake. A fixed alignment
            // brings the authored finger pads down onto this weapon's grip.
            Quaternion gripAlignment=Quaternion.Euler(18f,0f,0f);
            Quaternion leftBasis=legacyLeftBasis;
            if(UsesLegacySourceHands && pistolCandidate && sourceReload)
            {
                float reloadBasisWeight=Ease(phase,.12f,.38f)*(1f-Ease(phase,.80f,.96f));
                leftBasis=Quaternion.Slerp(legacyLeftBasis,legacyReloadBasis,reloadBasisWeight);
            }
            Quaternion sourceLeft=UsesLegacySourceHands?f.leftRotation*leftBasis:SourceLeftRotation(f.leftRotation);
            supportLocalRotation=Quaternion.Slerp(supportLocalRotation,pistolCandidate?sourceLeft:f.leftRotation,packWeight);
            if(pistolCandidate && sourceReload && phase<PistolInsertPhase)
            {
                // Retarget the last approach to this prop's inclined magazine
                // well. Correct palm and held prop together to retain contact.
                float align=Ease(phase,.60f,.69f);
                Quaternion wrist=Quaternion.Slerp(supportLocalRotation,pistolInsertionRotation,align);
                Vector3 seated=packMagazineHome+new Vector3(0,-1f,-.34f)*(.30f*(1f-Ease(phase,.60f,PistolInsertPhase)));
                supportLocal=Vector3.Lerp(supportLocal,seated-wrist*newMagazineOffset,align);
                supportLocalRotation=wrist;
            }
            float legacyHold=sourceReload?1f-Ease(phase,0f,.12f)*(1f-Ease(phase,.87f,1f)):1f;
            if(UsesLegacySourceHands)
                supportLocalRotation=Quaternion.Slerp(supportLocalRotation,legacyLeftHoldAdjustment*supportLocalRotation,legacyHold);
            RightGrip.localRotation=Quaternion.Slerp(rightGripHomeRotation,UsesLegacySourceHands?
                f.rightRotation*legacyRightBasis:gripAlignment*f.rightRotation,packWeight);
            viewArms.SourcePoseWeight=packWeight;
            viewArms.SourceLeftElbow=transform.TransformPoint(right+f.leftElbow/.65f);
            viewArms.SourceRightElbow=transform.TransformPoint(right+f.rightElbow/.65f);
            if(UsesLegacySourceHands)
            {
                // A single old thumb approximates the source chain's overall direction.
                // +Y is the index/thumb edge of the source palm, not world up.
                Vector3 thumb=Vector3.zero;
                for(int j=12;j<15;j++)thumb+=f.fingers[j]*packMotion.FingerRestDirections[j];
                thumb.Normalize();
                // One rigid thumb cannot reproduce the source IP joints folding
                // across the palm. Keep its visible tip on the index side.
                thumb.y=Mathf.Max(.25f,thumb.y);thumb.Normalize();
                thumb=Vector3.Slerp(thumb,new Vector3(.10f,.30f,1f).normalized,legacyHold);
                viewArms.SourceLeftThumb=transform.TransformDirection(supportLocalRotation*Quaternion.Inverse(leftBasis)*thumb);
                viewArms.SourceRightThumb=transform.TransformDirection(f.rightRotation*legacyRightThumbAlign*f.fingers[27]*packMotion.FingerRestDirections[27]);
            }
            if(pistolCandidate)
            {
                PresentPistolPackMagazine(sourceReload,phase,shot);
                return;
            }
            if(!sourceReload)return;
            const float grab=7f/51f,drop=19f/51f,pick=25f/51f,insert=37f/51f;
            bool oldHeld=phase>=grab&&phase<drop, newHeld=phase>=pick&&phase<insert;
            Magazine.localPosition=magazineHome;Magazine.localRotation=magazineRotation;
            foreach(var r in magazineRenderers)r.enabled=phase<drop||phase>=insert;
            freshMagazine.gameObject.SetActive(newHeld);
            if(oldHeld)AttachMagazine(Magazine,oldMagazineOffset,oldMagazineOffsetRotation);
            if(newHeld)AttachMagazine(freshMagazine,newMagazineOffset,newMagazineOffsetRotation);
            // The selected source ends with an open-hand return to the
            // handguard. It contains no charging-handle pull.
            ChargingHandle.localPosition=chargingHome;
            Bolt.localPosition=boltHome+Vector3.back*(BoltTravel*shot);
        }
        void PresentPistolPackMagazine(bool reloading,float phase,float shot)
        {
            // Gun_Reload02 releases the old magazine while the free hand goes
            // to the waist. The new magazine follows that hand up to the grip.
            // Its last segment returns to support; it has no overhand slide pull.
            const float dropStart=4f/51f,dropEnd=17f/51f,pick=13f/51f;
            bool dropping=reloading && phase>=dropStart && phase<dropEnd;
            bool newHeld=reloading && phase>=pick && phase<PistolInsertPhase;
            Magazine.localPosition=magazineHome;
            Magazine.localRotation=magazineRotation;
            if(dropping)
            {
                float t=Mathf.InverseLerp(dropStart,dropEnd,phase);
                Magazine.localPosition+=new Vector3(-.015f,-.7f,-.24f)*(t*t);
                Magazine.localRotation*=Quaternion.Euler(14*t,0,-9*t);
            }
            foreach(var r in magazineRenderers)r.enabled=!reloading || phase<dropEnd || phase>=PistolInsertPhase;
            freshMagazine.gameObject.SetActive(newHeld);
            if(newHeld)AttachMagazine(freshMagazine,newMagazineOffset,newMagazineOffsetRotation);
            ChargingHandle.localPosition=chargingHome;
            Bolt.localPosition=boltHome+Vector3.back*(BoltTravel*shot);
        }
        void AttachMagazine(Transform prop,Vector3 offset,Quaternion rotationOffset)
        {
            prop.SetPositionAndRotation(transform.TransformPoint(supportLocal+supportLocalRotation*offset),
                transform.rotation*supportLocalRotation*rotationOffset);
        }
        void PresentLongGunMagazine(bool reloading, float phase)
        {
            const float exchange = .46f, seated = .745f;
            bool returning = reloading && phase >= exchange && phase < seated;
            bool firstPerson = freshMagazine != null;
            if (firstPerson)
            {
                freshMagazine.gameObject.SetActive(returning);
                if (!ScopeViewActive)
                    foreach (var renderer in magazineRenderers) renderer.enabled = !returning;
            }
            Magazine.SetLocalPositionAndRotation(magazineHome, magazineRotation);
            float carry = reloading ? Ease(phase, 0f, .19f) * (1f - Ease(phase, .805f, .99f)) : 0f;
            RightGrip.localPosition = rightWristHome + new Vector3(.017f, .099f, -.022f) * (carry / VisualScale);
            Vector3 home = transform.InverseTransformPoint(LeftGrip.parent.TransformPoint(leftHome));
            supportLocal = home;
            supportLocalRotation = LeftHandRotation;
            SupportGrasp = 1f;
            if (!reloading) return;

            Vector3 low = new Vector3(-.21f-.055f*handlingWeight, -.94f+.105f*handlingWeight, -.13f+.06f*handlingWeight);
            Vector3 offset = Vector3.zero;
            float roll = 0f;
            if (phase < exchange)
            {
                float pull = Ease(phase, .17f, .34f);
                float lower = Ease(phase, .245f + .028f*handlingWeight, exchange);
                offset = Vector3.Lerp(new Vector3(-.035f, -.23f, -.02f) * pull, low, lower);
                offset.x -= .046f * Mathf.Sin(lower * Mathf.PI);
                roll = -11f * lower;
            }
            else if (returning)
            {
                float rise = Ease(phase, exchange, .66f + .028f*handlingWeight);
                float seat = Ease(phase, .62f, seated);
                offset = Vector3.Lerp(low, new Vector3(-.07f, -.225f, .035f), rise) * (1f - seat);
                offset.x -= .07f * Mathf.Sin(rise * Mathf.PI);
                roll = Mathf.Lerp(-11f, 7f, rise) * (1f - seat);
            }
            // The world rig reuses its LOD-controlled magazine at the hand-off and stays within arm's reach.
            if (!firstPerson) offset *= .50f;
            Transform carried = returning && firstPerson ? freshMagazine : Magazine;
            carried.SetLocalPositionAndRotation(magazineHome + offset, magazineRotation * Quaternion.Euler(roll*.4f, 0f, roll));

            float reach = Ease(phase, .025f, .165f);
            float release = Ease(phase, .77f, .955f);
            float contact = reach * (1f - release);
            Quaternion palm = Quaternion.Inverse(transform.rotation) * carried.rotation
                * Quaternion.AngleAxis(72f, Vector3.forward) * Quaternion.Euler(10f, 180f, 0f);
            Vector3 wrist = transform.InverseTransformPoint(carried.TransformPoint(magazineContact))
                - palm * knucklesFromWrist;
            supportLocal = Vector3.Lerp(home, wrist, contact);
            supportLocal += new Vector3(-.075f, -.025f, -.018f) * Mathf.Sin(Mathf.PI * contact);
            supportLocalRotation = Quaternion.Slerp(LeftHandRotation, palm, contact);
            float open = Ease(phase, .02f, .085f) * (1f - Ease(phase, .10f, .169f))
                + Ease(phase, seated, .79f) * (1f - Ease(phase, .86f, .955f));
            SupportGrasp = 1f - .78f * open;
        }

        void PresentHandReload(bool reloading, float p, float shot, float cycle)
        {
            Vector3 rest = transform.InverseTransformPoint(LeftGrip.parent.TransformPoint(leftHome));
            Vector3 withdrawal = pistolCandidate ? new Vector3(-.035f,-.145f,-.035f) : new Vector3(-.06f,-.27f,-.025f);
            Vector3 pouch = withdrawal + new Vector3(-.18f,-.28f,-.10f);
            float pull = Ease(p,.26f,.38f), stow = Ease(p,.38f,.47f);
            float clear = Ease(p,.34f,.38f);
            Vector3 extracted = new Vector3(withdrawal.x*clear,withdrawal.y*pull,withdrawal.z*pull);
            Magazine.localPosition = magazineHome + Vector3.Lerp(extracted,pouch,stow);
            Magazine.localRotation = magazineRotation * Quaternion.Euler(-8f*clear, 0f, -5f*clear);
            Vector3 ready = withdrawal + new Vector3(-.035f,-.025f,.01f);
            Vector3 aligned = new Vector3(0,withdrawal.y,withdrawal.z);
            Vector3 newOffset = Vector3.Lerp(pouch, ready, Ease(p,.49f,.60f));
            newOffset = Vector3.Lerp(newOffset, aligned, Ease(p,.60f,.64f));
            newOffset = Vector3.Lerp(newOffset, Vector3.zero, Ease(p,.64f,.72f));
            freshMagazine.localPosition = magazineHome + newOffset;
            freshMagazine.localRotation = magazineRotation * Quaternion.Euler(-8f*(1f-Ease(p,.60f,.64f)),0,0);
            bool spareVisible = reloading && p >= .49f && p < .72f;
            freshMagazine.gameObject.SetActive(spareVisible);
            bool originalVisible = !reloading || p < .47f || p >= .72f;
            foreach (var r in magazineRenderers) r.enabled = originalVisible;
            if (!reloading || p >= .72f)
            { Magazine.localPosition = magazineHome; Magazine.localRotation = magazineRotation; }
            Vector3 magTarget = transform.InverseTransformPoint(MagazineGrip.position);
            if (p >= .47f && p < .72f)
                magTarget = transform.InverseTransformPoint(freshMagazine.TransformPoint(MagazineGrip.localPosition));
            Quaternion wrist = Quaternion.Inverse(transform.rotation) * (p >= .47f && p < .72f ? freshMagazine.rotation : Magazine.rotation) * Quaternion.Euler(10f,0f,0f);
            float reach = Ease(p,.08f,.22f);
            supportLocal = Vector3.Lerp(rest + new Vector3(-.035f,-.015f,0)*Ease(p,0,.09f), magTarget, reach);
            supportLocal += new Vector3(-.055f,0,-.035f)*Mathf.Sin(reach*Mathf.PI);
            supportLocalRotation = Quaternion.Slerp(LeftHandRotation,wrist,reach);
            SupportGrasp = Mathf.Lerp(1f,.08f,Ease(p,0,.10f));
            SupportGrasp = Mathf.Lerp(SupportGrasp,1f,Ease(p,.20f,.26f));
            // The old magazine leaves with a closed hand; fingers open in the
            // pouch region, then close on a separate fresh magazine.
            if (p > .41f && p < .53f)
                SupportGrasp = Mathf.Lerp(1f,.10f,Ease(p,.41f,.46f)) + .90f*Ease(p,.48f,.53f);
            if (p >= .53f) SupportGrasp = Mathf.Lerp(1f,.10f,Ease(p,.72f,.77f));
            float chargeReach = Ease(p,.76f,.82f);
            float charge = Ease(p,.83f,.88f)*(1f-Ease(p,.895f,.915f));
            ChargingHandle.localPosition = chargingHome + Vector3.back*(ChargingTravel*Mathf.Max(charge,cycle));
            Bolt.localPosition = boltHome + Vector3.back*(BoltTravel*Mathf.Max(charge,shot));
            if (p >= .72f)
            {
                supportLocal = Vector3.Lerp(magTarget,transform.InverseTransformPoint(ChargingGrip.position),chargeReach);
                supportLocal += new Vector3(-.13f,.07f,-.04f)*Mathf.Sin(chargeReach*Mathf.PI);
                supportLocalRotation = Quaternion.Slerp(wrist,Quaternion.LookRotation(Vector3.right,Vector3.back),chargeReach);
                SupportGrasp = Mathf.Lerp(SupportGrasp,1f,Ease(p,.80f,.83f));
                SupportGrasp = Mathf.Lerp(SupportGrasp,.12f,Ease(p,.89f,.92f));
                float home = Ease(p,.92f,1f);
                supportLocal = Vector3.Lerp(supportLocal,rest,home);
                supportLocal += new Vector3(-.06f,.035f,-.02f)*Mathf.Sin(home*Mathf.PI);
                supportLocalRotation = Quaternion.Slerp(supportLocalRotation,LeftHandRotation,home);
                SupportGrasp = Mathf.Lerp(SupportGrasp,1f,home);
            }
            SupportPinch = pistolCandidate ? 0f : chargeReach*(1f-Ease(p,.90f,.94f));
            if (!reloading) { supportLocal=rest; supportLocalRotation=LeftHandRotation; SupportGrasp=1f; SupportPinch=0f; }
        }
    }
}
