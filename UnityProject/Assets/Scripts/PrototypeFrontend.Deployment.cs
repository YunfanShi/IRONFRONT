using System.Collections.Generic;
using UnityEngine;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeFrontend
    {
        private enum DeploymentTab { Positions, Squad, Vehicles }
        private static readonly string[] DeploymentTabs = { "阵地", "小队", "载具" };
        private static readonly Color32 Desk=new Color32(14,23,25,250), Surface=new Color32(23,34,36,244),
            Line=new Color32(68,84,83,230), Hover=new Color32(46,62,63,245), Chosen=new Color32(62,59,45,250),
            Paper=new Color32(244,242,225,255), Secondary=new Color32(187,198,187,255), Gold=new Color32(245,192,102,255),
            Friendly=new Color32(108,215,200,255), Enemy=new Color32(244,135,107,255), SquadInk=new Color32(182,219,143,255),
            Unavailable=new Color32(156,164,159,255);
        private Texture2D deploymentAtlas, symbols;
        private GUIStyle deployTitle, deployHeading, deployBody, deploySmall, deployBadge, deployAction;
        private DeploymentTab deploymentTab;
        private string selectedLocation, notice;
        private PrototypeDeployment.Location chosen;
        private bool selectionLive, confirmHeld, quickOrder, revealSelection, pendingOrder;
        private float nextLocationRead, openedAt, pickedAt, noticeUntil, pendingSince, scrollY, dragStart;
        private int expandedVehicle=-1;
        private List<PrototypeDeployment.Location> allLocations;
        private readonly List<PrototypeDeployment.Location> shownLocations=new List<PrototypeDeployment.Location>();
        private readonly List<PrototypeDeployment.Location> mapPins=new List<PrototypeDeployment.Location>();
        private readonly List<Rect> pinRects=new List<Rect>();
        private readonly List<int> vehicleFilter=new List<int>();
        private readonly List<DisplayRow> displayRows=new List<DisplayRow>();
        private Rect screenRect, headerRect, rosterRect, detailRect, dockRect, toolsRect, listRect, orderRect;
        private const float RowHeight=33f;

        private readonly struct DisplayRow
        {
            public readonly PrototypeDeployment.Location Location;
            public readonly bool Header;
            public DisplayRow(PrototypeDeployment.Location location,bool header=false) { Location=location; Header=header; }
        }
        private void ResetDeployment()
        {
            ResetTacticalView();
            deploymentTab=DeploymentTab.Positions; selectedLocation="BASE"; chosen=default;
            selectionLive=false; allLocations=null; pendingOrder=quickOrder=confirmHeld=false;
            openedAt=pickedAt=Time.unscaledTime; nextLocationRead=scrollY=noticeUntil=0;
            expandedVehicle=-1; vehicleFilter.Clear(); revealSelection=true;
        }
        public void DeploymentRejected()
        {
            pendingOrder=false; nextLocationRead=0;
            ShowDeploymentNotice("位置已变化，请重新确认");
        }
        internal void DeploymentSendFailed()
        {
            pendingOrder=false;
            ShowDeploymentNotice("请求未发出，请检查房间连接");
        }
        private void ShowDeploymentNotice(string message) { notice=message; noticeUntil=Time.unscaledTime+2.5f; }
        private void PrepareDeploymentStyles()
        {
            if(deployTitle!=null) return;
            deploymentAtlas=Resources.Load<Texture2D>("Menu/GreyRidgeDeploymentMap");
            symbols=Resources.Load<Texture2D>("Menu/DeploymentSymbols");
            GUIStyle Style(int size,bool bold,TextAnchor align=TextAnchor.MiddleLeft) => new GUIStyle(GUI.skin.label) {
                fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,alignment=align,
                clipping=TextClipping.Clip,wordWrap=false,padding=new RectOffset() };
            deployTitle=Style(24,true); deployHeading=Style(17,true); deployBody=Style(14,true);
            deploySmall=Style(11,false); deployBadge=Style(12,true,TextAnchor.MiddleCenter); deployAction=Style(17,true);
        }
        private static void Fill(Rect r,Color color)
        {
            color.a*=GUI.color.a; DrawRect(r,QualitySettings.activeColorSpace==ColorSpace.Linear?color.linear:color);
        }
        private static void Ink(Rect r,string value,GUIStyle style,Color color)
        { style.normal.textColor=color; GUI.Label(r,value,style); }
        private static bool Over(Rect r) => r.Contains(Event.current.mousePosition);
        private static bool Hit(Rect r)
        {
            var e=Event.current;
            if(!GUI.enabled || e.type!=EventType.MouseDown || e.button!=0 || !Over(r)) return false;
            e.Use(); return true;
        }
        private static DeploymentTab TabFor(PrototypeDeployment.Location l) =>
            l.Kind=="vehicle"?DeploymentTab.Vehicles:l.Kind=="squad"?DeploymentTab.Squad:DeploymentTab.Positions;
        private static string SeatName(PrototypeDeployment.Location l)
        {
            int split=l.Name.LastIndexOf(" · ",System.StringComparison.Ordinal);
            return split<0?l.Name:l.Name.Substring(split+3);
        }
        private static string Destination(PrototypeDeployment.Location l) => l.Kind=="point" ? l.Id+" · "+l.Name : l.Name;
        private static Color32 StateColor(PrototypeDeployment.Location l) => !l.Available?Unavailable:l.Hazard?Enemy:Friendly;
        private void RefreshChoices(bool vehicles)
        {
            allLocations=runtime.DeploymentOptions(vehicles);
            int i=allLocations.FindIndex(l=>l.Id==selectedLocation);
            selectionLive=i>=0;
            if(selectionLive) chosen=allLocations[i];
            FilterLocations(); nextLocationRead=Time.unscaledTime+.25f;
        }
        private void FilterLocations()
        {
            shownLocations.Clear(); displayRows.Clear();
            int previous=-1;
            foreach(var l in allLocations)
            {
                if(TabFor(l)!=deploymentTab) continue;
                if(l.Kind=="vehicle")
                {
                    if(vehicleFilter.Count>0 && !vehicleFilter.Contains(l.VehicleIndex)) continue;
                    if(previous!=l.VehicleIndex) { displayRows.Add(new DisplayRow(l,true)); previous=l.VehicleIndex; }
                    if(expandedVehicle!=l.VehicleIndex) continue;
                }
                shownLocations.Add(l); displayRows.Add(new DisplayRow(l));
            }
        }
        private void Pick(PrototypeDeployment.Location l,bool reveal)
        {
            if(pendingOrder) return;
            if(selectedLocation!=l.Id) pickedAt=Time.unscaledTime;
            chosen=l; selectedLocation=l.Id; selectionLive=true;
            deploymentTab=TabFor(l);
            if(l.Kind=="vehicle") expandedVehicle=l.VehicleIndex;
            noticeUntil=0; revealSelection=reveal; FilterLocations();
            Vector2 at=MapToScreen(screenRect,l.Center);
            if(reveal && (!screenRect.Contains(at) || UnderPanel(at)) && (manualMap || !MapSafeArea().Contains(at))) FrameLocation(l.Center);
        }
        private void SwitchTab(DeploymentTab tab)
        {
            deploymentTab=tab; scrollY=0; revealSelection=false; vehicleFilter.Clear();
            FilterLocations();
        }
        private void LayoutDeployment(float w,float h)
        {
            screenRect=new Rect(0,0,w,h);
            float m=Mathf.Clamp(w*.019f,16,32), side=Mathf.Clamp(w*.245f,233,305), top=76;
            headerRect=new Rect(m,11,w-2*m,48);
            float cardHeight=Mathf.Clamp(side*.52f,112,156)+49+32+6*RowHeight+55;
            detailRect=new Rect(w-m-side,top,side,Mathf.Min(cardHeight,h-top-17));
            dockRect=new Rect(m,h-75,Mathf.Min(556,detailRect.x-2*m),58);
            int members=0;
            foreach(var l in allLocations) if(l.Kind=="squad") members++;
            rosterRect=new Rect(m,top,Mathf.Clamp(w*.135f,126,161),41+Mathf.Min(members,4)*33);
            toolsRect=new Rect(m,rosterRect.yMax+6,102,25);
        }
        public string DrawDeployment(float width,float height,PrototypeRuntime game,bool includeVehicles,float waiting)
        {
            if(!IsOpen || IsDownedScreen || !redeploy || game==null) return null;
            PrepareDeploymentStyles();
            if(allLocations==null || Time.unscaledTime>=nextLocationRead) RefreshChoices(includeVehicles);
            LayoutDeployment(width,height);
            if(pendingOrder && (Time.unscaledTime-pendingSince>8f || !game.DeploymentConnected))
            {
                pendingOrder=false; ShowDeploymentNotice(game.DeploymentConnected?"房主确认超时，可重试":"房间连接中断");
            }
            bool editing=kitDraft!=null;
            bool confirm=!editing && DeploymentKeys(includeVehicles);
            bool enabled=GUI.enabled; GUI.enabled=enabled && kitDraft==null;
            var original=GUI.color;
            DrawDeploymentMap(screenRect);
            float fade=Mathf.SmoothStep(0,1,(Time.unscaledTime-openedAt)/.18f);
            GUI.color=new Color(original.r,original.g,original.b,original.a*fade);
            DrawCommandHeader(headerRect,game); DrawSquadRoster(rosterRect); DrawMapTools(toolsRect);
            Fill(detailRect,Surface);
            float previewHeight=Mathf.Clamp(detailRect.width*.52f,112,156);
            DrawSelectedPreview(new Rect(detailRect.x,detailRect.y,detailRect.width,previewHeight+45));
            orderRect=new Rect(detailRect.x+8,detailRect.yMax-49,detailRect.width-16,41);
            listRect=Rect.MinMaxRect(detailRect.x+8,detailRect.y+previewHeight+49,detailRect.xMax-8,orderRect.y-6);
            DrawDeploymentLocations(listRect,includeVehicles);
            DrawDeploymentKit(dockRect,includeVehicles);
            string order=DrawDeploymentOrder(orderRect,waiting,confirm || quickOrder,!game.IsNetworkReplica);
            quickOrder=false; GUI.color=original; GUI.enabled=enabled;
            if(kitDraft!=null) DrawKitEditor(width,height);
            return editing?null:order;
        }
        private bool DeploymentKeys(bool editable)
        {
            var ev=Event.current; var key=ev.keyCode;
            bool enter=key==KeyCode.Return || key==KeyCode.KeypadEnter;
            if(ev.type==EventType.KeyUp && enter || !Application.isFocused) confirmHeld=false;
            if(ev.type!=EventType.KeyDown) return false;
            if(enter){ bool first=!confirmHeld; confirmHeld=true; ev.Use(); return first; }
            if(key==KeyCode.Tab)
            {
                int count=editable?3:2;
                SwitchTab((DeploymentTab)(((int)deploymentTab+(ev.shift?count-1:1))%count)); ev.Use();
            }
            if(editable && key==KeyCode.L && !pendingOrder){OpenKit(-1);ev.Use();}
            if(key==KeyCode.Home){ResetMap();ev.Use();}
            if(key==KeyCode.W || key==KeyCode.A || key==KeyCode.S || key==KeyCode.D)
            {SelectInDirection(key==KeyCode.W?Vector2.up:key==KeyCode.S?Vector2.down:key==KeyCode.A?Vector2.left:Vector2.right);ev.Use();}
            if(editable && !pendingOrder && key>=KeyCode.Alpha1 && key<=KeyCode.Alpha4)
            { SelectClass(Classes[(int)key-(int)KeyCode.Alpha1]); ev.Use(); }
            if(key==KeyCode.DownArrow || key==KeyCode.UpArrow)
            {
                if(deploymentTab==DeploymentTab.Vehicles && shownLocations.Count==0 && displayRows.Count>0)
                {expandedVehicle=displayRows[0].Location.VehicleIndex;FilterLocations();}
                if(shownLocations.Count>0)
                {
                    int i=shownLocations.FindIndex(l=>l.Id==selectedLocation);
                    int next=i<0?(key==KeyCode.DownArrow?0:shownLocations.Count-1):Mathf.Clamp(i+(key==KeyCode.DownArrow?1:-1),0,shownLocations.Count-1);
                    Pick(shownLocations[next],true);
                }
                ev.Use();
            }
            return false;
        }
        private void DrawDeploymentLocations(Rect r,bool vehicles)
        {
            int count=vehicles?3:2;
            float tw=r.width/count;
            for(int i=0;i<count;i++)
            {
                Rect tab=new Rect(r.x+i*tw,r.y,tw,28);
                bool active=(int)deploymentTab==i;
                if(Over(tab)) Fill(tab,Hover);
                Ink(tab,DeploymentTabs[i],deployBadge,active?Paper:Secondary);
                Fill(new Rect(tab.x,tab.yMax-2,tw-2,active?2:1),active?Friendly:Line);
                if(Hit(tab)) SwitchTab((DeploymentTab)i);
            }
            float top=r.y+32;
            if(vehicleFilter.Count>0 && deploymentTab==DeploymentTab.Vehicles)
            {
                Rect all=new Rect(r.x,top,r.width,23);
                Ink(all,"‹  全部载具    /    此处 "+vehicleFilter.Count+" 辆",deploySmall,Friendly);
                if(Hit(all)) SwitchTab(DeploymentTab.Vehicles);
                top+=24;
            }
            DrawDeploymentRows(Rect.MinMaxRect(r.x,top,r.xMax,r.yMax));
        }
        private void DrawDeploymentRows(Rect view)
        {
            float content=displayRows.Count*RowHeight,max=Mathf.Max(0,content-view.height);
            if(revealSelection)
            {
                int i=displayRows.FindIndex(r=>!r.Header && r.Location.Id==selectedLocation);
                if(i>=0) scrollY=Mathf.Clamp(scrollY,(i+1)*RowHeight-view.height,i*RowHeight);
                revealSelection=false;
            }
            var e=Event.current;
            if(GUI.enabled && e.type==EventType.ScrollWheel && Over(view)){scrollY+=e.delta.y*15; e.Use();}
            scrollY=Mathf.Clamp(scrollY,0,max);
            if(max>0)
            {
                Rect bar=new Rect(view.xMax-8,view.y,8,view.height);
                float thumb=Mathf.Max(18,bar.height*view.height/content),travel=bar.height-thumb;
                int id=GUIUtility.GetControlID(FocusType.Passive);
                float pos=bar.y+scrollY/max*travel;
                if(Hit(bar)){dragStart=Mathf.Clamp(e.mousePosition.y-pos,0,thumb);GUIUtility.hotControl=id;}
                if(GUIUtility.hotControl==id && e.type==EventType.MouseDrag)
                {scrollY=Mathf.Clamp01((e.mousePosition.y-bar.y-dragStart)/travel)*max;e.Use();}
                if(GUIUtility.hotControl==id && e.type==EventType.MouseUp){GUIUtility.hotControl=0;e.Use();}
                Fill(new Rect(bar.x+4,pos,2,thumb),Secondary);
            }
            GUI.BeginGroup(view);
            float w=view.width-(max>0?9:0);
            for(int i=0;i<displayRows.Count;i++)
            {
                float y=i*RowHeight-scrollY;
                if(y+RowHeight<=0 || y>=view.height) continue;
                var row=displayRows[i];var l=row.Location;
                Rect r=new Rect(0,y,w,RowHeight-1);
                bool active=!row.Header && selectedLocation==l.Id;
                if(active || Over(r)) Fill(r,active?Chosen:Hover);
                if(active) Fill(new Rect(0,y,2,r.height),Gold);
                if(row.Header)
                {
                    int free=0,total=0;
                    foreach(var seat in allLocations)if(seat.VehicleIndex==l.VehicleIndex){total++;if(seat.Available)free++;}
                    Symbol(new Rect(5,y+6,20,20),4,Friendly);
                    Ink(new Rect(31,y,w-86,32),runtime.Vehicles[l.VehicleIndex].VehicleName,deployBody,Paper);
                    Ink(new Rect(w-58,y,58,32),free+"/"+total+(expandedVehicle==l.VehicleIndex?"  −":"  +"),deployBadge,Secondary);
                    if(Hit(r)){expandedVehicle=expandedVehicle==l.VehicleIndex?-1:l.VehicleIndex;FilterLocations();break;}
                    continue;
                }
                string title=l.Kind=="vehicle"?SeatName(l):l.Name;
                float inset=l.Kind=="vehicle"?11:0;
                DrawMarker(new Rect(4+inset,y+5,22,22),l,active);
                Ink(new Rect(31+inset,y,w-39-inset,19),title,deployBody,active?Paper:l.Available?Paper:Secondary);
                string status=active?"已选位置":l.Reason;
                Ink(new Rect(31+inset,y+18,w-39-inset,13),status,deploySmall,active?Gold:StateColor(l));
                bool twice=e.clickCount==2;
                if(Hit(r)){Pick(l,true);quickOrder=twice;break;}
            }
            if(displayRows.Count==0) Ink(new Rect(5,4,w,25),"暂无部署位置",deploySmall,Secondary);
            GUI.EndGroup();
        }
        private bool SelectedAvailable => selectionLive && chosen.Available;
        private string ChoiceReason()
        {
            if(!selectionLive) return chosen.Kind=="beacon"?"信标已消耗或撤除":chosen.Kind=="squad"?"队友已离开小队":"部署位置已失效";
            if(chosen.Kind=="vehicle" && chosen.Reason=="座位已占用")return SeatName(chosen)+"已被占用";
            return chosen.Leader && chosen.Available?"跟随队长 · 部署等待缩短 5 秒":chosen.Reason;
        }
        private string DrawDeploymentOrder(Rect r,float waiting,bool confirm,bool local)
        {
            if(selectionLive && (local || runtime.SupportsDeployment)) waiting=PrototypeDeployment.Remaining(waiting,chosen);
            bool ready=SelectedAvailable && waiting<=0 && !pendingOrder;
            string title=pendingOrder?"等待房主确认":!SelectedAvailable?"此位置无法部署":
                waiting>0?Mathf.CeilToInt(waiting)+" 秒后可部署":"部署至 "+Destination(chosen);
            Fill(r,ready?new Color32(58,106,96,255):Desk);
            Fill(new Rect(r.x,r.y,3,r.height),ready?Friendly:Line);
            Ink(new Rect(r.x+10,r.y,r.width-42,r.height),title,title.Length>16?deployBody:deployAction,ready?Paper:Secondary);
            Ink(new Rect(r.xMax-31,r.y,27,r.height),"↵",deployBadge,ready?Paper:Secondary);
            bool clicked=GUI.Button(r,GUIContent.none,GUIStyle.none);
            if(!ready || !GUI.enabled || (!clicked && !confirm))return null;
            if(!local){pendingOrder=true;pendingSince=Time.unscaledTime;}
            return selectedLocation;
        }
    }
}
