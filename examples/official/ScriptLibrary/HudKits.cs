/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar.Script;
using Sansar.Simulation;

namespace ScriptLibrary.Hud
{
    /// <summary>A bottom-centered row of equal fixed-size buttons in either layer scope; default cells are 160 by 44, gap 8, inset 24.</summary>
    /// <remarks>Spacing scale: 4/8/16/24 logical units. Returned buttons remain editable. Broadcast callbacks identify the acting player and never assign shared state. Dispose removes only kit-owned Stack, buttons and subscriptions.</remarks>
    public sealed class ButtonRow : IDisposable
    {
        private readonly ButtonGroup group;
        public ButtonRow(HudLayer layer, HudLayout layout = null, float spacing = 8)
        { group = new ButtonGroup(layer, layout, spacing, false); }
        public HudButton Add(string text, Action<HudClickData> onClick, HudButtonStyle style = HudButtonStyle.Secondary)
        { return group.Add(text, onClick, style); }
        public void Dispose() { group.Dispose(); }
    }

    /// <summary>A right-centered column of equal fixed-size buttons in either layer scope; default cells are 160 by 44, gap 8, inset 24.</summary>
    /// <remarks>Uses PlatformSafe. Dispose removes kit-owned buttons and subscriptions, preserving the caller's layer.</remarks>
    public sealed class ButtonMenu : IDisposable
    {
        private readonly ButtonGroup group;
        public ButtonMenu(HudLayer layer, HudLayout layout = null, float spacing = 8)
        { group = new ButtonGroup(layer, layout, spacing, true); }
        public HudButton Add(string text, Action<HudClickData> onClick, HudButtonStyle style = HudButtonStyle.Secondary)
        { return group.Add(text, onClick, style); }
        public void Dispose() { group.Dispose(); }
    }

    internal sealed class ButtonGroup : IDisposable
    {
        private readonly HudLayer layer;
        private readonly HudLayout layout;
        private readonly HudStack stack;
        private readonly List<HudButton> buttons = new List<HudButton>();
        private readonly List<IEventSubscription> subscriptions = new List<IEventSubscription>();
        private bool disposed;
        internal ButtonGroup(HudLayer layer, HudLayout layout, float spacing, bool vertical)
        {
            if (layer == null) throw new ArgumentNullException(nameof(layer));
            if (!Finite(spacing) || spacing < 0 || spacing > 256) throw new ArgumentException("Spacing must be finite in 0..256.");
            this.layer = layer;
            this.layout = Copy(layout ?? new HudLayout { Width=160, Height=44,
                Anchor=vertical ? HudAnchor.CenterRight : HudAnchor.BottomCenter,
                Pivot=vertical ? HudAnchor.CenterRight : HudAnchor.BottomCenter,
                OffsetX=vertical ? -24 : 0, OffsetY=vertical ? 0 : -24, SafeArea=HudSafeArea.PlatformSafe });
            if (!Finite(this.layout.OffsetX) || !Finite(this.layout.OffsetY) || !Finite(this.layout.Width) ||
                !Finite(this.layout.Height) || this.layout.Width < 44 || this.layout.Height < 44 ||
                (uint)this.layout.Anchor > 8 || (uint)this.layout.Pivot > 8 || (uint)this.layout.SafeArea > 2)
                throw new ArgumentException("Button layout requires finite dimensions at least 44 and valid anchors/safe area.");
            stack = layer.CreateStack(this.layout);
            try
            {
                stack.Orientation = vertical ? HudStackOrientation.Vertical : HudStackOrientation.Horizontal;
                stack.Spacing = spacing; stack.AutoSize = true;
                stack.CrossAlignment = vertical ? HudCrossAlignment.Stretch : HudCrossAlignment.Start;
                stack.Visible = true;
            }
            catch { stack.Remove(); throw; }
        }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static HudLayout Copy(HudLayout value)
        {
            return new HudLayout { Anchor=value.Anchor, Pivot=value.Pivot, OffsetX=value.OffsetX, OffsetY=value.OffsetY,
                Width=value.Width, Height=value.Height, SafeArea=value.SafeArea };
        }
        internal HudButton Add(string text, Action<HudClickData> onClick, HudButtonStyle style)
        {
            if (disposed) throw new ObjectDisposedException(GetType().Name);
            if (onClick == null) throw new ArgumentNullException(nameof(onClick));
            HudButton button = layer.CreateButton(new HudLayout { Width=layout.Width, Height=layout.Height,
                Anchor=HudAnchor.TopLeft, Pivot=HudAnchor.TopLeft, SafeArea=layout.SafeArea });
            IEventSubscription subscription = null;
            try
            {
                button.Text = text; button.Style = style; button.Parent = stack; button.ChildOrder = buttons.Count;
                subscription = button.SubscribeToClick(onClick);
                button.Visible = true;
                buttons.Add(button); subscriptions.Add(subscription);
                return button;
            }
            catch
            {
                if (subscription != null) subscription.Unsubscribe();
                Remove(button); throw;
            }
        }
        internal static void Remove(HudButton button) { try { button.Remove(); } catch (InvalidOperationException) { } }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (IEventSubscription subscription in subscriptions) subscription.Unsubscribe();
            subscriptions.Clear();
            foreach (HudButton button in buttons) Remove(button);
            buttons.Clear();
            try { stack.Remove(); } catch (InvalidOperationException) { }
        }
    }

    // Shared construction helpers attach immediately and remove a failed child,
    // so constructor cleanup can always retire the complete owned subtree.
    internal static class KitParts
    {
        // RequestFocus is the existing public scope boundary. An empty hidden
        // Panel cannot mint a modal token: private rejects eligibility with
        // ArgumentException, while broadcast/invalid ownership rejects scope
        // with InvalidOperationException. Validate before attaching any children.
        internal static void RequirePrivateLayer(HudLayer layer)
        {
            HudPanel probe=layer.CreatePanel();
            try { RequirePrivatePanel(probe); }
            finally { Remove(probe.Remove); }
        }

        internal static void RequirePrivatePanel(HudPanel panel)
        {
            try { panel.RequestFocus(); }
            catch (ArgumentException) { }
        }

        internal static string Decimal(int value)
        {
            long remaining=value; bool negative=remaining<0; if (negative) remaining=-remaining;
            string result="";
            do { result=(char)('0'+remaining%10)+result; remaining/=10; } while (remaining!=0);
            return negative ? "-"+result : result;
        }
        internal static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        internal static void TextValue(string value, string name, int max, bool nonempty = false)
        {
            if (value == null) throw new ArgumentNullException(name);
            int count=0;
            for (int i=0;i<value.Length;++i)
            {
                char c=value[i];
                if (c=='\0' || ++count>max) throw new ArgumentException("Invalid literal text or Unicode scalar limit.",name);
                if (char.IsHighSurrogate(c))
                { if (++i==value.Length || !char.IsLowSurrogate(value[i])) throw new ArgumentException("Invalid Unicode.",name); }
                else if (char.IsLowSurrogate(c)) throw new ArgumentException("Invalid Unicode.",name);
            }
            if (nonempty && count==0) throw new ArgumentException("Value must be nonempty.",name);
        }
        internal static void IconValue(string value)
        {
            TextValue(value,"icon",64);
            foreach (char c in value) if (!(c>='a' && c<='z') && !(c>='0' && c<='9') && c!='-')
                throw new ArgumentException("Use a built-in icon alias.","icon");
        }
        internal static void Colour(Sansar.Color c)
        {
            if (!Finite(c.R) || !Finite(c.G) || !Finite(c.B) || !Finite(c.A) ||
                c.R<0 || c.R>1 || c.G<0 || c.G>1 || c.B<0 || c.B>1 || c.A<0 || c.A>1)
                throw new ArgumentException("Colour channels must be finite in 0..1.");
        }
        internal static HudLayout Rect(float x,float y,float width,float height)
        { return new HudLayout { OffsetX=x,OffsetY=y,Width=width,Height=height,SafeArea=HudSafeArea.PlatformSafe }; }
        internal static HudLayout Center(float width,float height)
        { return new HudLayout { Anchor=HudAnchor.Center,Pivot=HudAnchor.Center,Width=width,Height=height,SafeArea=HudSafeArea.PlatformSafe }; }
        // A refused image must not stop the kit: the built-in Icon stays and the platform
        // logs one HUD warning per cause. Drop older art so it never shows for another item.
        internal static bool Image(HudButton button,TextureResource image)
        {
            if (image!=null) try { button.SetImage(image); return true; } catch (InvalidOperationException) { }
            button.ClearImage(); return false;
        }
        internal static bool SameImage(TextureResource a,TextureResource b)
        {
            if (a==null || b==null) return false;
            try { return Object.ReferenceEquals(a,b) || a.ResourceId==b.ResourceId; }
            catch (NullReferenceException) { return false; } // A disposed resource has no ID.
        }
        internal static void Remove(Action remove) { try { remove(); } catch (InvalidOperationException) { } }
        internal static void Unsubscribe(List<IEventSubscription> subscriptions)
        { foreach (IEventSubscription s in subscriptions) s.Unsubscribe(); subscriptions.Clear(); }
        internal static HudButton Button(HudLayer layer,IHudContainer parent,HudLayout layout,string text,HudButtonVariant variant=HudButtonVariant.Default)
        {
            HudButton b=layer.CreateButton(layout,variant);
            try { b.Parent=parent; b.Text=text; b.Style=HudButtonStyle.Secondary; b.Visible=true; return b; }
            catch { Remove(b.Remove); throw; }
        }
        internal static HudText Text(HudLayer layer,IHudContainer parent,HudLayout layout,string value,float size=20)
        {
            HudText t=layer.CreateText(layout);
            try { t.Parent=parent; t.Text=value; t.FontSize=size; t.Visible=true; return t; }
            catch { Remove(t.Remove); throw; }
        }
    }

    /// <summary>An immutable inventory display snapshot. Game storage and validation remain with the creator.</summary>
    public sealed class InventoryItem
    {
        public InventoryItem(string id,string name,string icon,int count,Sansar.Color rarityColor,
            string description,int rarityPips=0,string category="",TextureResource image=null)
        {
            KitParts.TextValue(id,nameof(id),64,true); KitParts.TextValue(name,nameof(name),160);
            KitParts.IconValue(icon); KitParts.TextValue(description,nameof(description),256); KitParts.TextValue(category,nameof(category),32);
            KitParts.Colour(rarityColor);
            if (count<1 || rarityPips<0 || rarityPips>4) throw new ArgumentException("Count must be positive and rarity pips in 0..4.");
            Id=id; Name=name; Icon=icon; Count=count; RarityColor=rarityColor; Description=description; RarityPips=rarityPips; Category=category; Image=image;
        }
        public string Id { get; }
        public string Name { get; }
        public string Icon { get; }
        /// <summary>Optional creator item art; Icon shows instead if the image is refused or fails to load.</summary>
        public TextureResource Image { get; }
        public int Count { get; }
        public Sansar.Color RarityColor { get; }
        public string Description { get; }
        public int RarityPips { get; }
        public string Category { get; }
    }

    /// <summary>A private horizontal minus/value/plus Stack. Endpoints clamp; only user changes raise Changed.</summary>
    public sealed class Stepper : IDisposable
    {
        private readonly int min,max,step;
        private int value;
        private bool disposed;
        private HudButton minus,plus;
        private HudText label;
        private readonly List<IEventSubscription> subscriptions=new List<IEventSubscription>();
        public HudStack Root { get; private set; }
        public event Action<int,HudClickData> Changed;
        public Stepper(HudLayer layer,int min,int max,int value=0,int step=1,HudLayout layout=null)
        {
            if (layer==null) throw new ArgumentNullException(nameof(layer));
            if (min>max || step<=0) throw new ArgumentException("Require min <= max and step > 0.");
            KitParts.RequirePrivateLayer(layer);
            this.min=min; this.max=max; this.step=step;
            try
            {
                Root=layer.CreateStack(layout ?? KitParts.Center(264,44));
                Root.Orientation=HudStackOrientation.Horizontal; Root.Spacing=8; Root.AutoSize=true; Root.CrossAlignment=HudCrossAlignment.Center;
                minus=KitParts.Button(layer,Root,KitParts.Rect(0,0,44,44),"-"); minus.ChildOrder=0;
                label=KitParts.Text(layer,Root,KitParts.Rect(0,0,160,44),""); label.ChildOrder=1; label.Alignment=HudAlignment.Center;
                plus=KitParts.Button(layer,Root,KitParts.Rect(0,0,44,44),"+"); plus.ChildOrder=2;
                subscriptions.Add(minus.SubscribeToClick(data => Change(-1,data)));
                subscriptions.Add(plus.SubscribeToClick(data => Change(1,data)));
                Value=value; Root.Visible=true;
            }
            catch { Dispose(); throw; }
        }
        public int Value
        {
            get { Alive(); return value; }
            set { Alive(); this.value=Math.Max(min,Math.Min(max,value)); Refresh(); }
        }
        private void Alive() { if (disposed) throw new ObjectDisposedException(nameof(Stepper)); }
        private void Refresh()
        {
            label.Text=KitParts.Decimal(value);
            minus.Enabled=value>min; plus.Enabled=value<max;
        }
        private void Change(int direction,HudClickData data)
        {
            if (disposed) return;
            int next=(int)Math.Max((long)min,Math.Min((long)max,(long)value+(long)direction*step));
            if (next==value) return;
            Value=next; var callback=Changed; if (callback!=null) callback(value,data);
        }
        public void Dispose()
        {
            if (disposed) return; disposed=true; KitParts.Unsubscribe(subscriptions);
            if (Root!=null) KitParts.Remove(Root.Remove); Changed=null;
        }
    }

    /// <summary>A private native Panel with title, message, close and editable action Stack. Actions never auto-close.</summary>
    public sealed class Dialog : IDisposable
    {
        private readonly HudLayer layer;
        private HudStack actions;
        private bool disposed,shown;
        private int actionOrder;
        private readonly List<HudButton> buttons=new List<HudButton>();
        private readonly List<IEventSubscription> subscriptions=new List<IEventSubscription>();
        public HudPanel Panel { get; private set; }
        public event Action Closed;
        public Dialog(HudLayer layer,string title,string message,HudLayout layout=null)
        {
            if (layer==null) throw new ArgumentNullException(nameof(layer));
            KitParts.TextValue(title,nameof(title),256); KitParts.TextValue(message,nameof(message),256); this.layer=layer;
            try
            {
                Panel=layer.CreatePanel(layout ?? KitParts.Center(480,320)); KitParts.RequirePrivatePanel(Panel); Panel.Padding=24; // Layout-coupled 24-unit inset.
                HudButton close=KitParts.Button(layer,Panel,new HudLayout { Anchor=HudAnchor.TopRight,Pivot=HudAnchor.TopRight,Width=44,Height=44,SafeArea=HudSafeArea.PlatformSafe },"X");
                close.Text=""; close.Icon="close"; close.Style=HudButtonStyle.Quiet; close.Tooltip="Close";
                subscriptions.Add(close.SubscribeToClick(data => UserClose()));
                KitParts.Text(layer,Panel,KitParts.Rect(0,0,Panel.Layout.Width-116,44),title,28);
                KitParts.Text(layer,Panel,KitParts.Rect(0,60,Panel.Layout.Width-48,120),message);
                actions=layer.CreateStack(new HudLayout { Anchor=HudAnchor.BottomLeft,Pivot=HudAnchor.BottomLeft,Width=Panel.Layout.Width-48,Height=44,SafeArea=HudSafeArea.PlatformSafe });
                actions.Parent=Panel; actions.Spacing=8; actions.AutoSize=true; actions.Visible=true;
                subscriptions.Add(layer.SubscribeToDismissed(data => UserClose()));
            }
            catch { Dispose(); throw; }
        }
        private void Alive() { if (disposed) throw new ObjectDisposedException(nameof(Dialog)); }
        public HudButton AddAction(string text,Action<HudClickData> callback,HudButtonStyle style=HudButtonStyle.Secondary)
        {
            Alive(); if (callback==null) throw new ArgumentNullException(nameof(callback)); KitParts.TextValue(text,nameof(text),256);
            if ((uint)style>3) throw new ArgumentException("Unknown Button style.",nameof(style));
            HudButton b=KitParts.Button(layer,actions,KitParts.Rect(0,0,120,44),text);
            IEventSubscription subscription=null;
            try
            {
                b.Style=style; b.ChildOrder=actionOrder;
                subscription=b.SubscribeToClick(data => { if (!disposed && shown) callback(data); });
                subscriptions.Add(subscription); buttons.Add(b); ++actionOrder; return b;
            }
            catch { if (subscription!=null) subscription.Unsubscribe(); KitParts.Remove(b.Remove); throw; }
        }
        public void Show(bool requestFocus=true)
        {
            Alive(); bool newlyShown=!shown; Panel.Visible=true; shown=true;
            if (newlyShown && requestFocus) Panel.RequestFocus();
        }
        public void Hide() { Alive(); Panel.Visible=false; shown=false; }
        private void UserClose()
        {
            if (disposed || !shown) return; Hide(); var callback=Closed; if (callback!=null) callback();
        }
        public void Dispose()
        {
            if (disposed) return; disposed=true; shown=false; KitParts.Unsubscribe(subscriptions);
            foreach (HudButton b in buttons) KitParts.Remove(b.Remove); buttons.Clear();
            if (actions!=null) KitParts.Remove(actions.Remove);
            if (Panel!=null) KitParts.Remove(Panel.Remove); Closed=null;
        }
    }

    /// <summary>Private Native inventory presentation: immutable records, one retained page, filters and request-only actions.</summary>
    /// <remarks>Selected/UseRequested/DropRequested carry ordinary trusted Click data. Validate ownership, counts and game rules before replacing snapshots.
    /// Description lines containing a double space separate a stat label from its value; other lines form prose.
    /// Prose is clipped to its allotted box above the stats. Only stat rows that fit above Use/Drop are shown.</remarks>
    public sealed class InventoryGrid : IDisposable
    {
        private readonly HudLayer layer;
        private readonly int columns,rows;
        private readonly float gridWidth,gridHeight,bodyHeight;
        private bool disposed,shown;
        private long viewEpoch,filterEpoch;
        private string filter="All";
        private bool dragEnabled;
        private const int InventoryDragChannel=0;
        private sealed class CellBinding
        {
            internal HudButton Button;
            internal InventoryItem Item;
            internal int Index;
            internal long Epoch;
        }
        private sealed class EquipBinding
        {
            internal HudButton Target;
            internal bool Draggable,DropEnabled;
            internal int Channel;
            internal IEventSubscription Subscription;
        }
        private readonly List<CellBinding> cellBindings=new List<CellBinding>();
        private readonly Dictionary<string,EquipBinding> equipTargets=new Dictionary<string,EquipBinding>(StringComparer.Ordinal);
        // Released targets remain borrowed descendants until teardown; never remove them with owned ancestors.
        private readonly HashSet<HudButton> borrowedEquipTargets=new HashSet<HudButton>();
        /// <summary>Requests only: scripts validate and publish new SetItems data. The index addresses original SetItems order; an empty trailing cell appends at Count.</summary>
        public event Action<InventoryItem,int,HudDragData> MoveRequested;
        /// <summary>Requests an item equip into an ordinal borrowed slot; no inventory mutation is performed.</summary>
        public event Action<InventoryItem,string,HudDragData> EquipRequested;
        public void EnableDrag(bool enabled=true)
        {
            Alive(); if (dragEnabled==enabled && pageComplete) return;
            dragEnabled=enabled; RenderPage(SelectedId);
            foreach (var pair in equipTargets) ConfigureEquip(pair.Key,pair.Value);
        }
        public void BindEquipTarget(string slotId,HudButton target)
        {
            Alive(); KitParts.TextValue(slotId,nameof(slotId),32,true);
            if (target==null) throw new ArgumentNullException(nameof(target));
            detailIcon.ValidateDragTarget(target);
            foreach (var pair in equipTargets)
                if (!StringComparer.Ordinal.Equals(pair.Key,slotId) && Object.ReferenceEquals(pair.Value.Target,target))
                    throw new InvalidOperationException("An equip target is already borrowed by another slot.");
            EquipBinding prior;
            if (equipTargets.TryGetValue(slotId,out prior) && Object.ReferenceEquals(prior.Target,target)) return;
            var binding=new EquipBinding { Target=target,Draggable=target.Draggable,DropEnabled=target.DropEnabled,Channel=target.DragChannel };
            // Validate the complete replacement before releasing the existing binding.
            try { ConfigureEquip(slotId,binding); }
            catch { RestoreEquip(binding); throw; }
            if (prior!=null) { equipTargets.Remove(slotId); RestoreEquip(prior); }
            equipTargets.Add(slotId,binding);
            borrowedEquipTargets.Add(target);
        }
        public void UnbindEquipTarget(string slotId)
        {
            Alive(); KitParts.TextValue(slotId,nameof(slotId),32,true);
            EquipBinding binding;
            if (equipTargets.TryGetValue(slotId,out binding)) { equipTargets.Remove(slotId); RestoreEquip(binding); }
        }
        private void ConfigureEquip(string slotId,EquipBinding binding)
        {
            if (binding.Subscription!=null) { binding.Subscription.Unsubscribe(); binding.Subscription=null; }
            binding.Target.Draggable=false; binding.Target.DragChannel=InventoryDragChannel; binding.Target.DropEnabled=dragEnabled;
            if (!dragEnabled) return;
            binding.Subscription=binding.Target.SubscribeToDrop(data =>
            {
                EquipBinding current;
                if (disposed || !shown || !dragEnabled || !equipTargets.TryGetValue(slotId,out current) || !Object.ReferenceEquals(current,binding)) return;
                CellBinding source=FindSource(data);
                var callback=EquipRequested;
                if (source!=null && callback!=null) callback(source.Item,slotId,data);
            });
        }
        private void DetachBorrowedTarget(HudButton target)
        {
            try
            {
                for (IHudContainer parent=target.Parent;parent!=null;)
                {
                    if (Object.ReferenceEquals(parent,Panel) || Object.ReferenceEquals(parent,Grid) || (Scroll!=null && Object.ReferenceEquals(parent,Scroll)))
                    { target.Parent=null; return; }
                    var panel=parent as HudPanel; var stack=parent as HudStack; var grid=parent as HudGrid; var scroll=parent as HudScroll;
                    parent=panel!=null ? panel.Parent : stack!=null ? stack.Parent : grid!=null ? grid.Parent : scroll!=null ? scroll.Parent : null;
                }
            }
            catch (InvalidOperationException) { }
        }
        private static void RestoreEquip(EquipBinding binding)
        {
            if (binding.Subscription!=null) { binding.Subscription.Unsubscribe(); binding.Subscription=null; }
            try { binding.Target.Draggable=binding.Draggable; binding.Target.DropEnabled=binding.DropEnabled; binding.Target.DragChannel=binding.Channel; }
            catch (InvalidOperationException) { } // A removed borrowed target stays removed.
        }
        private CellBinding FindSource(HudDragData data)
        {
            foreach (CellBinding binding in cellBindings)
                if (binding.Item!=null && binding.Epoch==viewEpoch && binding.Button.MatchesDragSource(data)) return binding;
            return null;
        }
        private void Move(CellBinding target,HudDragData data)
        {
            if (disposed || !shown || !dragEnabled || target.Epoch!=viewEpoch) return;
            CellBinding source=FindSource(data);
            if (source==null || Object.ReferenceEquals(source,target)) return;
            var callback=MoveRequested; if (callback!=null) callback(source.Item,target.Index,data);
        }
        private List<InventoryItem> items=new List<InventoryItem>();
        private readonly List<HudButton> cells=new List<HudButton>(),tabs=new List<HudButton>();
        private readonly List<IEventSubscription> subscriptions=new List<IEventSubscription>(),cellSubscriptions=new List<IEventSubscription>(),
            tabSubscriptions=new List<IEventSubscription>(),actionSubscriptions=new List<IEventSubscription>(),pageSubscriptions=new List<IEventSubscription>();
        private HudStack filters,pagingRow;
        private HudText detailName,description,rarity,currency,gems,weight,pageLabel;
        private HudImage coinIcon,gemIcon;
        private readonly List<HudText> statTexts=new List<HudText>();
        private readonly List<HudPanel> statLines=new List<HudPanel>();
        private HudProgress weightBar;
        private HudButton detailIcon,use,drop,previous,next;
        private InventoryItem selected;
        private TextureResource detailImage;
        public HudPanel Panel { get; private set; }
        public HudGrid Grid { get; private set; }
        public HudScroll Scroll { get; private set; }
        private const float ScrollRailReserve=34f;
        private int scrollPageSize=64;
        private bool pageComplete=true;
        private int WindowSize { get { return Scroll==null ? columns*rows : scrollPageSize; } }
        private float GridSlotWidth { get { return Scroll==null ? gridWidth : gridWidth+ScrollRailReserve; } }
        private float SideX { get { return GridSlotWidth+24f; } }
        private float SideWidth { get { return Scroll==null ? Panel.Layout.Width-48f-SideX : Math.Max(160f,Panel.Layout.Width-48f-SideX); } }
        private void LayoutDetails()
        {
            float side=SideX,sideWidth=SideWidth;
            detailIcon.Layout=KitParts.Rect(side,96,96,96);
            rarity.Layout=KitParts.Rect(side+112,96,sideWidth-112,28);
            detailName.Layout=KitParts.Rect(side+112,128,sideWidth-112,64);
            description.Layout=KitParts.Rect(side,208,sideWidth,Math.Max(44,bodyHeight-208));
        }
        public void SetScrolling(bool enabled,int pageSize=64)
        {
            Alive();
            if (pageSize<1 || pageSize>64) throw new ArgumentException("Scrolling page size must be 1..64.",nameof(pageSize));
            if (pageComplete && (Scroll!=null)==enabled && (!enabled || scrollPageSize==pageSize)) return;
            string preserve=SelectedId;
            if (enabled && Scroll==null)
            {
                HudScroll created=null; HudLayout oldLayout=Grid.Layout;
                try
                {
                    created=layer.CreateScroll(KitParts.Rect(0,96,gridWidth+ScrollRailReserve,gridHeight));
                    created.Padding=0; created.Parent=Panel; created.Visible=true;
                    Grid.Parent=created; Grid.Layout=KitParts.Rect(0,0,gridWidth,gridHeight);
                    Scroll=created; LayoutDetails();
                }
                catch
                {
                    if (created!=null)
                    {
                        Grid.Parent=Panel; Grid.Layout=oldLayout; Scroll=null; LayoutDetails(); KitParts.Remove(created.Remove);
                    }
                    throw;
                }
            }
            else if (!enabled && Scroll!=null)
            {
                HudScroll removed=Scroll;
                Grid.Parent=Panel; Grid.Layout=KitParts.Rect(0,96,gridWidth,gridHeight);
                Scroll=null; LayoutDetails(); removed.Remove();
            }
            scrollPageSize=pageSize; Page=0; RenderPage(preserve);
        }
        public string SelectedId { get { return selected==null ? null : selected.Id; } }
        public int Page { get; private set; }
        public int PageCount { get; private set; }
        public event Action<InventoryItem,HudClickData> Selected,UseRequested,DropRequested;
        public event Action Closed;
        public InventoryGrid(HudLayer layer,HudLayout layout=null,int columns=5,int rows=5)
        {
            if (layer==null) throw new ArgumentNullException(nameof(layer));
            if (columns<1 || columns>8 || rows<1 || rows>8 || columns*rows>64) throw new ArgumentException("Require 1..8 columns/rows and at most 64 cells.");
            this.layer=layer; this.columns=columns; this.rows=rows; gridWidth=columns*76+(columns-1)*10; gridHeight=rows*76+(rows-1)*10; bodyHeight=Math.Max(420,gridHeight);
            PageCount=1;
            try
            {
                Panel=layer.CreatePanel(layout ?? KitParts.Center(Math.Max(880,gridWidth+432),Math.Max(672,bodyHeight+252))); KitParts.RequirePrivatePanel(Panel); Panel.Padding=24;
                HudButton close=KitParts.Button(layer,Panel,new HudLayout { Anchor=HudAnchor.TopRight,Pivot=HudAnchor.TopRight,Width=44,Height=44,SafeArea=HudSafeArea.PlatformSafe },"X");
                close.Text=""; close.Icon="close"; close.Style=HudButtonStyle.Quiet; close.Tooltip="Close";
                subscriptions.Add(close.SubscribeToClick(data => UserClose()));
                HudStack header=layer.CreateStack(KitParts.Rect(0,0,Panel.Layout.Width-116,44)); header.Parent=Panel;
                header.AutoSize=true; header.CrossAlignment=HudCrossAlignment.Center; header.Spacing=4; header.Visible=true;
                KitParts.Text(layer,header,KitParts.Rect(0,0,160,44),"Backpack",28).ChildOrder=0;
                filters=layer.CreateStack(KitParts.Rect(0,0,Panel.Layout.Width-280,44)); filters.Parent=header; filters.ChildOrder=1;
                filters.SelectionMode=HudSelectionMode.Single; filters.AutoSize=true; filters.Spacing=8; filters.Visible=true;
                float contentWidth=Panel.Layout.Width-48f,contentHeight=Panel.Layout.Height-48f;
                Divider(0,80,contentWidth);
                Grid=layer.CreateGrid(KitParts.Rect(0,96,gridWidth,gridHeight)); Grid.Parent=Panel; Grid.Columns=columns; Grid.Gap=10; Grid.Visible=true; // Matches gridWidth/gridHeight.
                float side=SideX,sideWidth=SideWidth;
                detailIcon=KitParts.Button(layer,Panel,KitParts.Rect(side,96,96,96),"",HudButtonVariant.Slot); detailIcon.Enabled=false;
                rarity=KitParts.Text(layer,Panel,KitParts.Rect(side+112,96,sideWidth-112,28),"",16);
                detailName=KitParts.Text(layer,Panel,KitParts.Rect(side+112,128,sideWidth-112,64),"",24);
                description=KitParts.Text(layer,Panel,KitParts.Rect(side,208,sideWidth,Math.Max(44,bodyHeight-208)),"",18);
                // Flow paging and currency/gems/weight in a measured horizontal pagingPair
                // (CrossAlignment.End) while keeping weightBar directly on Panel at its
                // exact 100% baseline (weightX+184, bodyHeight+152, width=contentWidth-weightX-184).
                // At scale 1.0, pagingRow is 44 tall at bodyHeight+128..+172 so metaRow
                // (OffsetY=-2) lands at bodyHeight+142..+170, leaving a 4-unit horizontal gap
                // before weightBar (exact legacy rectangles). At smaller scales (<0.7333),
                // pagingRow grows to 66.2/73.3/88 tall; pagingPair's bottom moves down to
                // bodyHeight+172..contentHeight, shifting metaRow cleanly below weightBar's
                // bottom (bodyHeight+158) so weightBar stays full-width, unclipped and
                // un-overflowed with exact fill fraction weight/capacity.
                // When >= 88 units fit below the legacy divider (default 672-tall: 93 units), keep
                // the divider fixed at bodyHeight+110; when tighter (656-tall: 77 units), put both
                // divider and footerRow in a bottom-anchored vertical footerRegion so scale 1.0
                // preserves every exact legacy rectangle while scale 0.5 lifts the divider cleanly
                // above the 88-tall paging row and below the Grid.
                float currencyX=Math.Max(264+20,side-160),weightX=currencyX+160;
                bool tallFooter=contentHeight>=bodyHeight+199f;
                float pagingFloorH=Math.Max(44f,contentHeight-(bodyHeight+128f));
                HudStack pagingPair;
                if (tallFooter)
                {
                    Divider(0,bodyHeight+110,contentWidth);
                    HudStack footerRow=layer.CreateStack(new HudLayout
                    {
                        Anchor=HudAnchor.BottomLeft,
                        Pivot=HudAnchor.BottomLeft,
                        OffsetX=0f,
                        OffsetY=0f,
                        Width=contentWidth,
                        Height=44f,
                        SafeArea=HudSafeArea.PlatformSafe
                    });
                    footerRow.Parent=Panel; footerRow.Orientation=HudStackOrientation.Horizontal;
                    footerRow.CrossAlignment=HudCrossAlignment.Start; footerRow.Spacing=0f; footerRow.AutoSize=true; footerRow.Visible=true;
                    pagingPair=layer.CreateStack(KitParts.Rect(0,0,weightX+180f,44f));
                    pagingPair.Parent=footerRow; pagingPair.ChildOrder=0;
                    HudStack footerFloor=layer.CreateStack(KitParts.Rect(0,0,1f,pagingFloorH));
                    footerFloor.Parent=footerRow; footerFloor.ChildOrder=1; footerFloor.AutoSize=false; footerFloor.Spacing=0f; footerFloor.Visible=true;
                }
                else
                {
                    HudStack footerRegion=layer.CreateStack(new HudLayout
                    {
                        Anchor=HudAnchor.BottomLeft,
                        Pivot=HudAnchor.BottomLeft,
                        OffsetX=0f,
                        OffsetY=0f,
                        Width=contentWidth,
                        Height=46f,
                        SafeArea=HudSafeArea.PlatformSafe
                    });
                    footerRegion.Parent=Panel; footerRegion.Orientation=HudStackOrientation.Vertical;
                    footerRegion.CrossAlignment=HudCrossAlignment.Start; footerRegion.Spacing=1f;
                    footerRegion.AutoSize=true; footerRegion.Visible=true;
                    Divider(0,0,contentWidth,footerRegion).ChildOrder=0;
                    HudStack footerRow=layer.CreateStack(KitParts.Rect(0,0,contentWidth,44f));
                    footerRow.Parent=footerRegion; footerRow.ChildOrder=1; footerRow.Orientation=HudStackOrientation.Horizontal;
                    footerRow.CrossAlignment=HudCrossAlignment.End; footerRow.Spacing=0f; footerRow.AutoSize=true; footerRow.Visible=true;
                    HudStack pagingBand=layer.CreateStack(KitParts.Rect(0,0,weightX+181f,44f));
                    pagingBand.Parent=footerRow; pagingBand.ChildOrder=0; pagingBand.Orientation=HudStackOrientation.Horizontal;
                    pagingBand.CrossAlignment=HudCrossAlignment.Start; pagingBand.Spacing=0f; pagingBand.AutoSize=true; pagingBand.Visible=true;
                    pagingPair=layer.CreateStack(KitParts.Rect(0,0,weightX+180f,44f));
                    pagingPair.Parent=pagingBand; pagingPair.ChildOrder=0;
                    HudStack pagingFloor=layer.CreateStack(KitParts.Rect(0,0,1f,pagingFloorH));
                    pagingFloor.Parent=pagingBand; pagingFloor.ChildOrder=1; pagingFloor.AutoSize=false; pagingFloor.Spacing=0f; pagingFloor.Visible=true;
                    float dividerFloorH=Math.Max(44f,contentHeight-(bodyHeight+112f));
                    HudStack dividerFloor=layer.CreateStack(KitParts.Rect(0,0,1f,dividerFloorH));
                    dividerFloor.Parent=footerRow; dividerFloor.ChildOrder=1; dividerFloor.AutoSize=false; dividerFloor.Spacing=0f; dividerFloor.Visible=true;
                }
                pagingPair.Orientation=HudStackOrientation.Horizontal; pagingPair.CrossAlignment=HudCrossAlignment.End;
                pagingPair.Spacing=0f; pagingPair.AutoSize=true; pagingPair.Visible=true;
                pagingRow=layer.CreateStack(KitParts.Rect(0,0,264f,44f));
                pagingRow.Parent=pagingPair; pagingRow.ChildOrder=0; pagingRow.Orientation=HudStackOrientation.Horizontal;
                pagingRow.CrossAlignment=HudCrossAlignment.Center; pagingRow.Spacing=8f; pagingRow.AutoSize=true; pagingRow.Visible=true;
                pageLabel=KitParts.Text(layer,pagingRow,KitParts.Rect(0,6,128,28),"1 / 1",16); pageLabel.ChildOrder=1; pageLabel.Alignment=HudAlignment.Center;
                HudStack footerSpacer=layer.CreateStack(KitParts.Rect(0,0,currencyX-264f,1f));
                footerSpacer.Parent=pagingPair; footerSpacer.ChildOrder=1; footerSpacer.AutoSize=false; footerSpacer.Spacing=0f; footerSpacer.Visible=true;
                HudStack metaRow=layer.CreateStack(KitParts.Rect(0,-2f,340f,28f));
                metaRow.Parent=pagingPair; metaRow.ChildOrder=2; metaRow.Orientation=HudStackOrientation.Horizontal;
                metaRow.CrossAlignment=HudCrossAlignment.Start; metaRow.Spacing=4f; metaRow.AutoSize=true; metaRow.Visible=true;
                coinIcon=FooterIcon("shop",metaRow,0);
                currency=KitParts.Text(layer,metaRow,KitParts.Rect(0,0,48,28),"",18); currency.ChildOrder=1;
                gemIcon=FooterIcon("photo",metaRow,2);
                gems=KitParts.Text(layer,metaRow,KitParts.Rect(0,0,48,28),"",18); gems.ChildOrder=3;
                weight=KitParts.Text(layer,metaRow,KitParts.Rect(0,0,180,28),"",16); weight.ChildOrder=4;
                weightBar=layer.CreateProgress(KitParts.Rect(weightX+184f,bodyHeight+152f,Math.Max(8,contentWidth-weightX-184),6));
                // Stored legacy colours are the Native fallback; clearing explicit bits permits live theme inheritance.
                weightBar.Parent=Panel; weightBar.FillColor=new Sansar.Color(.106f,.741f,.816f,1); weightBar.TrackColor=new Sansar.Color(.08f,.11f,.14f,.35f); weightBar.InheritTheme(); weightBar.Visible=true;
                subscriptions.Add(layer.SubscribeToDismissed(data => UserClose()));
                SetFilters(new[] {"Gear","Supplies","Quest"}); SetFooter("",0,1);
            }
            catch { Dispose(); throw; }
        }
        private void Alive() { if (disposed) throw new ObjectDisposedException(nameof(InventoryGrid)); }
        public void SetItems(IEnumerable<InventoryItem> items)
        {
            Alive(); if (items==null) throw new ArgumentNullException(nameof(items));
            var snapshot=new List<InventoryItem>(); var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach (InventoryItem item in items)
            {
                if (item==null || !ids.Add(item.Id)) throw new ArgumentException("Items require non-null snapshots and ordinal-unique IDs.",nameof(items));
                snapshot.Add(item);
            }
            string preserve=SelectedId; this.items=snapshot; RenderPage(preserve);
        }
        public void SetFilters(IEnumerable<string> categories)
        {
            Alive(); if (categories==null) throw new ArgumentNullException(nameof(categories));
            var snapshot=new List<string> {"All"}; var unique=new HashSet<string>(StringComparer.Ordinal) {"All"};
            foreach (string category in categories)
            {
                KitParts.TextValue(category,nameof(categories),32,true);
                if (!unique.Add(category)) throw new ArgumentException("Filters must be ordinal-unique; All is reserved.",nameof(categories));
                snapshot.Add(category);
            }
            ++filterEpoch; KitParts.Unsubscribe(tabSubscriptions); foreach (HudButton b in tabs) KitParts.Remove(b.Remove); tabs.Clear();
            filter="All"; Page=0; long epoch=filterEpoch;
            try
            {
                foreach (string category in snapshot)
                {
                    string captured=category;
                    HudButton b=KitParts.Button(layer,filters,KitParts.Rect(0,0,80,44),category); tabs.Add(b);
                    b.Style=HudButtonStyle.Quiet; b.AutoSize=true; b.MinWidth=88; b.ChildOrder=tabs.Count-1;
                    tabSubscriptions.Add(b.SubscribeToClick(data =>
                    {
                        if (disposed || !shown || epoch!=filterEpoch) return;
                        filters.SelectedButton=b; StyleTabs(b);
                        if (filter==captured) return;
                        filter=captured; Page=0; RenderPage(null);
                    }));
                }
                filters.SelectedButton=tabs[0]; StyleTabs(tabs[0]); RenderPage(null);
            }
            catch
            {
                KitParts.Unsubscribe(tabSubscriptions); foreach (HudButton b in tabs) KitParts.Remove(b.Remove); tabs.Clear(); throw;
            }
        }
        private List<InventoryItem> Filtered()
        {
            var result=new List<InventoryItem>();
            foreach (InventoryItem item in items) if (filter=="All" || StringComparer.Ordinal.Equals(item.Category,filter)) result.Add(item);
            return result;
        }
        public void SetPage(int page) { Alive(); Page=page; RenderPage(null); }
        public void SetFooter(string currency,float weight,float capacity)
        {
            Alive(); KitParts.TextValue(currency,nameof(currency),256);
            if (!KitParts.Finite(weight) || !KitParts.Finite(capacity) || weight<0 || capacity<=0) throw new ArgumentException("Require finite weight >= 0 and capacity > 0.");
            // Keep the existing free-form footer API. Recognize the demo's two
            // currency labels for compact inline icons; arbitrary text stays literal.
            int coinsEnd=currency.IndexOf(" coins",StringComparison.Ordinal);
            int gemsEnd=currency.IndexOf(" gems",StringComparison.Ordinal);
            bool pair=coinsEnd>0 && gemsEnd>coinsEnd+6;
            coinIcon.Visible=gemIcon.Visible=pair; gems.Visible=pair;
            this.currency.Layout=KitParts.Rect(0,0,pair ? 48 : 156,28);
            this.currency.Text=pair ? currency.Substring(0,coinsEnd).Trim() : currency;
            gems.Text=pair ? currency.Substring(coinsEnd+6,gemsEnd-coinsEnd-6).Trim() : "";
            this.weight.Text="Weight "+weight.ToString("0.##")+" / "+capacity.ToString("0.##");
            weightBar.Value=(float)Math.Min(1,(double)weight/capacity);
        }
        private void RemoveCells()
        {
            cellBindings.Clear(); KitParts.Unsubscribe(cellSubscriptions); foreach (HudButton b in cells) KitParts.Remove(b.Remove); cells.Clear();
        }
        private void RemoveActions()
        {
            KitParts.Unsubscribe(actionSubscriptions);
            if (use!=null) KitParts.Remove(use.Remove); if (drop!=null) KitParts.Remove(drop.Remove); use=drop=null;
        }
        private void RemovePaging()
        {
            KitParts.Unsubscribe(pageSubscriptions);
            if (previous!=null) KitParts.Remove(previous.Remove); if (next!=null) KitParts.Remove(next.Remove); previous=next=null;
        }
        private void RenderPage(string preserve)
        {
            var filtered=Filtered(); int size=WindowSize;
            if (Scroll!=null)
            {
                Scroll.ScrollTo(0);
                Grid.Layout=KitParts.Rect(0,0,gridWidth,Math.Max(gridHeight,((size+columns-1)/columns)*86-10));
            }
            PageCount=Math.Max(1,filtered.Count/size+(filtered.Count%size==0 ? 0 : 1)); Page=Math.Max(0,Math.Min(PageCount-1,Page));
            pageComplete=false;
            long epoch=++viewEpoch; RemoveCells(); RemoveActions(); RemovePaging(); selected=null;
            try
            {
                // Old detail art counts toward the image limit; release it unless this page shows it too.
                bool detailOnPage=false;
                for (int index=Page*size;index<Math.Min(filtered.Count,(Page+1)*size);++index)
                    detailOnPage|=KitParts.SameImage(filtered[index].Image,detailImage);
                if (!detailOnPage) { detailIcon.ClearImage(); detailImage=null; }
                for (int cell=0;cell<size;++cell)
                {
                    int index=Page*size+cell; InventoryItem item=index<filtered.Count ? filtered[index] : null;
                    HudButton b=KitParts.Button(layer,Grid,KitParts.Rect(0,0,76,76),item==null ? "" : item.Name,HudButtonVariant.Slot);
                    cells.Add(b); b.ChildOrder=cell;
                    var binding=new CellBinding { Button=b,Item=item,Index=item==null ? items.Count : items.IndexOf(item),Epoch=epoch };
                    cellBindings.Add(binding);
                    if (dragEnabled)
                    {
                        b.DragChannel=InventoryDragChannel; b.Draggable=item!=null; b.DropEnabled=true;
                        cellSubscriptions.Add(b.SubscribeToDrop(data => Move(binding,data)));
                    }
                    if (item==null) { b.Enabled=false; b.Icon=""; b.Badge=""; b.RarityPips=0; b.ClearAccent(); }
                    else
                    {
                        b.Icon=item.Icon; if (item.Image!=null) KitParts.Image(b,item.Image);
                        b.Tooltip=item.Name; b.Badge=item.Count>1 ? KitParts.Decimal(item.Count) : "";
                        b.Accent=item.RarityColor; b.RarityPips=item.RarityPips;
                        InventoryItem captured=item;
                        cellSubscriptions.Add(b.SubscribeToClick(data => Choose(captured,epoch,data)));
                        if (StringComparer.Ordinal.Equals(item.Id,preserve)) selected=item;
                    }
                }
                for (int i=0;i<cells.Count;++i) cells[i].Selected=selected!=null && Page*size+i<filtered.Count &&
                    StringComparer.Ordinal.Equals(filtered[Page*size+i].Id,selected.Id);
                DetailsAndActions(epoch);
                pageLabel.Text=KitParts.Decimal(Page+1)+" / "+KitParts.Decimal(PageCount);
                previous=KitParts.Button(layer,pagingRow,KitParts.Rect(0,0,60,44),"<"); previous.ChildOrder=0; previous.Enabled=Page>0;
                pageSubscriptions.Add(previous.SubscribeToClick(data => { if (!disposed && shown && epoch==viewEpoch) SetPage(Page-1); }));
                next=KitParts.Button(layer,pagingRow,KitParts.Rect(0,0,60,44),">"); next.ChildOrder=2; next.Enabled=Page<PageCount-1;
                pageSubscriptions.Add(next.SubscribeToClick(data => { if (!disposed && shown && epoch==viewEpoch) SetPage(Page+1); }));
                pageComplete=true;
            }
            catch { ++viewEpoch; RemoveCells(); RemoveActions(); RemovePaging(); RemoveStats(); selected=null; throw; }
        }
        private void Choose(InventoryItem item,long epoch,HudClickData data)
        {
            if (disposed || !shown || epoch!=viewEpoch || StringComparer.Ordinal.Equals(SelectedId,item.Id)) return;
            selected=item; var filtered=Filtered(); int start=Page*WindowSize;
            for (int i=0;i<cells.Count;++i) cells[i].Selected=start+i<filtered.Count && StringComparer.Ordinal.Equals(filtered[start+i].Id,item.Id);
            DetailsAndActions(epoch); var callback=Selected; if (callback!=null) callback(item,data);
        }
        private void DetailsAndActions(long epoch)
        {
            RemoveActions(); InventoryItem bound=selected;
            detailName.Text=bound==null ? "" : bound.Name; RenderDescription(bound);
            string[] tiers={"COMMON","UNCOMMON","RARE","EPIC","LEGENDARY"};
            rarity.Text=bound==null ? "" : tiers[bound.RarityPips]+(bound.Category.Length==0 ? "" : " \u00b7 "+bound.Category.ToUpperInvariant());
            if (bound!=null) rarity.Color=bound.RarityColor; detailIcon.Icon=bound==null ? "" : bound.Icon;
            detailImage=bound!=null && KitParts.Image(detailIcon,bound.Image) ? bound.Image : null; if (bound==null) detailIcon.ClearImage();
            detailIcon.RarityPips=bound==null ? 0 : bound.RarityPips;
            if (bound==null) detailIcon.ClearAccent(); else detailIcon.Accent=bound.RarityColor;
            float side=SideX,width=SideWidth,half=(width-12)/2;
            try
            {
                use=KitParts.Button(layer,Panel,KitParts.Rect(side,bodyHeight+24,half,44),"Use"); use.Style=HudButtonStyle.Primary; use.Enabled=bound!=null;
                drop=KitParts.Button(layer,Panel,KitParts.Rect(side+half+12,bodyHeight+24,half,44),"Drop"); drop.Enabled=bound!=null;
                actionSubscriptions.Add(use.SubscribeToClick(data => Request(bound,epoch,data,true)));
                actionSubscriptions.Add(drop.SubscribeToClick(data => Request(bound,epoch,data,false)));
            }
            catch { RemoveActions(); throw; }
        }
        private void StyleTabs(HudButton selectedTab)
        { foreach (HudButton tab in tabs) tab.Style=Object.ReferenceEquals(tab,selectedTab) ? HudButtonStyle.Primary : HudButtonStyle.Quiet; }
        private HudPanel Divider(float x,float y,float width,IHudContainer parent=null)
        {
            HudPanel line=layer.CreatePanel();
            try
            {
                line.Background=new Sansar.Color(.65f,.72f,.78f,.22f); line.BorderWidth=0;
                line.InheritTheme(); // Native keeps the M2b fill; themed rules inherit Surface/Border.
                line.Padding=0; line.CornerRadius=0;
                line.Layout=KitParts.Rect(x,y,width,1); line.Parent=parent ?? Panel;
                line.Visible=true; return line;
            }
            catch { KitParts.Remove(line.Remove); throw; }
        }
        private HudImage FooterIcon(string alias,IHudContainer parent,int childOrder)
        {
            HudImage icon=layer.CreateImage(KitParts.Rect(0,0,24,24));
            try { icon.Parent=parent; icon.ChildOrder=childOrder; icon.Icon=alias; icon.Visible=true; return icon; }
            catch { KitParts.Remove(icon.Remove); throw; }
        }
        private void RemoveStats()
        {
            foreach (HudText text in statTexts) KitParts.Remove(text.Remove); statTexts.Clear();
            foreach (HudPanel line in statLines) KitParts.Remove(line.Remove); statLines.Clear();
        }
        private void RenderDescription(InventoryItem item)
        {
            RemoveStats();
            string prose=""; var stats=new List<string>();
            if (item!=null) foreach (string row in item.Description.Split('\n'))
            {
                if (row.IndexOf("  ",StringComparison.Ordinal)<1) prose+=(prose.Length==0 ? "" : "\n")+row;
                else stats.Add(row);
            }
            // Keep the concept's prose/three-row layout at five columns. The
            // bounded prose box and subsequent rows share the space above actions.
            float side=SideX,width=SideWidth,bottom=bodyHeight+16;
            float proseHeight=stats.Count==0 ? bottom-208 : 96;
            description.Layout=KitParts.Rect(side,208,width,proseHeight);
            float y=208+proseHeight+6;
            foreach (string row in stats)
            {
                if (y+40>bottom) break;
                int split=row.IndexOf("  ",StringComparison.Ordinal);
                HudText label=KitParts.Text(layer,Panel,KitParts.Rect(side,y,width*.55f,28),row.Substring(0,split).Trim(),18);
                statTexts.Add(label);
                HudText value=KitParts.Text(layer,Panel,KitParts.Rect(side+width*.55f,y,width*.45f,28),row.Substring(split).Trim(),18);
                statTexts.Add(value); value.Alignment=HudAlignment.Right;
                statLines.Add(Divider(side,y+32,width)); y+=40;
            }
            description.Text=prose.TrimEnd();
        }
        private void Request(InventoryItem bound,long epoch,HudClickData data,bool usingItem)
        {
            if (disposed || !shown || bound==null || epoch!=viewEpoch || !Object.ReferenceEquals(selected,bound)) return;
            var callback=usingItem ? UseRequested : DropRequested; if (callback!=null) callback(bound,data);
        }
        public void Show(bool requestFocus=true)
        {
            Alive(); bool newlyShown=!shown; Panel.Visible=true; shown=true;
            if (newlyShown && requestFocus) Panel.RequestFocus();
        }
        public void Hide() { Alive(); Panel.Visible=false; shown=false; }
        private void UserClose()
        { if (disposed || !shown) return; Hide(); var callback=Closed; if (callback!=null) callback(); }
        public void Dispose()
        {
            if (disposed) return; disposed=true; shown=false; ++viewEpoch; ++filterEpoch;
            foreach (HudButton target in borrowedEquipTargets) DetachBorrowedTarget(target); borrowedEquipTargets.Clear();
            foreach (var pair in equipTargets) RestoreEquip(pair.Value); equipTargets.Clear();
            KitParts.Unsubscribe(subscriptions); KitParts.Unsubscribe(tabSubscriptions); RemoveCells(); RemoveActions(); RemovePaging();
            if (Grid!=null) KitParts.Remove(Grid.Remove);
            if (Panel!=null) KitParts.Remove(Panel.Remove); tabs.Clear(); items.Clear(); selected=null;
            Selected=null; UseRequested=null; DropRequested=null; MoveRequested=null; EquipRequested=null; Closed=null;
        }
    }

    /// <summary>Builds one private layer for each existing or late-joining player, deduplicated by SessionId.</summary>
    /// <remarks>Subscribes before enumerating. Departure/disposal removes layers. A failed build disposes the kit, including partial layers.
    /// Script stop automatically cancels its subscriptions and native private layers. A click remains a request: validate game rules.</remarks>
    public sealed class ForEveryPlayer : IDisposable
    {
        private readonly ScenePrivate scene;
        private readonly string layerName;
        private readonly Action<AgentPrivate, HudLayer> build;
        private readonly Dictionary<SessionId, HudLayer> layers = new Dictionary<SessionId, HudLayer>();
        private IEventSubscription joined, left;
        private bool disposed;
        public ForEveryPlayer(ScenePrivate scene, string layerName, Action<AgentPrivate, HudLayer> build)
        {
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            if (layerName == null) throw new ArgumentNullException(nameof(layerName));
            if (build == null) throw new ArgumentNullException(nameof(build));
            this.scene = scene; this.layerName = layerName; this.build = build;
            try
            {
                joined = scene.User.Subscribe(User.AddUser, data => Add(scene.FindAgent(data.User)));
                left = scene.User.Subscribe(User.RemoveUser, data => Remove(data.User));
                foreach (AgentPrivate agent in scene.GetAgents()) Add(agent);
            }
            catch { Dispose(); throw; }
        }
        private void Add(AgentPrivate agent)
        {
            if (disposed || agent == null || !agent.IsValid) return;
            SessionId session = agent.AgentInfo.SessionId;
            if (layers.ContainsKey(session)) return;
            layers.Add(session, null); // reserve before native creation or a build that may yield
            HudLayer layer = null;
            try
            {
                layer = agent.Client.UI.Hud.CreateLayer(layerName);
                if (disposed || !layers.ContainsKey(session)) { DisposeLayer(layer); return; }
                layers[session] = layer;
                build(agent, layer);
            }
            catch { DisposeLayer(layer); Dispose(); throw; }
        }
        private static void DisposeLayer(HudLayer layer)
        {
            if (layer == null) return;
            try { layer.Dispose(); } catch (InvalidOperationException) { }
        }
        private void Remove(SessionId session)
        {
            HudLayer layer;
            if (!layers.TryGetValue(session, out layer)) return;
            layers.Remove(session); DisposeLayer(layer);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (joined != null) { joined.Unsubscribe(); joined = null; }
            if (left != null) { left.Unsubscribe(); left = null; }
            foreach (HudLayer layer in layers.Values) DisposeLayer(layer);
            layers.Clear();
        }
    }
}
