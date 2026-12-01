using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeFrontend
    {
        private int kitFocus=-1;
        private Vector2 previewSeatUv;
        private PrototypeLoadout DisplayedDeploymentKit => runtime.IsNetworkReplica && !runtime.SupportsDeployment ?
            runtime.Player.Loadout : selectedLoadout;
        private readonly Texture[] footerImages = new Texture[4];
        private Texture draftImage;
        private void OpenKit(int slot)
        {
            if(pendingOrder)return;
            kitFocus=slot;kitDraft=SelectedLoadout;
        }
        private void DrawSelectedPreview(Rect panel)
        {
            Rect picture=new Rect(panel.x,panel.y,panel.width,panel.height-45);
            Fill(picture,Desk);
            if(SelectedAvailable && feedImage!=null && feedId==selectedLocation)
            {
                float mix=Mathf.Clamp01((Time.unscaledTime-feedChanged)/.18f);
                if(previousFeed!=null && mix<1)GUI.DrawTexture(picture,previousFeed,ScaleMode.StretchToFill,false);
                Color old=GUI.color;
                GUI.color=new Color(old.r,old.g,old.b,old.a*(previousFeed!=null?mix:1));
                GUI.DrawTexture(picture,feedImage,ScaleMode.StretchToFill,true);GUI.color=old;
                if(chosen.Kind=="vehicle")
                {
                    Vector2 at=new Vector2(picture.x+Mathf.Clamp01(previewSeatUv.x)*picture.width,picture.yMax-Mathf.Clamp01(previewSeatUv.y)*picture.height);
                    DrawCorners(new Rect(at.x-7,at.y-7,14,14),Gold);
                }
            }
            else Ink(new Rect(picture.x,picture.center.y-12,picture.width,24),SelectedAvailable?"连接现场画面":"现场画面不可用",deployBadge,Secondary);
            Rect live=new Rect(picture.x+8,picture.y+8,68,16);Fill(live,Desk);
            Fill(new Rect(live.x+6,live.y+6,4,4),SelectedAvailable?Friendly:Unavailable);
            Ink(new Rect(live.x+14,live.y,53,16),SelectedAvailable?"现场预览":"视野受限",deploySmall,Paper);
            if(chosen.Kind=="squad" && selectionLive)
            {
                Rect bar=new Rect(picture.xMax-54,picture.y+10,46,5);
                Fill(bar,Desk);Fill(new Rect(bar.x+1,bar.y+1,44*Mathf.Clamp01(chosen.Health/100f),3),Friendly);
            }
            string label=chosen.Id==null?"选择部署位置":Destination(chosen);
            Ink(new Rect(panel.x+11,picture.yMax+3,panel.width-22,22),label,label.Length>19?deployBody:deployHeading,Paper);
            string status=ChoiceReason();
            if(SelectedAvailable && Time.unscaledTime<noticeUntil)status=notice;
            Ink(new Rect(panel.x+11,picture.yMax+25,panel.width-22,18),status,deploySmall,SelectedAvailable?Friendly:Enemy);
        }
        private void EnsureFeed()
        {
            if(feed!=null)return;
            var go=new GameObject("Deployment preview camera");go.transform.SetParent(runtime.transform);
            feed=go.AddComponent<Camera>();feed.CopyFrom(runtime.Player.ViewCamera);feed.enabled=false;
            feed.cullingMask &= ~(1<<29);feed.nearClipPlane=.22f;feed.fieldOfView=46;feed.allowHDR=false;feed.allowMSAA=false;
            feedImage=new RenderTexture(512,264,24,RenderTextureFormat.ARGB32);feedImage.Create();feed.targetTexture=feedImage;
            previousFeed=new RenderTexture(512,264,0,RenderTextureFormat.ARGB32);previousFeed.Create();
            go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderShadows=false;
        }
        private static Vector3 Landmark(PrototypeDeployment.Location location)
        {
            if(location.Id=="E")
                return new Vector3(-185,PrototypeLayout.HeightAt(-185,244)+23,244);
            if(location.Id=="C")
            {
                var station=PrototypeLayout.Platforms[2];
                return new Vector3(station.x,PrototypeLayout.HeightAt(station.x,station.y)+3,station.y);
            }
            string kind=location.Id=="A"?"factory":location.Id=="D"?"barracks":"house";
            Vector2 target=location.Center;float height=1,nearest=float.MaxValue;
            foreach(var block in PrototypeLayout.Blocks)
            {
                float distance=(block.Position-location.Center).sqrMagnitude;
                if(block.Kind!=kind || distance>=nearest)continue;
                nearest=distance;target=block.Position;height=block.Height*.44f;
            }
            return new Vector3(target.x,PrototypeLayout.HeightAt(target.x,target.y)+height,target.y);
        }
        private void FramePreview(PrototypeDeployment.Location l)
        {
            Vector3 at=new Vector3(l.Center.x,PrototypeLayout.HeightAt(l.Center.x,l.Center.y)+1,l.Center.y);
            Vector3 dir=new Vector3(-.55f,0,.84f),cam;
            if(l.Kind=="squad" && l.Actor!=null)
            {
                at=l.Actor.position+Vector3.up*1.1f;dir=l.Actor.forward;
                cam=at-dir*4.8f+l.Actor.right*1.9f+Vector3.up*1.65f;
                at+=dir*1.5f;
            }
            else if(l.Kind=="vehicle" && l.Actor!=null)
            {
                var v=runtime.Vehicles[l.VehicleIndex];float radius=PrototypeVehicleSpace.Radius(v);
                at=l.Actor.position+Vector3.up*Mathf.Clamp(radius*.35f,.85f,3);
                cam=at+(l.Actor.right*.80f+l.Actor.forward*.55f).normalized*(radius*2.8f+5)+Vector3.up*(radius*.8f+1.5f);
            }
            else if(l.Kind=="point")
            {
                Vector3 landmark=Landmark(l);
                dir=at-landmark;dir.y=0;dir.Normalize();
                float offset=l.Id=="E"?92:49;
                cam=landmark+(dir+Vector3.Cross(Vector3.up,dir)*.32f).normalized*offset+Vector3.up*14;
                at=landmark;
            }
            else
            {
                if(l.Kind=="base")dir=new Vector3(-l.Center.x,0,-l.Center.y).normalized;
                cam=at-dir*(l.Kind=="beacon"?8:31)+Vector3.up*(l.Kind=="beacon"?4:17);
                if(l.Kind=="base")at+=dir*19;
            }
            cam.y=Mathf.Max(cam.y,PrototypeLayout.HeightAt(cam.x,cam.z)+1);
            if(l.Kind!="point" && Physics.Linecast(at,cam,out RaycastHit obstruction,~0,QueryTriggerInteraction.Ignore) &&
                obstruction.distance>2.2f && (l.Actor==null || !obstruction.transform.IsChildOf(l.Actor)))
                cam=obstruction.point+(at-obstruction.point).normalized*.45f;
            feed.transform.SetPositionAndRotation(cam,Quaternion.LookRotation(at-cam));
            if(l.Kind=="vehicle" && runtime.Vehicles[l.VehicleIndex] is IPrototypeSeatedVehicle seats &&
                int.TryParse(l.Id.Substring(l.Id.LastIndexOf('-')+1),out int seat))
                previewSeatUv=feed.WorldToViewportPoint(seats.GetSeatPosition(seat)+Vector3.up*.35f);
        }
        internal void TickDeploymentView()
        {
            if(!IsOpen || !redeploy || IsDownedScreen || runtime.PauseOpen || runtime.Match.Winner.HasValue || allLocations==null ||
                SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            PrepareTerritory();
            for(int i=0;i<4;i++)footerImages[i]=RenderKitImage(i,DisplayedDeploymentKit);
            draftImage=kitDraft==null?null:RenderKitImage(Mathf.Max(0,kitFocus),kitDraft);
            if(!SelectedAvailable){feedId=null;return;}
            if(feedId==selectedLocation && Time.unscaledTime<prevPreview)return;
            EnsureFeed();
            if(feedId!=selectedLocation)
            {
                bool previousValid=feedId!=null && allLocations.Exists(l=>l.Id==feedId && l.Available);
                if(previousValid)Graphics.Blit(feedImage,previousFeed);
                feedChanged=previousValid?Time.unscaledTime:Time.unscaledTime-1;
            }
            FramePreview(chosen);feed.Render();
            feedId=selectedLocation;prevPreview=Time.unscaledTime+.15f;
        }

        private Texture RenderKitImage(int slot,PrototypeLoadout kit)
        {
            if (kitImages == null)
            {
                kitStage=new GameObject("Deployment loadout preview");
                kitStage.transform.SetParent(runtime.transform);
                kitStage.transform.position=new Vector3(-8000,-8000,-8000);
                kitImages=new PrototypeWeaponMenuPreview(runtime,kitStage.transform);
            }
            return slot switch {
                0 => kitImages.Get(kit.primary,kit.carbine), 1 => kitImages.Get(kit.secondary),
                2 => kitImages.GetGadget(kit.role), _ => kitImages.GetThrowable(kit.throwable)
            };
        }
        private static readonly string[] SlotTitles = {"主武器","副武器","兵种装备","投掷物"};
        private static string SlotName(int slot,PrototypeLoadout k) => slot switch {
            0 => PrototypeInfantryRoles.GetWeapon(k.primary).Name.Split(' ')[0],
            1 => PrototypeInfantryRoles.GetWeapon(k.secondary).Name.Split(' ')[0],
            2 => PrototypeStartMenuView.GadgetName(k.role), _ => k.throwable==PrototypeThrowableId.Frag ? "破片手雷" : "烟雾弹"
        };
        private void DrawDeploymentKit(Rect r,bool editable)
        {
            var kit=DisplayedDeploymentKit;Fill(r,Desk);
            float roleW=100,slotW=(r.width-roleW-10)/4;
            Ink(new Rect(r.x+10,r.y+4,82,15),editable?"L  出战配装":"房间固定配装",deploySmall,Secondary);
            Ink(new Rect(r.x+10,r.y+22,82,25),ClassNamesChinese[(int)kit.role],deployHeading,Paper);
            if(Hit(new Rect(r.x,r.y,roleW,r.height)) && editable)OpenKit(-1);
            for(int i=0;i<4;i++)
            {
                Rect cell=new Rect(r.x+roleW+i*slotW,r.y+4,slotW-2,r.height-8);
                if(Over(cell) && editable)Fill(cell,Hover);
                Fill(new Rect(cell.x,cell.y+3,1,cell.height-6),Line);
                Texture art=footerImages[i];
                if(art!=null)GUI.DrawTexture(new Rect(cell.x+5,cell.y+1,cell.width-10,28),art,ScaleMode.ScaleToFit,true);
                Ink(new Rect(cell.x+2,cell.y+29,cell.width-4,18),SlotName(i,kit),deployBadge,Paper);
                if(Hit(cell) && editable)OpenKit(i);
            }
        }

        private void DrawKitEditor(float width,float height)
        {
            Fill(new Rect(0,0,width,height),new Color32(7,14,17,220));
            Rect r=new Rect((width-644)/2,(height-396)/2,644,396);
            Fill(r,Surface);float x=r.x+20,y=r.y+14;
            Ink(new Rect(x,y,280,33),"出战配装",deployTitle,Paper);
            for(int i=0;i<Classes.Length;i++)
                if(Chip(new Rect(x+214+i*97,y+2,94,27),ClassNamesChinese[i],kitDraft.role==Classes[i]))
                {kitDraft.role=Classes[i];kitDraft.Validate();}
            y+=47;
            for(int i=-1;i<4;i++)
                if(Chip(new Rect(x+(i+1)*120,y,116,26),i<0?"总览":SlotTitles[i],kitFocus==i))kitFocus=i;
            y+=39;
            int slot=Mathf.Max(0,kitFocus);
            Rect visual=new Rect(x,y,264,173);Fill(visual,Desk);
            if(draftImage!=null)GUI.DrawTexture(new Rect(x+7,y+4,250,126),draftImage,ScaleMode.ScaleToFit,true);
            Ink(new Rect(x+12,y+135,245,25),slot<2?PrototypeInfantryRoles.GetWeapon(slot==0?kitDraft.primary:kitDraft.secondary).ChineseName:SlotName(slot,kitDraft),deployBody,Paper);
            float right=x+280;
            if(kitFocus<=0)
            {
                Ink(new Rect(right,y,310,20),"主武器",deploySmall,Secondary);
                var choices=PrototypeInfantryRoles.AllowedPrimaryWeapons(kitDraft.role);
                for(int i=0;i<choices.Count;i++)
                {
                    var id=choices[i];if(Chip(new Rect(right+i*151,y+25,147,28),PrototypeInfantryRoles.GetWeapon(id).Name,kitDraft.primary==id))kitDraft.primary=id;
                }
            }
            if(kitFocus==-1 || kitFocus==3)
            {
                float top=y+(kitFocus==-1?77:0);
                Ink(new Rect(right,top,310,20),"投掷物",deploySmall,Secondary);
                if(Chip(new Rect(right,top+25,147,28),"破片手雷",kitDraft.throwable==PrototypeThrowableId.Frag))kitDraft.throwable=PrototypeThrowableId.Frag;
                if(Chip(new Rect(right+151,top+25,147,28),"烟雾弹",kitDraft.throwable==PrototypeThrowableId.Smoke))kitDraft.throwable=PrototypeThrowableId.Smoke;
            }
            if(kitFocus==1 || kitFocus==2)
            {
                Ink(new Rect(right,y,310,20),kitFocus==1?"制式副武器":"随兵种装备",deploySmall,Secondary);
                Ink(new Rect(right,y+28,320,29),kitFocus==1?PrototypeInfantryRoles.GetWeapon(kitDraft.secondary).ChineseName:PrototypeStartMenuView.GadgetName(kitDraft.role),deployHeading,Paper);
                if(kitFocus==2)Ink(new Rect(right,y+77,315,34),ClassAbilities[(int)kitDraft.role],deploySmall,Secondary);
            }
            y=visual.yMax+9;
            if(kitFocus<=0 && kitDraft.primary==PrototypeWeaponId.Carbine)DrawCarbineSlots(x,y);
            Rect cancel=new Rect(r.xMax-237,r.yMax-49,91,32),save=new Rect(r.xMax-139,r.yMax-49,119,32);
            if(Chip(cancel,"取消",false)){kitDraft=null;return;}
            Fill(save,Friendly);Ink(save,"应用配装",deployBadge,Desk);
            if(Hit(save))
            {
                kitDraft.Validate();selectedLoadout.primary=kitDraft.primary;selectedLoadout.secondary=kitDraft.secondary;
                selectedLoadout.throwable=kitDraft.throwable;selectedLoadout.carbine=kitDraft.carbine;
                SelectClass(kitDraft.role);kitDraft=null;
            }
        }
        private static readonly string[] AttachmentNames={"瞄具","前握把","弹匣"};
        private static readonly string[][] AttachmentOptions={new[]{"机械瞄具","PRISM 02"},new[]{"标准","L1","S2"},new[]{"标准","Q25","M40"}};
        private void DrawCarbineSlots(float x,float y)
        {
            for(int row=0;row<3;row++)
            {
                float start=x+row*199;
                Ink(new Rect(start,y,183,16),AttachmentNames[row],deploySmall,Secondary);
                int selected=row==0?(int)kitDraft.carbine.optic:row==1?(int)kitDraft.carbine.grip:(int)kitDraft.carbine.magazine;
                var values=AttachmentOptions[row];float w=190f/values.Length;
                for(int j=0;j<values.Length;j++)if(Chip(new Rect(start+j*w,y+19,w-3,23),values[j],selected==j))
                {
                    if(row==0)kitDraft.carbine.optic=(IF27Optic)j;
                    else if(row==1)kitDraft.carbine.grip=(IF27Grip)j;
                    else kitDraft.carbine.magazine=(IF27Magazine)j;
                }
            }
        }
    }
}
