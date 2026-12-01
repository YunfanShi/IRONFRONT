using UnityEngine.UIElements;

namespace Ironfront.UnityPrototype
{
    public sealed partial class PrototypeStartMenuView
    {
        bool editingAttachments;
        IF27Attachments draft;
        readonly Button[][] choices = { new Button[2], new Button[3], new Button[3] };
        static readonly string[][] ChoiceNames = {
            new[] {"原厂红点","PRISM 02 · 2×"},
            new[] {"原厂护木","L1 轻型","S2 稳定"},
            new[] {"原厂 30","Q25 快换","M40 扩容"}
        };
        void BindGunsmith(VisualElement root)
        {
            string[] names={"瞄具","握把","弹匣"};
            for(int slot=0;slot<choices.Length;slot++)
            {
                var row=new VisualElement(); row.AddToClassList("gunsmith-row");
                row.Add(new Label(names[slot]));
                root.Q("gunsmith-rows").Add(row);
                for(int item=0;item<choices[slot].Length;item++)
                {
                    int s=slot, i=item;
                    var button=new Button(()=>SelectAttachment(s,i)) {name=$"part-{s}-{i}",text=ChoiceNames[s][i]};
                    button.AddToClassList("gunsmith-choice");row.Add(button);choices[s][i]=button;
                }
            }
            root.Q<Button>("edit-if27").clicked+=OpenGunsmith;
            root.Q<Button>("gunsmith-apply").clicked+=()=>LeaveGunsmith(true);
        }
        void OpenGunsmith()
        {
            if(selectedSlot!=0 || loadout.primary!=PrototypeWeaponId.Carbine)return;
            draft=loadout.carbine; editingAttachments=true;
            Root.Q("gunsmith").style.display=DisplayStyle.Flex;
            foreach(string id in new[]{"edit-if27","weapon-options","weapon-stats","loadout-picker-done"})
                Root.Q(id).style.display=DisplayStyle.None;
            selectionTitle.text="IF-27 · 武器改装";
            Root.Q<Button>("loadout-picker-close").text="取消";
            DrawAttachments();
            choices[0][(int)draft.optic].Focus();
        }
        void SelectAttachment(int slot,int item)
        {
            var next=draft;
            if(slot==0)next.optic=(IF27Optic)item;
            else if(slot==1)next.grip=(IF27Grip)item;
            else next.magazine=(IF27Magazine)item;
            if(next.Count>2)
            {
                Root.Q<Label>("loadout-picker-hint").text="已装满两件。先把一个配件换回原厂，再选新配件。";
                return;
            }
            draft=next;DrawAttachments();
        }
        void DrawAttachments()
        {
            int[] selected={(int)draft.optic,(int)draft.grip,(int)draft.magazine};
            for(int s=0;s<choices.Length;s++)
                for(int i=0;i<choices[s].Length;i++)choices[s][i].EnableInClassList("selected",selected[s]==i);
            Root.Q<Label>("loadout-picker-hint").text=$"已改装 {draft.Count}/2　·　单人配装预览";
            var image=Root.Q<Image>("gunsmith-preview");
            image.image=preview.WeaponThumbnail(PrototypeWeaponId.Carbine,draft);
            image.scaleMode=UnityEngine.ScaleMode.ScaleToFit;
            var w=draft.Resolve(PrototypeWeaponId.Carbine);
            string grip=draft.grip==IF27Grip.L1?"开镜横移 +12%　腰射散布 +8%":draft.grip==IF27Grip.S2?"开镜横移 −10%　开镜散布 −12%":"原厂握持";
            Root.Q<Label>("gunsmith-effects").text=$"{w.Magazine} 发　·　备弹 {w.Reserve}　·　换弹 {w.ReloadSeconds:0.00} 秒\n{grip}";
        }
        void LeaveGunsmith(bool apply)
        {
            if(apply){loadout.carbine=draft;loadout.Save();}
            editingAttachments=false;
            Root.Q("gunsmith").style.display=DisplayStyle.None;
            Root.Q("loadout-picker-done").style.display=DisplayStyle.Flex;
            Root.Q<Button>("loadout-picker-close").text="返回配装  ×";
            SelectSlot(selectedSlot);Root.Q<Button>("edit-if27").Focus();
        }
    }
}
