// ChargeBar — GPL-3.0-or-later
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;

namespace ChargeBar {
    internal class Badge {
        internal int Id;
        internal string Tip, Shape, Key, Label, Link, MeasureKey;
        internal long At;
        internal string Color {get{return Device.LevelColor(Percent);}}
        internal int Percent;
        internal bool Charging,Numbered;
        internal string ShortTip {get{return Tip.Substring(0,Math.Min(126,Tip.Length));}}
        internal string Signature { get {return Tip+Color+Percent+Charging+Shape+Numbered+Features.Current.Sign;} }
        internal static List<Badge> For(List<Device> list,bool split,bool failed){
            var result=new List<Badge>();
            foreach(var d in list.Where(d=>d.Known)){
                int id=d.Slot;
                if(result.Any(x=>x.Id==id)){
                    id=9;
                    while(result.Any(x=>x.Id==id))id++;
                }
                int first=result.Count;
                if(d.Split){
                    int ear=Enumerable.Range(0,2).Where(i=>d.parts[i]>=0&&d.parts[i]<=100).OrderBy(i=>d.parts[i]).DefaultIfEmpty(-1).First();
                    if(!split && ear>=0)result.Add(new Badge{Id=id,Key=d.Stable+":both",MeasureKey=d.Component(ear),Label=d.Name,Shape="headset",Percent=d.parts[ear],Charging=d.parts[ear+3]>0,Tip=d.Tip});
                    for(int i=0;i<3;i++) {
                        if(i<2&&!split)continue;
                        int pct=d.parts[i];
                        if(pct<0||pct>100)continue;
                        int slot=2+i;
                        if(result.Any(s=>s.Id==slot)){slot=9;while(result.Any(s=>s.Id==slot))slot++;}
                        result.Add(new Badge{Id=slot,Key=d.Component(i),Label=d.Name+" · "+Device.Labels[i],Shape=new[]{"left","right","case"}[i],Percent=pct,Charging=d.parts[i+3]>0,
                            Tip=d.Name+"  ·  "+Device.Labels[i]+" "+Device.Fmt(pct)+(d.parts[i+3]>0?" ⚡":"")});
                    }
                }else result.Add(new Badge{Id=id,Key=d.Stable,Label=d.Name,Shape=d.kind,Percent=d.percent,Charging=d.charging,Tip=d.Tip});
                for(int i=first;i<result.Count;i++){
                    var b=result[i];b.Link=d.Link;b.At=d.measuredAt.GetValueOrDefault();
                    if(b.MeasureKey==null)b.MeasureKey=b.Key;
                }
            }
            return result;
        }
        // One Shell_NotifyIcon identity, one tooltip and one hit target per reading.
        // Preserve each device's pin even when another device disappears.
        internal static List<Badge> Layout(List<Badge> groups,bool numbers){
            var next=new List<Badge>();
            var f=Features.Current;
            foreach(var item in groups.OrderBy(x=>f.Rank(x.Key)).ThenBy(x=>x.Id)){
                if(f.Hide && f.Hidden.Contains(item.Key))continue;
                next.Add(new Badge{Id=f.Sort?next.Count+1:item.Id,Tip=item.Tip,Percent=item.Percent,
                    Key=item.Key,Label=item.Label,Link=item.Link,MeasureKey=item.MeasureKey,At=item.At,
                    Charging=item.Charging,Shape=item.Shape,Numbered=numbers});
            }
            return next;
        }
        internal Bitmap Draw(){return Icons.Draw(this,32);}
    }
    internal sealed class Shell : NativeWindow, IDisposable {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Data {
            public uint cbSize;
            public IntPtr hwnd;
            public uint id, flags, callback;
            public IntPtr icon;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string tip;
            public uint state,mask;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string info;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string title;
            public uint infoFlags;
            public Guid guid;
            public IntPtr balloon;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint op,ref Data data);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        const int ClickMsg=0x8001;
        readonly int created=RegisterWindowMessage("TaskbarCreated");
        Dictionary<int,Badge> badges=new Dictionary<int,Badge>();
        readonly HashSet<int> covered=new HashSet<int>();
        readonly SmoothLayer layer;
        internal readonly Cards Cards=new Cards();
        internal Action<bool> Click;
        internal Action DeviceChange;
        internal int Registered {get{return badges.Count;}}
        internal Shell(){
            CreateHandle(new CreateParams{Caption="ChargeBar.NotificationHost", Style=unchecked((int)0x80000000),ExStyle=0x80});
            layer=new SmoothLayer(this);
        }
        // Preserve the native icon, tooltip and input target. Only suppress its
        // smaller bitmap while the full-size representation is actually visible.
        internal void Cover(HashSet<int> ids){
            foreach(var b in badges.Values.ToList()){
                bool showLarge=ids.Contains(b.Id);
                if(showLarge==covered.Contains(b.Id))continue;
                if(showLarge)covered.Add(b.Id);else covered.Remove(b.Id);
                if(!Send(1,b)){if(showLarge)covered.Remove(b.Id);else covered.Add(b.Id);}
            }
        }
        bool Send(uint op,Badge badge) {
            var d=new Data{cbSize=(uint)Marshal.SizeOf(typeof(Data)),hwnd=Handle,id=(uint)badge.Id};
            if(op==2)return Shell_NotifyIconW(op,ref d);
            d.flags=7;
            d.callback=ClickMsg;
            d.tip=badge.ShortTip;
            bool small=op==0||!covered.Contains(badge.Id);
            using(var bitmap=small?badge.Draw():new Bitmap(32,32)){
                if(!small)bitmap.SetPixel(16,16,System.Drawing.Color.FromArgb(1,1,1,1));
                d.icon=bitmap.GetHicon();
                try {
                    if(Shell_NotifyIconW(op,ref d))return true;
                    return Shell_NotifyIconW(op==0?1U:0U,ref d);
                }finally{DestroyIcon(d.icon);}
            }
        }
        internal void Set(List<Badge> next,bool force){
            foreach(var b in badges.Values.ToList()){
                if(!next.Any(n=>n.Id==b.Id)){
                    Send(2,b);
                    badges.Remove(b.Id);
                    covered.Remove(b.Id);
                }
            }
            foreach(Badge b in next){
                Badge previous;
                bool exists=badges.TryGetValue(b.Id,out previous);
                if(!force && exists && b.Signature==previous.Signature)continue;
                if(Send(exists?1U:0U,b))badges[b.Id]=b;
            }
            layer.Set(next);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==ClickMsg){
                int what=m.LParam.ToInt32()&65535;
                if(what==0x200){
                    Badge hit;
                    if(badges.TryGetValue(m.WParam.ToInt32(),out hit))layer.NativeHover(hit);
                }
                if(what==0x202||what==0x205)Cards.Hide();
                if((what==0x202||what==0x205) && Click!=null)Click(what==0x205);
                return;
            }
            if(m.Msg==created){
                covered.Clear();
                foreach(var b in badges.Values.ToList())Send(0,b);
            }
            if((m.Msg==0x219 && (int)m.WParam==7) || (m.Msg==0x218 && (int)m.WParam==18)) {
                if(DeviceChange!=null) DeviceChange();
            }
            base.WndProc(ref m);
        }
        public void Dispose(){
            layer.Dispose();Cards.Dispose();
            foreach(var b in badges.Values)Send(2,b);
            badges.Clear();
            DestroyHandle();
        }
    }
}
