using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeFrontend
    {
        private float mapZoom=1f, prevPreview;
        private Vector2 mapCenter;
        private bool manualMap;
        private RenderTexture territory, feedImage, previousFeed;
        private Material territoryMaterial;
        private Texture2D edgeShade;
        private readonly Vector4[] sites=new Vector4[7];
        private int territoryState=-1;
        private Camera feed;
        private string feedId;
        private float feedChanged;
        private PrototypeLoadout kitDraft;
        private PrototypeWeaponMenuPreview kitImages;
        private GameObject kitStage;
        private readonly List<List<int>> pinVehicles=new List<List<int>>();
        private int rosterOffset;
        private void ResetMap(){mapZoom=1;mapCenter=Vector2.zero;manualMap=false;}
        private void ResetTacticalView(){ReleaseDeploymentView();ResetMap();rosterOffset=0;}
        private static void ReleaseTarget(ref RenderTexture t)
        {
            if(t==null)return;
            t.Release(); Object.Destroy(t); t=null;
        }
        private void ReleaseDeploymentView()
        {
            System.Array.Clear(footerImages,0,footerImages.Length);draftImage=null;
            kitDraft=null;feedId=null;prevPreview=0;
            if(feed!=null){feed.targetTexture=null;Object.Destroy(feed.gameObject);feed=null;}
            ReleaseTarget(ref feedImage);ReleaseTarget(ref previousFeed);ReleaseTarget(ref territory);
            if(territoryMaterial!=null){Object.Destroy(territoryMaterial);territoryMaterial=null;}
            territoryState=-1;
            if(edgeShade!=null){Object.Destroy(edgeShade);edgeShade=null;}
            kitImages?.Dispose(); kitImages=null;
            if(kitStage!=null){Object.Destroy(kitStage);kitStage=null;}
        }
        private void DrawCommandHeader(Rect r,PrototypeRuntime g)
        {
            bool bt=g.Match.Mode==PrototypeGameMode.Breakthrough;
            Ink(new Rect(r.x,r.y,236,16),(bt?"突破":"征服")+"   /   重新部署",deploySmall,Friendly);
            Ink(new Rect(r.x-1,r.y+15,252,32),"灰岭铁路联运区",deployTitle,Paper);
            float w=Mathf.Min(294,r.width*.30f),x=r.center.x-w/2;
            Ink(new Rect(x,r.y+1,90,19),"蓝方   "+Mathf.CeilToInt(g.Match.BlueTickets),deployBody,Friendly);
            Ink(new Rect(x+w-84,r.y+1,84,19),(bt?"∞":Mathf.CeilToInt(g.Match.RedTickets).ToString())+"   红方",deployBadge,Enemy);
            float half=(w-6)/2,limit=Mathf.Max(1,g.Match.TicketLimit);
            Fill(new Rect(x,r.y+22,w,2),Line);
            Fill(new Rect(x,r.y+22,half*Mathf.Clamp01(g.Match.BlueTickets/limit),2),Friendly);
            float red=bt?half:half*Mathf.Clamp01(g.Match.RedTickets/limit);
            Fill(new Rect(x+w-red,r.y+22,red,2),Enemy);
            if(bt && g.Match.ActiveObjective!=null)
            {
                var obj=g.Match.ActiveObjective.Definition;
                Ink(new Rect(x,r.y+28,w,23),(g.Player.Team==PrototypeTeam.Blue?"进攻":"防守")+"    "+obj.Id+" · "+obj.ChineseName,deployBadge,Paper);
            }
            else for(int i=0;i<g.Match.Points.Count;i++)
            {
                var p=g.Match.Points[i];var slot=new Rect(r.center.x-69+i*28,r.y+28,25,17);
                Fill(slot,p.Owner==PrototypeTeam.Blue?new Color32(42,95,91,245):p.Owner==PrototypeTeam.Red?new Color32(127,64,53,245):Desk);
                Ink(slot,p.Definition.Id,deployBadge,Paper);
                if(p.Contested) Fill(new Rect(slot.x,slot.yMax-2,slot.width,2),Enemy);
            }
            int t=Mathf.FloorToInt(g.DeploymentElapsed);
            Ink(new Rect(r.xMax-113,r.y+1,113,21),g.Player.Team==PrototypeTeam.Blue?"我方 / 蓝方部队":"我方 / 红方部队",deployBody,Paper);
            Ink(new Rect(r.xMax-113,r.y+24,113,18),"战局时间   "+(t/60).ToString("00")+":"+(t%60).ToString("00"),deploySmall,Secondary);
        }

        private Rect MapSafeArea() => Rect.MinMaxRect(rosterRect.xMax+12,headerRect.yMax+18,detailRect.x-12,dockRect.y-21);
        private Vector2 MapOrigin => new Vector2(Mathf.Lerp(screenRect.center.x,MapSafeArea().center.x,.92f),MapSafeArea().center.y);
        private float MapScale => Mathf.Min(MapSafeArea().width/665f,MapSafeArea().height/644f)*mapZoom;
        private Vector2 MapToScreen(Rect map,Vector2 loc) => MapOrigin+new Vector2(loc.x-mapCenter.x,mapCenter.y-loc.y)*MapScale;
        private Vector2 ScreenToMap(Rect map,Vector2 pos)
        {
            Vector2 d=(pos-MapOrigin)/MapScale;
            return mapCenter+new Vector2(d.x,-d.y);
        }
        private void BoundView()
        {
            mapCenter.x=Mathf.Clamp(mapCenter.x,-PrototypeLayout.HalfMap,PrototypeLayout.HalfMap);
            mapCenter.y=Mathf.Clamp(mapCenter.y,-PrototypeLayout.HalfMap,PrototypeLayout.HalfMap);
        }
        private void FrameLocation(Vector2 loc)
        {
            mapCenter=loc;BoundView();
        }
        private void Zoom(Rect r,Vector2 at,float factor)
        {
            Vector2 before=ScreenToMap(r,at);
            mapZoom=Mathf.Clamp(mapZoom*factor,.82f,3.6f);manualMap=true;
            mapCenter+=before-ScreenToMap(r,at);BoundView();
        }
        private void SelectInDirection(Vector2 dir)
        {
            Vector2 pos=chosen.Id==null?Vector2.zero:chosen.Center;
            float best=float.MaxValue; PrototypeDeployment.Location? next=null;
            foreach(var l in allLocations)
            {
                Vector2 d=l.Center-pos;
                if(Vector2.Dot(d,dir)<1) continue;
                float score=d.magnitude+Mathf.Abs(d.x*dir.y-d.y*dir.x)*2.5f;
                if(score<best){best=score;next=l;}
            }
            if(next.HasValue) Pick(next.Value,true);
        }
        private bool UnderPanel(Vector2 p) => headerRect.Contains(p) || detailRect.Contains(p) || dockRect.Contains(p) ||
            rosterRect.Contains(p) || toolsRect.Contains(p);
        private Color32 PinColor(PrototypeDeployment.Location l)
        {
            if(l.Kind=="point") foreach(var p in runtime.Match.Points) if(p.Definition.Id==l.Id)
                return p.Owner==PrototypeTeam.Blue?Friendly:p.Owner==PrototypeTeam.Red?Enemy:Secondary;
            if(l.Kind=="squad") return l.Available?SquadInk:Unavailable;
            return l.Available?(runtime.Player.Team==PrototypeTeam.Blue?Friendly:Enemy):Unavailable;
        }
        private void Symbol(Rect r,int cell,Color tint)
        {
            Color old=GUI.color;
            if(QualitySettings.activeColorSpace==ColorSpace.Linear) tint=tint.linear;
            GUI.color=tint*old;
            GUI.DrawTextureWithTexCoords(r,symbols,new Rect(cell/12f,0,1/12f,1),true);
            GUI.color=old;
        }
        private void DrawMarker(Rect r,PrototypeDeployment.Location l,bool selected)
        {
            bool obj=l.Kind=="point",basePin=l.Kind=="base";
            Color color=PinColor(l);
            Symbol(r,obj?0:basePin?6:8,Desk);
            Symbol(r,obj?1:basePin?7:9,selected?Gold:color);
            if(obj || basePin) Ink(r,obj?l.Id:"HQ",deployBadge,selected?Gold:color);
            else
            {
                var inset=new Rect(r.x+2,r.y+2,r.width-4,r.height-4);
                Symbol(inset,l.Kind=="squad"?(l.Leader?2:3):l.Kind=="vehicle"?4:5,color);
            }
        }
        private void PrepareTerritory()
        {
            var points=runtime.Match.Points;
            int signature=1;
            foreach(var p in points)signature=signature*7+(p.Owner.HasValue?(int)p.Owner.Value+1:0)+(p.Contested?3:0);
            if(territory!=null && territoryState==signature)return;
            if(territoryMaterial==null)territoryMaterial=new Material(Resources.Load<Shader>("Menu/DeploymentTerritory"));
            if(territory==null){territory=new RenderTexture(2048,1024,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);territory.wrapMode=TextureWrapMode.Clamp;territory.Create();}
            Vector4 Site(Vector2 pos,int side,bool hot=false) => new Vector4(pos.x/PrototypeLayout.MapSize,pos.y/PrototypeLayout.MapSize,side,hot?1:0);
            sites[0]=Site(PrototypeLayout.BlueBase,1);sites[1]=Site(PrototypeLayout.RedBase,2);
            int n=2;
            foreach(var p in points)sites[n++]=Site(p.Definition.Position,p.Owner==PrototypeTeam.Blue?1:p.Owner==PrototypeTeam.Red?2:0,p.Contested);
            territoryMaterial.SetInt("_SiteCount",n);territoryMaterial.SetVectorArray("_Sites",sites);
            var prior=RenderTexture.active; Graphics.Blit(null,territory,territoryMaterial);RenderTexture.active=prior;territoryState=signature;
        }
        private void GroupPins(Rect r)
        {
            mapPins.Clear();pinRects.Clear();
            foreach(var group in pinVehicles)group.Clear();
            foreach(var l in allLocations)
            {
                Vector2 at=MapToScreen(r,l.Center);
                if(!r.Contains(at))continue;
                int match=-1;
                if(l.Kind=="vehicle")
                {
                    for(int i=0;i<mapPins.Count;i++)
                    {
                        if(mapPins[i].Kind!="vehicle")continue;
                        if(pinVehicles[i].Contains(l.VehicleIndex) || (MapToScreen(r,mapPins[i].Center)-at).sqrMagnitude<30*30)
                        {match=i;break;}
                    }
                }
                if(match<0)
                {
                    match=mapPins.Count;mapPins.Add(l);
                    if(pinVehicles.Count<=match)pinVehicles.Add(new List<int>());
                }
                if(l.Kind=="vehicle")
                {
                    if(!pinVehicles[match].Contains(l.VehicleIndex))pinVehicles[match].Add(l.VehicleIndex);
                    if(l.Id==selectedLocation || (!mapPins[match].Available && l.Available && mapPins[match].Id!=selectedLocation))mapPins[match]=l;
                }
            }
            for(int i=0;i<mapPins.Count;i++)
            {
                var l=mapPins[i];Vector2 origin=MapToScreen(r,l.Center);
                float size=l.Kind=="point"?36:l.Kind=="base"?34:28;
                Rect pin=new Rect(origin.x-size/2,origin.y-size/2,size,size);
                if(l.Kind=="squad" || l.Kind=="vehicle" || l.Kind=="beacon")
                {
                    for(int k=0;k<25;k++)
                    {
                        float angle=k==0?0:(k-1)%8*Mathf.PI/4;
                        float radius=k==0?0:30*(1+(k-1)/8);
                        pin.center=origin+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                        var padded=new Rect(pin.x-2,pin.y-2,size+4,size+4);
                        bool collision=false;foreach(var placed in pinRects)if(padded.Overlaps(placed)){collision=true;break;}
                        if(!collision)break;
                    }
                }
                pinRects.Add(pin);
            }
        }
        private void OpenVehicleGroup(int index)
        {
            SwitchTab(DeploymentTab.Vehicles);
            vehicleFilter.AddRange(pinVehicles[index]);
            expandedVehicle=vehicleFilter.Count==1?vehicleFilter[0]:-1;
            FilterLocations();
        }
        private Rect MapLabel(int i)
        {
            var l=mapPins[i];var pin=pinRects[i];float w=deploySmall.CalcSize(new GUIContent(l.Name)).x+12;
            return new Rect(pin.center.x-w/2,pin.yMax+1,w,16);
        }
        private bool IntersectsMarker(int index,Rect r)
        {
            for(int i=0;i<pinRects.Count;i++)if(i!=index && r.Overlaps(pinRects[i]))return true;
            return false;
        }
        private bool ShowMapLabel(int i) => mapPins[i].Id==selectedLocation ||
            ((mapPins[i].Kind=="point" || Over(pinRects[i])) && !IntersectsMarker(i,MapLabel(i)));
        private void DrawDeploymentMap(Rect r)
        {
            var e=Event.current;
            int drag=GUIUtility.GetControlID(FocusType.Passive);
            bool exposed=GUI.enabled && !UnderPanel(e.mousePosition);
            if(exposed && e.type==EventType.ScrollWheel){Zoom(r,e.mousePosition,Mathf.Pow(1.13f,-e.delta.y));e.Use();}
            if(GUIUtility.hotControl==drag && e.type==EventType.MouseDrag)
            {mapCenter+=new Vector2(-e.delta.x,e.delta.y)/MapScale;manualMap=true;BoundView();e.Use();}
            if(GUIUtility.hotControl==drag && e.type==EventType.MouseUp){GUIUtility.hotControl=0;e.Use();}
            Vector2 bl=ScreenToMap(r,new Vector2(0,r.height)),tr=ScreenToMap(r,new Vector2(r.width,0));
            float s=PrototypeLayout.MapSize;
            var uv=new Rect(.5f+bl.x/(2*s),.5f+bl.y/s,(tr.x-bl.x)/(2*s),(tr.y-bl.y)/s);
            GUI.DrawTextureWithTexCoords(r,deploymentAtlas,uv,false);
            if(territory!=null) GUI.DrawTextureWithTexCoords(r,territory,uv,true);
            if(edgeShade==null)
            {
                edgeShade=new Texture2D(1,128,TextureFormat.RGBA32,false);
                var pixels=new Color32[128];
                for(int i=0;i<pixels.Length;i++)
                {
                    float opacity=i/127f;
                    pixels[i]=new Color32(7,13,15,(byte)(203*opacity*opacity));
                }
                edgeShade.SetPixels32(pixels);edgeShade.wrapMode=TextureWrapMode.Clamp;edgeShade.Apply(false,true);
            }
            GUI.DrawTexture(new Rect(0,0,r.width,77),edgeShade);
            GUI.DrawTextureWithTexCoords(new Rect(0,r.height-55,r.width,55),edgeShade,new Rect(0,1,1,-1));
            foreach(var bot in runtime.Bots)
            {
                if(!bot.Alive || bot.Team!=runtime.Player.Team)continue;
                var at=MapToScreen(r,bot.MapPosition);Fill(new Rect(at.x-1.5f,at.y-1.5f,3,3),SquadInk);
            }
            Vector2 other=runtime.Player.Team==PrototypeTeam.Blue?PrototypeLayout.RedBase:PrototypeLayout.BlueBase;
            Vector2 hq=MapToScreen(r,other);Rect enemyHQ=new Rect(hq.x-14,hq.y-14,28,28);
            Symbol(enemyHQ,6,Desk);var enemy=runtime.Player.Team==PrototypeTeam.Blue?Enemy:Friendly;
            Symbol(enemyHQ,7,enemy);Ink(enemyHQ,"HQ",deployBadge,enemy);
            GroupPins(r);
            int selected=mapPins.FindIndex(l=>l.Id==selectedLocation);
            if(exposed && e.type==EventType.MouseDown)
            {
                if(e.button==1 && (!runtime.IsNetworkReplica || runtime.SupportsDeployment))
                {
                    Vector2 pos=ScreenToMap(r,e.mousePosition);
                    runtime.MarkDeploymentMap(runtime.SquadMark(out var mark) && (MapToScreen(r,mark)-e.mousePosition).magnitude<20?(Vector2?)null:pos);
                    e.Use();
                }
                else if(e.button==0)
                {
                    int hit=-1;
                    for(int i=mapPins.Count-1;i>=0;i--)if(Over(pinRects[i])){hit=i;break;}
                    if(selected>=0 && Over(pinRects[selected]))hit=selected;
                    if(hit<0)for(int i=0;i<mapPins.Count;i++)if(ShowMapLabel(i) && Over(MapLabel(i))){hit=i;break;}
                    bool twice=e.clickCount==2;
                    if(hit<0)GUIUtility.hotControl=drag;
                    else if(mapPins[hit].Kind=="vehicle")OpenVehicleGroup(hit);
                    else {Pick(mapPins[hit],false);selected=hit;quickOrder=twice;}
                    e.Use();
                }
            }
            for(int i=0;i<mapPins.Count;i++)if(i!=selected)DrawMapPin(r,i,false);
            if(selected>=0)DrawMapPin(r,selected,true);
            if(runtime.SquadMark(out var waypoint))
            {
                var at=MapToScreen(r,waypoint);Symbol(new Rect(at.x-9,at.y-9,18,18),1,Paper);
            }
            var scale=new Rect(dockRect.x,dockRect.y-26,216,22);
            Fill(scale,new Color32(17,29,30,189));
            float meters=mapZoom>2?25:50;float len=MapScale*meters;
            Fill(new Rect(scale.x+8,scale.y+13,len,1.5f),Paper);
            Ink(new Rect(scale.x+len+13,scale.y,175,22),meters+" m   ·   北 ↑    /    滚轮缩放",deploySmall,Paper);
        }
        private void DrawMapPin(Rect map,int i,bool active)
        {
            var l=mapPins[i];Rect pin=pinRects[i];
            Vector2 world=MapToScreen(map,l.Center),delta=pin.center-world;
            if(delta.sqrMagnitude>6)for(int n=0;n<delta.magnitude;n+=3)
            {var p=world+delta.normalized*n;Fill(new Rect(p.x,p.y,1.6f,1.6f),Secondary);}
            DrawMarker(pin,l,active);
            if(l.Kind=="vehicle" && pinVehicles[i].Count>1)
            {
                var count=new Rect(pin.xMax-4,pin.y-3,18,14);Fill(count,Desk);Ink(count,pinVehicles[i].Count.ToString(),deployBadge,Paper);
            }
            if(active)
            {
                float gap=2+6*(1-Mathf.SmoothStep(0,1,(Time.unscaledTime-pickedAt)/.17f));
                DrawCorners(new Rect(pin.x-gap,pin.y-gap,pin.width+2*gap,pin.height+2*gap),Gold);
            }
            if(ShowMapLabel(i))
            {
                Rect lab=MapLabel(i);Fill(lab,active?Desk:new Color32(17,28,29,193));
                Ink(lab,l.Name,deployBadge,active?Gold:Paper);
            }
        }
        private static void DrawCorners(Rect r,Color tint)
        {
            for(int x=0;x<2;x++)for(int y=0;y<2;y++)
            {
                float px=x==0?r.x:r.xMax-1.4f,py=y==0?r.y:r.yMax-1.4f;
                Fill(new Rect(x==0?px:px-4,py,5.5f,1.4f),tint);
                Fill(new Rect(px,y==0?py:py-4,1.4f,5.5f),tint);
            }
        }
        private void DrawSquadRoster(Rect r)
        {
            Fill(r,Desk);Fill(new Rect(r.x,r.y,2,r.height),SquadInk);
            Ink(new Rect(r.x+10,r.y+3,r.width-51,25),"小队 "+(runtime.DeploymentSquad+1).ToString("00"),deployBody,Paper);
            var join=new Rect(r.xMax-46,r.y+4,41,20);
            int count=runtime.CommanderFor(runtime.Player.Team).Squads.Count;
            if(count>1 && (!runtime.IsNetworkReplica || runtime.SupportsDeployment) && Chip(join,"切换",false))
            {
                runtime.JoinDeploymentSquad((runtime.DeploymentSquad+1)%count);SwitchTab(DeploymentTab.Squad);nextLocationRead=0;rosterOffset=0;
            }
            var e=Event.current;int total=0;foreach(var l in allLocations)if(l.Kind=="squad")total++;
            if(GUI.enabled && Over(r) && e.type==EventType.ScrollWheel){rosterOffset+=e.delta.y>0?1:-1;e.Use();}
            rosterOffset=Mathf.Clamp(rosterOffset,0,Mathf.Max(0,total-4));int row=0;
            foreach(var l in allLocations)
            {
                if(l.Kind!="squad")continue;
                int k=row++-rosterOffset;if(k<0 || k>=4)continue;
                Rect line=new Rect(r.x+5,r.y+31+k*33,r.width-10,32);
                if(l.Id==selectedLocation || Over(line))Fill(line,l.Id==selectedLocation?Chosen:Hover);
                Symbol(new Rect(line.x+1,line.y+2,21,21),l.Leader?2:3,l.Available?SquadInk:Unavailable);
                Ink(new Rect(line.x+25,line.y,line.width-25,16),l.Name,deployBody,Paper);
                Ink(new Rect(line.x+25,line.y+16,line.width-25,14),l.Leader && l.Available?"队长 · 可跟随":l.Reason,deploySmall,StateColor(l));
                if(Hit(line))Pick(l,true);
            }
        }
        private void DrawMapTools(Rect r)
        {
            Fill(r,Desk);float w=r.width/3;
            if(Chip(new Rect(r.x,r.y,w,r.height),"−",false))Zoom(screenRect,MapOrigin,.8f);
            if(Chip(new Rect(r.x+w,r.y,w,r.height),"+",false))Zoom(screenRect,MapOrigin,1.25f);
            if(Chip(new Rect(r.x+2*w,r.y,w,r.height),"全图",false))ResetMap();
        }
        private bool Chip(Rect r,string label,bool active)
        {
            Fill(r,active?Chosen:Over(r)?Hover:Desk);Ink(r,label,deployBadge,active?Gold:Secondary);return Hit(r);
        }
    }
}
