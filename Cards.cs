// ChargeBar — GPL-3.0-or-later
using System;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

namespace ChargeBar {
    internal sealed class Cards : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct R {public int L,T,Right,Bottom;}
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out R r);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int len);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        internal static bool FullScreen(){
            IntPtr h=GetForegroundWindow();
            R r;
            if(h==IntPtr.Zero||!GetWindowRect(h,out r))return false;
            var name=new StringBuilder(128);GetClassName(h,name,name.Capacity);
            if(new[]{"Progman","WorkerW","Shell_TrayWnd","SmoothShell"}.Contains(name.ToString()))return false;
            var b=Forms.Screen.FromHandle(h).Bounds;
            return r.L<=b.Left&&r.T<=b.Top&&r.Right>=b.Right&&r.Bottom>=b.Bottom;
        }
        readonly DispatcherTimer life=new DispatcherTimer{Interval=TimeSpan.FromSeconds(7)};
        Window tip,toast;
        string last="",waiting="";
        DateTime due,raise;
        internal static bool PanelOpen;
        internal Cards(){life.Tick+=delegate{Dismiss();};}
        static Brush Color(string c){return (Brush)new BrushConverter().ConvertFromString(c);}
        static TextBlock Label(string text,int size,string color,bool strong){
            return new TextBlock{Text=text,FontSize=size,Foreground=Color(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        static Window Create(bool passive){
            var window=new Window{Title=passive?"ChargeBar.Hover":"ChargeBar.Alert",Width=passive?286:324,
                SizeToContent=SizeToContent.Height,ShowInTaskbar=false,ShowActivated=false,Topmost=true,WindowStyle=WindowStyle.None,
                AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,Focusable=false,
                FontFamily=new FontFamily("Segoe UI"),WindowStartupLocation=WindowStartupLocation.Manual,UseLayoutRounding=true};
            window.SourceInitialized+=delegate{
                IntPtr h=new WindowInteropHelper(window).Handle;
                SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000080|(passive?0x20:0));
            };
            return window;
        }
        static Border Frame(UIElement inner){
            return new Border{CornerRadius=new CornerRadius(14),Background=Color("#1A1E26"),
                BorderThickness=new Thickness(1),BorderBrush=Color("#434955"),Padding=new Thickness(16,12,16,13),Child=inner};
        }
        static void Position(Window window,Bounds target,bool alert){
            if(!window.IsVisible){window.Opacity=0;window.Show();}
            window.UpdateLayout();
            double scale=PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice.M11;
            int width=(int)Math.Ceiling(window.ActualWidth*scale),height=(int)Math.Ceiling(window.ActualHeight*scale);
            var screen=Forms.Screen.FromRectangle(target);
            var rect=alert?screen.WorkingArea:screen.Bounds;
            int gap=(int)(8*scale);
            int left=alert?rect.Right-width-2*gap:target.Left+(target.Width-width)/2;
            int top=alert?rect.Bottom-height-(int)(68*scale):
                target.Top-height-gap>=rect.Top?target.Top-height-gap:target.Bottom+gap;
            left=Math.Max(rect.Left+gap,Math.Min(left,rect.Right-width-gap));
            top=Math.Max(rect.Top+gap,Math.Min(top,rect.Bottom-height-gap));
            SetWindowPos(new WindowInteropHelper(window).Handle,new IntPtr(-1),left,top,0,0,0x11);
            window.Opacity=1;
        }
        internal void Hover(Badge b,Bounds rect){
            if(!Features.Current.Hover||PanelOpen||b==null||Forms.Control.MouseButtons!=Forms.MouseButtons.None){
                Hide();return;
            }
            var now=DateTime.UtcNow;
            if(waiting!=b.Key){
                bool instant=tip!=null&&tip.IsVisible;
                waiting=b.Key;due=instant?now:now.AddMilliseconds(320);
            }
            if(now<due)return;
            string extra=b.Charging?"Заряжается":Tracker.Active.Estimate(b.MeasureKey);
            if(extra==""&&Features.Current.Predict&&b.Percent>0)extra="Собираем данные";
            string desc=String.Join("  ·  ",new[]{b.Link,extra}.Where(x=>!String.IsNullOrEmpty(x)));
            string id=b.Label+"|"+b.Signature+desc+rect;
            if(tip==null)tip=Create(true);
            if(last!=id){
                last=id;
                var row=new DockPanel();
                var number=Label(Device.Fmt(b.Percent),24,b.Color,true);
                DockPanel.SetDock(number,Dock.Right);number.Margin=new Thickness(10,0,0,0);
                row.Children.Add(number);
                var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var title=Label(b.Label,14,"#FAFBFD",true);
                title.TextWrapping=TextWrapping.Wrap;words.Children.Add(title);
                if(desc!=""){
                    var line=Label(desc,12,"#B9C4D6",false);
                    line.Margin=new Thickness(0,4,0,0);line.TextWrapping=TextWrapping.Wrap;words.Children.Add(line);
                }
                row.Children.Add(words);
                tip.Content=Frame(row);
                raise=DateTime.MinValue;
            }
            if(now>=raise){Position(tip,rect,false);raise=now.AddMilliseconds(220);}
        }
        internal void Hide(){
            last=waiting="";
            if(tip!=null&&tip.IsVisible)tip.Hide();
        }
        internal void Show(List<string> messages){
            if(messages.Count==0)return;
            if(toast==null){
                toast=Create(false);
                toast.MouseLeftButtonDown+=delegate{Dismiss();};
            }
            var panel=new StackPanel();
            var header=new DockPanel();
            var close=Label("×",18,"#ACB6C7",false);DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            header.Children.Add(Label("ChargeBar",13,"#7EE5C5",true));panel.Children.Add(header);
            foreach(var s in messages){
                var line=Label(s,14,"#F1F4F9",true);line.TextWrapping=TextWrapping.Wrap;
                line.Margin=new Thickness(0,5,0,1);panel.Children.Add(line);
            }
            toast.Content=Frame(panel);
            var p=Forms.Cursor.Position;
            Position(toast,new Bounds(p.X,p.Y,1,1),true);
            life.Stop();life.Start();
        }
        internal void Dismiss(){life.Stop();if(toast!=null)toast.Hide();}
        public void Dispose(){life.Stop();if(tip!=null)tip.Close();if(toast!=null)toast.Close();}
    }
}
