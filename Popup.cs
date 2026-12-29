// ChargeBar — GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

namespace ChargeBar {
    internal sealed partial class Popup {
        readonly Window w;
        readonly StackPanel list;
        readonly Button refresh;
        bool options;
        bool preview;
        bool pinnedByClick;
        List<Device> current=new List<Device>();
        bool changingSizes;
        System.Drawing.Point anchor;
        internal Action Refresh,Exit,Changed;
        internal bool Visible {get{return w.IsVisible;}}
        T Child<T>(string name) where T:FrameworkElement {return (T)w.FindName(name);}
        static Brush Paint(string hex){
            var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }
        static TextBlock Text(string s,double size,string color,bool bold){
            return new TextBlock{Text=s,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=Paint(color),
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        static Border Bar(int pct,string color){
            var grid=new Grid();
            double value=Math.Max(0,Math.Min(100,pct));
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(value,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(100-value,GridUnitType.Star)});
            if(value>0)grid.Children.Add(new Border{CornerRadius=new CornerRadius(2),Background=Paint(color)});
            return new Border{Height=4,CornerRadius=new CornerRadius(2),Background=Paint("#3B414F"),Child=grid,Margin=new Thickness(0,8,0,0)};
        }
        static UIElement Row(Device d){
            var inner=new StackPanel();
            string color=d.Known?d.Color:"#A3AEBE";
            var title=new DockPanel();
            var glyph=Text(d.Icon,21,"#FFFFFF",false);
            glyph.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            glyph.HorizontalAlignment=HorizontalAlignment.Center;
            title.Children.Add(new Border{Width=41,Height=41,CornerRadius=new CornerRadius(12),Child=glyph,Background=Paint("#343A45"),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,12,0)});
            var right=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var line=new DockPanel();
            if(!d.Split){
                var amount=Text(d.Known?Device.Fmt(d.percent):"—",21,color,true);
                amount.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(amount,Dock.Right);
                line.Children.Add(amount);
            }
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var name=Text(d.Name,15,"#F0F3FA",true);
            name.ToolTip=d.Name;
            words.Children.Add(name);
            string estimate=d.Split||d.charging?"":Tracker.Active.Estimate(d.Stable);
            var info=Text(d.Info+(estimate==""?"":"  ·  "+estimate),12,"#AFB9CA",false);info.Margin=new Thickness(0,2,0,0);
            words.Children.Add(info);line.Children.Add(words);right.Children.Add(line);
            if(!d.Split&&d.Known)right.Children.Add(Bar(d.percent,"#E4E8EF"));
            title.Children.Add(right);
            inner.Children.Add(title);
            if(d.Split){
                int count=0;
                for(int i=0;i<3;i++)if(d.parts[i]>=0&&d.parts[i]<=100)count++;
                var cells=new System.Windows.Controls.Primitives.UniformGrid{Columns=Math.Max(1,count),Margin=new Thickness(-6,14,-6,0)};
                for(int i=0;i<3;i++){
                    if(d.parts[i]<0||d.parts[i]>100)continue;
                    var stack=new StackPanel{Margin=new Thickness(6,0,6,0)};
                    var line2=new DockPanel();
                    int p=d.parts[i];bool charging=d.parts[i+3]>0;
                    string tint=Device.LevelColor(p);
                    var n=Text((charging?"⚡":"")+Device.Fmt(p),15,tint,true);
                    DockPanel.SetDock(n,Dock.Right);line2.Children.Add(n);
                    line2.Children.Add(Text(Device.Labels[i],12,"#BDC7D7",false));
                    stack.Children.Add(line2);stack.Children.Add(Bar(p,"#E4E8EF"));
                    stack.ToolTip=Device.Labels[i]+" · "+Device.Fmt(p)+(charging?" · Заряжается":"");
                    string eta=charging?"":Tracker.Active.Estimate(d.Component(i));
                    if(eta!=""){var prediction=Text(eta,12,"#C6D4E5",false);prediction.Margin=new Thickness(0,5,0,0);stack.Children.Add(prediction);}
                    cells.Children.Add(stack);
                }
                inner.Children.Add(cells);
            }
            var box=new Border{Background=Paint("#232731"),CornerRadius=new CornerRadius(13),Margin=new Thickness(0,0,0,8),
                       Padding=new Thickness(14,13,14,14),Child=inner};
            return box;
        }
        internal Popup(){
            using(var markup=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))w=(Window)XamlReader.Load(markup);
            list=Child<StackPanel>("List");refresh=Child<Button>("Refresh");
            refresh.Click+=delegate{Refresh();};
            Child<Button>("Settings").Click+=delegate{SetOptions(!options);Reposition();};
            Child<Button>("Close").Click+=delegate{w.Hide();};
            Child<Button>("Exit").Click+=delegate{Exit();};
            Configure();
            var start=Child<CheckBox>("Startup");
            var split=Child<CheckBox>("Separate");
            var numbers=Child<CheckBox>("Numbers");
            numbers.IsChecked=Preferences.Numbers;
            var iconSlider=Child<Slider>("IconSize");
            var textSlider=Child<Slider>("TextSize");
            iconSlider.Value=Icons.IconSize;
            textSlider.Value=Icons.TextSize;
            iconSlider.ValueChanged+=delegate{SaveSizes();};
            textSlider.ValueChanged+=delegate{SaveSizes();};
            Child<Button>("ResetSizes").Click+=delegate{
                changingSizes=true;
                iconSlider.Value=Icons.DefaultIcon;textSlider.Value=Icons.DefaultText;
                changingSizes=false;
                SaveSizes();
            };
            numbers.Click+=delegate{
                try{Preferences.Numbers=numbers.IsChecked==true;Changed();ShowPreview();}catch{numbers.IsChecked=Preferences.Numbers;HintError();}
            };
            start.IsChecked=Preferences.StartOnLogin;split.IsChecked=Preferences.SplitPods;
            start.Click+=delegate{
                try{Preferences.StartOnLogin=start.IsChecked==true;}catch{start.IsChecked=Preferences.StartOnLogin;HintError();}
            };
            split.Click+=delegate{
                try{Preferences.SplitPods=split.IsChecked==true;Changed();RefreshDevices();Reposition();}catch{split.IsChecked=Preferences.SplitPods;HintError();}
            };
            w.KeyDown+=(s,e)=>{if(e.Key==Key.Escape){if(options){SetOptions(false);Reposition();}else if(historyOpen){historyOpen=false;Display();}else w.Hide();}};
            w.Deactivated+=delegate{if(!preview && w.IsVisible)w.Hide();};
            w.Closing+=(s,e)=>{if(!closed){e.Cancel=true;w.Hide();}};
        }
        bool closed;
        internal void Shutdown(){closed=true;w.Close();}
        void HintError(){Child<TextBlock>("Hint").Text="Не удалось сохранить настройку.";}
        void SaveSizes(){
            if(changingSizes)return;
            Icons.IconSize=(int)Math.Round(Child<Slider>("IconSize").Value);
            Icons.TextSize=(int)Math.Round(Child<Slider>("TextSize").Value);
            try{Preferences.SaveSize();}catch{HintError();}
            if(Changed!=null)Changed();else ShowPreview();
        }
        void ShowPreview(){
            bool numbers=Child<CheckBox>("Numbers").IsChecked==true;
            Child<TextBlock>("IconValue").Text=Icons.IconSize+" пикс.";
            Child<TextBlock>("TextValue").Text=numbers?Icons.TextSize+" пикс.":"Выкл.";
            Child<Slider>("TextSize").IsEnabled=numbers;
            sign.IsEnabled=numbers;
            StackPanel box=Child<StackPanel>("Preview");
            box.Children.Clear();
            var examples=Badge.Layout(Badge.For(current,Child<CheckBox>("Separate").IsChecked==true,false),numbers);
            if(examples.Count==0){
                box.Children.Add(Text("Нет показаний",12,"#B8C2D0",false));
                return;
            }
            var src=PresentationSource.FromVisual(w);
            double dpi=src==null?1:src.CompositionTarget.TransformToDevice.M11;
            int n=(int)Math.Round(32*dpi);
            foreach(var example in examples.Take(7)){
                using(var bitmap=Icons.Draw(example,n)){
                    var data=bitmap.LockBits(new System.Drawing.Rectangle(0,0,n,n),
                        System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    try{
                        var img=BitmapSource.Create(n,n,96*dpi,96*dpi,PixelFormats.Pbgra32,null,data.Scan0,data.Stride*n,data.Stride);
                        img.Freeze();
                        box.Children.Add(new Image{Source=img,Width=32,Height=32,Margin=new Thickness((f.Interval(examples.Count)-32)*.5,0,(f.Interval(examples.Count)-32)*.5,0),ToolTip=example.Tip,SnapsToDevicePixels=true});
                    }finally{bitmap.UnlockBits(data);}
                }
            }
        }
        void SetOptions(bool value){
            options=value;
            Child<ScrollViewer>("Options").Visibility=value?Visibility.Visible:Visibility.Collapsed;
            Child<System.Windows.Controls.Primitives.UniformGrid>("Tabs").Visibility=value?Visibility.Visible:Visibility.Collapsed;
            if(value){ShowPreview();RefreshDevices();Tab(page);}
            Child<ScrollViewer>("Scroll").Visibility=value?Visibility.Collapsed:Visibility.Visible;
            Child<TextBlock>("Heading").Text=value?"Настройки":"Заряд устройств";
            var settings=Child<Button>("Settings");
            settings.Content=value?"\uE72B":"\uE713";
            settings.ToolTip=value?"Вернуться к устройствам":"Настройки";
            if(!value)Display();
        }
        internal void Update(List<Device> data,DateTime time,bool busy,bool failed){
            if(closed)return;
            current=data;
            if(options){ShowPreview();RefreshDevices();}
            refresh.IsEnabled=!busy;
            Child<TextBlock>("Time").Text=busy?"Проверяю заряд…":failed?"Не удалось обновить заряд":"Обновлено в "+time.ToString("HH:mm:ss");
            Child<System.Windows.Shapes.Ellipse>("Dot").Fill=Paint(busy?"#93BFFF":failed?"#FF9088":"#67E2BD");
            reading=busy;readFailed=failed;
            if(!options)Display();
            else if(w.IsVisible)Reposition();
        }
        bool reading,readFailed,historyOpen,weekly;
        void Display(){
            Child<TextBlock>("Heading").Text="Заряд устройств";
            var data=current;
            bool busy=reading,failed=readFailed;
            list.Children.Clear();
            if(data.Count==0&&!historyOpen){
                var note=Text(busy?"Идёт поиск устройств Bluetooth и USB.":failed?"Модуль чтения не ответил. Попробуйте обновить ещё раз.":
                       "Нет доступных показаний. Подключите устройство Bluetooth или USB-приёмник.",14,"#CBD4E2",false);
                note.TextWrapping=TextWrapping.Wrap;
                note.Margin=new Thickness(14,18,14,18);
                list.Children.Add(new Border{Background=Paint("#232731"),CornerRadius=new CornerRadius(12),Child=note,Margin=new Thickness(0,0,0,10)});
            }else if(!historyOpen)foreach(var d in data)list.Children.Add(Row(d));
            if(f.History)ShowHistory();
            if(Tracker.Active.SaveError)list.Children.Add(Note("Не удалось сохранить данные на диске."));
            if(w.IsVisible)Reposition();
        }
        internal void Open(bool config,bool fromTray){
            if(closed)return;
            pinnedByClick=fromTray;
            historyOpen=false;
            anchor=Forms.Cursor.Position;
            SetOptions(config);
            if(!w.IsVisible){
                w.Opacity=0;
                w.Show();
            }
            Reposition();w.Opacity=1;w.Activate();
            Shell.SetForegroundWindow(new WindowInteropHelper(w).Handle);
        }
        void Reposition(){
            var bounds=Forms.Screen.FromPoint(anchor).WorkingArea;
            var full=Forms.Screen.FromPoint(anchor).Bounds;
            var source=PresentationSource.FromVisual(w);
            if(source==null)return;
            var scale=source.CompositionTarget.TransformToDevice;
            double x=scale.M11,y=scale.M22;
            Child<ScrollViewer>("Scroll").MaxHeight=Math.Max(90,Math.Min(historyOpen?630:444,bounds.Height/y-180));
            Child<ScrollViewer>("Options").MaxHeight=Math.Max(90,Math.Min(660,bounds.Height/y-226));
            w.UpdateLayout();
            double pw=w.ActualWidth*x,ph=w.ActualHeight*y;
            double left=pinnedByClick?anchor.X-pw/2:bounds.Right-pw-4;
            bool above=pinnedByClick&&anchor.Y<full.Top+full.Height/2;
            double top=above?Math.Max(bounds.Top,anchor.Y+25*y):pinnedByClick?Math.Min(bounds.Bottom,anchor.Y-25*y)-ph:bounds.Bottom-ph-5;
            left=Math.Max(bounds.Left,Math.Min(bounds.Right-pw,left));
            top=Math.Max(bounds.Top,Math.Min(bounds.Bottom-ph,top));
            SetWindowPos(new WindowInteropHelper(w).Handle,IntPtr.Zero,(int)left,(int)top,0,0,0x15);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        internal void Capture(string file,bool config){
            preview=true;SetOptions(config);
            w.Measure(new Size(w.Width,Double.PositiveInfinity));w.Arrange(new Rect(w.DesiredSize));w.UpdateLayout();
            var panel=(FrameworkElement)w.Content;
            panel.Measure(new Size(w.Width,Double.PositiveInfinity));panel.Arrange(new Rect(0,0,w.Width,panel.DesiredSize.Height));panel.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(w.Width),(int)Math.Ceiling(panel.DesiredSize.Height),96,96,PixelFormats.Pbgra32);
            bmp.Render(panel);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var output=System.IO.File.Create(file))enc.Save(output);
        }
    }
}
