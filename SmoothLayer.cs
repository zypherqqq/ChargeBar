// ChargeBar — GPL-3.0-or-later
// Smooth 0.6 draws an app's tray image at 16 DIP inside a 32 DIP button.
// Use the button's accessible bounds to render into that space. Smooth still
// handles hit-testing, tooltips, auto-hide and activation. No code runs in Smooth.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Windows.Threading;

namespace ChargeBar {
    internal sealed class SmoothLayer : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Rect {public int L,T,R,B;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr root,IntPtr after,string name,string title);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect r);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr w,IntPtr dc,ref Point dst,ref Size size,IntPtr source,ref Point start,uint color,ref uint blend,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        static readonly IntPtr Top=new IntPtr(-1);
        sealed class Mark : NativeWindow, IDisposable {
            string last="";
            public Mark(){
                // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT | TOPMOST
                CreateHandle(new CreateParams{Caption="ChargeBar.Display",Style=unchecked((int)0x80000000),ExStyle=0x080800A8});
            }
            public bool Paint(Spot s){
                int alpha=s.Item.Charging&&Features.Current.Animate?(int)(194+61*Math.Cos(DateTime.UtcNow.TimeOfDay.TotalSeconds*Math.PI)):255;
                string key=s.Area+"|"+s.Item.Signature+"|"+Icons.IconSize+"|"+Icons.TextSize+"|"+s.Offset+"|"+alpha+"|"+Features.Current.Interval(2);
                if(key!=last){
                    using(var bmp=Icons.Draw(s.Item,s.Area.Width,alpha)){
                        IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
                        if(dc==IntPtr.Zero)return false;
                        IntPtr bitmap=IntPtr.Zero,old=IntPtr.Zero;
                        try{
                            bitmap=bmp.GetHbitmap(Color.FromArgb(0));
                            old=SelectObject(dc,bitmap);
                            Point dst=s.Area.Location,src=new Point(0,0);dst.X+=s.Offset;
                            Size sz=bmp.Size;
                            uint blend=0x01ff0000; // Source alpha, full opacity
                            if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref dst,ref sz,dc,ref src,0,ref blend,2))return false;
                            last=key;
                        }finally{
                            if(old!=IntPtr.Zero)SelectObject(dc,old);
                            if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
                            DeleteDC(dc);
                        }
                    }
                }
                return SetWindowPos(Handle,Top,0,0,0,0,0x0053);
            }
            public void Dispose(){if(Handle!=IntPtr.Zero)DestroyHandle();}
        }
        class Spot {
            internal Rectangle Area;
            internal int Offset;
            internal IntPtr Host;
            internal Badge Item;
            internal string Key {get{return Host.ToString()+"/"+Item.Id;}}
            internal bool OnBar(){
                Point mid=new Point(Area.Left+Area.Width/2,Area.Top+Area.Height/2);
                return IsWindowVisible(Host) && WindowFromPoint(mid)==Host;
            }
        }

        readonly Dictionary<string,Mark> views=new Dictionary<string,Mark>();
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Normal);
        readonly Shell shell;
        readonly List<IntPtr> hosts=new List<IntPtr>();
        List<Badge> badges=new List<Badge>();
        List<Spot> spots=new List<Spot>();
        bool scanning,disposed;
        int generation;
        DateTime checkHosts,checkSlots;
        string hostKey="";
        Badge native;
        Rectangle nativeArea;
        internal void NativeHover(Badge hit){
            if(hosts.Count>0||!Features.Current.Hover)return;
            var p=Cursor.Position;
            if(native==null||native.Id!=hit.Id||!nativeArea.Contains(p))
                nativeArea=new Rectangle(p.X-12,p.Y-12,24,24);
            native=hit;
        }
        void Hover(){
            var pt=Cursor.Position;
            var spot=spots.Where(s=>s.Area.Contains(pt)&&s.OnBar()).FirstOrDefault();
            if(spot!=null){shell.Cards.Hover(spot.Item,spot.Area);return;}
            if(hosts.Count==0&&native!=null&&nativeArea.Contains(pt)){
                shell.Cards.Hover(badges.FirstOrDefault(b=>b.Id==native.Id),nativeArea);return;
            }
            native=null;shell.Cards.Hide();
        }
        void Arrange(){
            foreach(var group in spots.GroupBy(s=>s.Host)){
                var row=group.OrderBy(s=>s.Area.Left).ToList();
                for(int i=0;i<row.Count;){
                    int j=i+1;
                    while(j<row.Count && Math.Abs(row[j].Area.Left-row[j-1].Area.Right)<=1 && row[j].Area.Top==row[i].Area.Top)j++;
                    double delta=(Features.Current.Interval(j-i)-32)*row[i].Area.Width/32.0;
                    for(int k=i;k<j;k++)row[k].Offset=(int)Math.Round((k-(i+j-1)*.5)*delta);
                    i=j;
                }
            }
        }
        internal SmoothLayer(Shell owner){
            shell=owner;
            timer.Interval=TimeSpan.FromMilliseconds(60);
            timer.Tick+=Tick;
            timer.Start();
        }
        internal void Set(List<Badge> updated){
            if(disposed)return;
            bool same=badges.Select(b=>b.Id+" "+b.Tip).SequenceEqual(updated.Select(b=>b.Id+" "+b.Tip));
            badges=updated;
            if(!same){
                shell.Cards.Hide();native=null;
                generation++;checkSlots=DateTime.MinValue;
                spots.RemoveAll(s=>!updated.Any(b=>b.Id==s.Item.Id && b.Tip==s.Item.Tip));
            }
            foreach(Spot s in spots)s.Item=updated.First(b=>b.Id==s.Item.Id);
            Paint();
        }
        static List<Spot> FindSlots(IntPtr[] inputs,Badge[] items){
            var found=new List<Spot>();
            if(items.Length==0)return found;
            foreach(IntPtr hwnd in inputs){
                try {
                    AutomationElement root=AutomationElement.FromHandle(hwnd);
                    if(root==null)continue;
                    // Use only our displayed tooltips, never dashboard or menu content.
                    var tests=items.Select(b=>(Condition)new PropertyCondition(AutomationElement.NameProperty,
                        b.ShortTip.Replace('\n',' ').Replace('\r',' '))).ToArray();
                    Condition match=tests.Length==1?tests[0]:new OrCondition(tests);
                    var nodes=root.FindAll(TreeScope.Descendants,match);
                    foreach(AutomationElement item in nodes){
                        var c=item.Current;
                        var a=c.BoundingRectangle;
                        if(a.IsEmpty||a.Width<24||a.Width>128||Math.Abs(a.Width-a.Height)>1||c.IsOffscreen)continue;
                        int aid;
                        if(Int32.TryParse(c.AutomationId,System.Globalization.NumberStyles.HexNumber,null,out aid) && (aid>>20)<4)continue;
                        string tip=c.Name;
                        var badge=items.FirstOrDefault(b=>b.ShortTip.Replace('\n',' ').Replace('\r',' ')==tip &&
                            !found.Any(s=>s.Host==hwnd&&s.Item.Id==b.Id));
                        if(badge==null)continue;
                        int w=(int)Math.Round(a.Width);
                        var rect=new Rectangle((int)Math.Round(a.X),(int)Math.Round(a.Y),w,w);
                        var screen=Screen.FromRectangle(rect).Bounds;
                        if(Math.Min(rect.Top-screen.Top,screen.Bottom-rect.Bottom)>3*w||!screen.Contains(rect))continue;
                        found.Add(new Spot{Area=rect,Item=badge,Host=hwnd});
                    }
                }catch(Exception) { /* Smooth can be recreated between enumeration and reading. */ }
            }
            return found;
        }
        void Paint(){
            Arrange();
            var alive=new HashSet<string>();
            var covered=new HashSet<int>();
            foreach(var s in spots){
                if(!s.OnBar())continue;
                Mark mark;
                try{
                    if(!views.TryGetValue(s.Key,out mark))views.Add(s.Key,mark=new Mark());
                    if(mark.Paint(s)){alive.Add(s.Key);covered.Add(s.Item.Id);}
                }catch(Exception){ /* Keep the original tray graphic on failure. */ }
            }
            foreach(string key in views.Keys.Where(k=>!alive.Contains(k)).ToList()){
                views[key].Dispose();views.Remove(key);
            }
            shell.Cover(covered);
        }
        async void Tick(object sender,EventArgs args){
            if(disposed||badges.Count==0)return;
            DateTime now=DateTime.UtcNow;
            if(now>=checkHosts){
                hosts.Clear();
                IntPtr h=IntPtr.Zero;
                while((h=FindWindowEx(IntPtr.Zero,h,"SmoothShell",null))!=IntPtr.Zero){
                    if((GetWindowLong(h,-20)&0x20)==0)hosts.Add(h);
                    if(hosts.Count>16)break;
                }
                checkHosts=now.AddSeconds(2);
            }
            var visible=new List<IntPtr>();
            string key="";
            foreach(var h in hosts){
                Rect r;
                if(!IsWindowVisible(h)||!GetWindowRect(h,out r)||r.B-r.T<24)continue;
                key+=h+" "+r.L+","+r.T+","+r.R+","+r.B+";";
                visible.Add(h);
            }
            if(hostKey!=key){
                hostKey=key;
                generation++;
                checkSlots=DateTime.MinValue;
                spots.Clear();Paint();
            }
            Hover();
            if(key.Length==0)return;
            if(spots.Count>0 && spots.Any(s=>!s.OnBar()||(s.Item.Charging&&Features.Current.Animate)))Paint();
            if(scanning || now<checkSlots)return;
            checkSlots=now.AddMilliseconds(spots.Count==0?180:420);
            scanning=true;
            var requested=badges.ToArray();
            int version=generation;
            try{
                var fresh=await Task.Run(()=>FindSlots(visible.ToArray(),requested));
                if(!disposed&&version==generation){
                    foreach(var s in fresh)s.Item=badges.First(b=>b.Id==s.Item.Id);
                    spots=fresh;
                    Paint();
                }
            }finally{scanning=false;}
        }
        public void Dispose(){
            disposed=true;timer.Stop();
            foreach(var view in views.Values)view.Dispose();
            views.Clear();
        }
    }
}
