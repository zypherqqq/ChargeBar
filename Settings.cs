// ChargeBar — GPL-3.0-or-later
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

namespace ChargeBar {
    internal sealed partial class Popup {
        internal Action TestAlert;
        readonly Features f=Features.Current;
        StackPanel[] pages;
        readonly List<Button> tabs=new List<Button>();
        int page;
        CheckBox sign;
        StackPanel orderBox;
        string orderKey;
        Action paletteLabels;
        static readonly string dim="#ABB7CA",mint="#7EE5C5",light="#F2F5FB";
        static void Identify(FrameworkElement control,string id,string name){
            AutomationProperties.SetAutomationId(control,id);AutomationProperties.SetName(control,name);
        }
        static Button ButtonOf(string label,string id,Action click){
            var button=new Button{Content=label,Padding=new Thickness(9,7,9,7),FontSize=13,Foreground=Paint(mint)};
            Identify(button,id,label);
            button.Click+=delegate{click();};
            return button;
        }
        static void Select(Button b,bool active){
            b.Background=Paint(active?"#2A493F":"#242833");
            b.Foreground=Paint(active?"#93F2D2":"#BFC9D8");
            b.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
        }
        static StackPanel Group(StackPanel parent){
            var inner=new StackPanel();
            parent.Children.Add(new Border{Background=Paint("#232731"),CornerRadius=new CornerRadius(13),
                Margin=new Thickness(0,0,0,10),Child=inner});
            return inner;
        }
        static TextBlock Note(string value){
            var note=Text(value,12,dim,false);
            note.TextWrapping=TextWrapping.Wrap;note.LineHeight=18;
            note.Margin=new Thickness(6,1,6,9);return note;
        }
        static void Rule(StackPanel host){
            host.Children.Add(new Border{Background=Paint("#353B47"),Height=1,Margin=new Thickness(14,0,14,0)});
        }
        void Save(){
            try{f.Save();Child<TextBlock>("Hint").Text="";}catch{HintError();}
            if(Changed!=null)Changed();else ShowPreview();
            if(options){RefreshDevices();Reposition();}
        }
        CheckBox Toggle(StackPanel host,string name,string label,string note,bool initial,Action<bool> apply){
            if(host.Children.Count!=0)Rule(host);
            var box=new StackPanel{Margin=new Thickness(0,0,8,0)};
            box.Children.Add(Text(label,14,light,false));
            if(!String.IsNullOrEmpty(note)){
                var line=Note(note);line.Margin=new Thickness(0,3,0,0);
                box.Children.Add(line);
            }
            var cb=new CheckBox{IsChecked=initial,Content=box};
            Identify(cb,name,label);
            cb.Click+=delegate{apply(cb.IsChecked==true);Save();};
            host.Children.Add(cb);
            return cb;
        }
        Slider Range(StackPanel host,string id,string title,int min,int max,int value,string unit,Action<int> apply){
            var row=new DockPanel{Margin=new Thickness(14,0,14,10)};
            row.Children.Add(new TextBlock{Text=title,Width=95,VerticalAlignment=VerticalAlignment.Center,FontSize=13,Foreground=Paint(dim)});
            var amount=Text(value+unit,13,light,true);
            amount.Width=60;amount.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(amount,Dock.Right);row.Children.Add(amount);
            var slider=new Slider{Minimum=min,Maximum=max,Value=value};
            Identify(slider,id,title);
            slider.ValueChanged+=delegate{
                int n=(int)Math.Round(slider.Value);amount.Text=n+unit;apply(n);Save();
            };
            row.Children.Add(slider);host.Children.Add(row);
            return slider;
        }
        void Configure(){
            pages=new[]{"Look","Tray","Alerts","Power"}.Select(k=>Child<StackPanel>(k)).ToArray();
            var names=new[]{"Вид","Панель","Сигналы","Заряд"};
            for(int i=0;i<pages.Length;i++){
                int target=i;
                var b=ButtonOf(names[i],"Tab"+pages[i].Name,()=>Tab(target));
                b.Margin=new Thickness(1,0,1,0);b.Padding=new Thickness(4,9,4,9);
                tabs.Add(b);Child<UniformGrid>("Tabs").Children.Add(b);
            }
            sign=Toggle(Child<StackPanel>("NumberGroup"),"PercentSign","Знак % после цифр","",f.Sign,v=>f.Sign=v);
            Appearance();TrayOptions();Notifications();PowerOptions();
            Tab(0);
            w.IsVisibleChanged+=delegate{Cards.PanelOpen=w.IsVisible;};
        }
        internal void Tab(int n){
            page=n;
            for(int i=0;i<pages.Length;i++){
                Select(tabs[i],i==page);
                pages[i].Visibility=i==page?Visibility.Visible:Visibility.Collapsed;
            }
            if(n==1)RefreshDevices();
            Child<ScrollViewer>("Options").ScrollToHome();
            if(w.IsVisible)Reposition();
        }
        void Appearance(){
            var g=Group(pages[0]);
            var area=new StackPanel{Visibility=f.Palette?Visibility.Visible:Visibility.Collapsed};
            var summary=Note("");
            Toggle(g,"Palette","Свои цвета и пороги","Только для цифр. Значки остаются белыми.",f.Palette,v=>{
                f.Palette=v;area.Visibility=v?Visibility.Visible:Visibility.Collapsed;paletteLabels();
            });
            g.Children.Add(area);
            Slider high=null;
            var mid=Range(area,"Mid","Средний от",1,f.High-1,f.Mid,"%",v=>{
                f.Mid=v;high.Minimum=v+1;paletteLabels();
            });
            high=Range(area,"High","Высокий от",f.Mid+1,100,f.High,"%",v=>{
                f.High=v;mid.Maximum=v-1;paletteLabels();
            });
            var palette=new[]{"#FF6469","#FF9D4D","#FFDF48","#59EF8B","#51DFD2","#75B9FF","#C190FF","#FF92BD","#FFFFFF"};
            var choice=new Button[3,palette.Length];
            var ranges=new TextBlock[3];
            for(int i=0;i<3;i++){
                var row=new DockPanel{Margin=new Thickness(14,0,12,7)};
                var label=Text("",12,light,true);label.Width=78;ranges[i]=label;row.Children.Add(label);
                var grid=new UniformGrid{Rows=1};
                for(int j=0;j<palette.Length;j++){
                    int a=i,ix=j;
                    var color=palette[j];
                    var b=ButtonOf(color,"Color"+i+"_"+j,()=>{f.Colors[a]=palette[ix];paletteLabels();Save();});
                    b.Padding=new Thickness(1);b.Height=26;b.ToolTip=color;
                    choice[i,j]=b;grid.Children.Add(b);
                }
                row.Children.Add(grid);area.Children.Add(row);
            }
            var defaults=ButtonOf("Вернуть стандартные цвета и пороги","ResetPalette",()=>{
                f.Colors=new Features().Colors;
                if(f.High<=25)high.Value=75;
                mid.Value=25;high.Value=75;paletteLabels();Save();
            });
            defaults.HorizontalAlignment=HorizontalAlignment.Center;defaults.Margin=new Thickness(0,0,0,6);
            area.Children.Add(defaults);pages[0].Children.Add(summary);
            paletteLabels=()=>{
                int m=f.Palette?f.Mid:25,h=f.Palette?f.High:75;
                summary.Text="Пороги цвета · "+m+"% и "+h+"%. Для уведомлений откройте вкладку «Сигналы».";
                int[] cutoffs={0,m,h,101};
                for(int i=0;i<3;i++){
                    ranges[i].Text=cutoffs[i]+(cutoffs[i]+1==cutoffs[i+1]?"":"–"+(cutoffs[i+1]-1))+"%";
                    ranges[i].Foreground=Paint(f.Colors[i]);
                    for(int j=0;j<palette.Length;j++){
                        choice[i,j].Content=new Border{CornerRadius=new CornerRadius(10),Width=19,Height=19,
                            Background=Paint(palette[j]),Child=new TextBlock{Text=palette[j]==f.Colors[i]?"✓":"",
                            FontWeight=FontWeights.Bold,Foreground=Paint("#14232E"),HorizontalAlignment=HorizontalAlignment.Center,
                            VerticalAlignment=VerticalAlignment.Center}};
                    }
                }
            };
            paletteLabels();
        }
        void TrayOptions(){
            var g=Child<StackPanel>("TrayGroup");
            var spacing=new StackPanel{Visibility=f.Spacing?Visibility.Visible:Visibility.Collapsed};
            Toggle(g,"Spacing","Расстояние между значками","Шаг между центрами кнопок в Smooth",f.Spacing,v=>{
                f.Spacing=v;spacing.Visibility=v?Visibility.Visible:Visibility.Collapsed;
            });
            Range(spacing,"Step","Шаг",26,36,f.Step," пикс.",v=>f.Step=v);
            g.Children.Add(spacing);
            Toggle(g,"Sort","Свой порядок","",f.Sort,v=>f.Sort=v);
            Toggle(g,"Hide","Скрывать выбранные значки","В списке устройств и в уведомлениях они останутся.",f.Hide,v=>f.Hide=v);
            orderBox=Group(pages[1]);
            pages[1].Children.Add(Note("Список обновляется при подключении. Без данных о заряде значок исчезает сам. Если скрыты все значки, откройте ChargeBar.exe ещё раз."));
        }
        void RefreshDevices(){
            var items=Badge.For(current,Child<CheckBox>("Separate").IsChecked==true,false).OrderBy(b=>f.Rank(b.Key)).ThenBy(b=>b.Id).ToList();
            var state=f.Hide+"|"+f.Sort+"|"+String.Join("\n",items.Select(b=>b.Key+":"+b.Label+":"+f.Hidden.Contains(b.Key)));
            if(orderKey==state)return;
            orderKey=state;
            orderBox.Children.Clear();
            if(items.Count==0){
                var empty=Note("Пока нет показаний.");empty.Margin=new Thickness(14);orderBox.Children.Add(empty);
            }
            for(int i=0;i<items.Count;i++){
                int index=i;
                var item=items[i];
                if(i>0)Rule(orderBox);
                var line=new DockPanel{Margin=new Thickness(12,6,8,6)};
                bool hidden=f.Hide&&f.Hidden.Contains(item.Key);
                var hide=ButtonOf(hidden?"Показать":"Скрыть","HideItem"+i,()=>{
                    if(!f.Hidden.Remove(item.Key))f.Hidden.Add(item.Key);Save();
                });
                hide.FontSize=12;hide.IsEnabled=f.Hide;hide.Width=72;hide.Padding=new Thickness(3,7,3,7);
                DockPanel.SetDock(hide,Dock.Right);line.Children.Add(hide);
                foreach(int d in new[]{1,-1}){
                    int next=index+d;
                    var move=ButtonOf(d==1?"↓":"↑",(d==1?"Down":"Up")+i,()=>{
                        var keys=items.Select(b=>b.Key).ToList();
                        keys[index]=keys[next];keys[next]=item.Key;
                        int position=0;
                        for(int j=0;j<f.Order.Count;j++)
                            if(keys.Contains(f.Order[j]))f.Order[j]=keys[position++];
                        f.Order.AddRange(keys.Skip(position));
                        Save();
                    });
                    move.FontSize=16;move.Width=30;move.Padding=new Thickness(1,3,1,3);
                    move.IsEnabled=f.Sort&&next>=0&&next<items.Count;
                    move.ToolTip=d==1?"Сдвинуть вправо":"Сдвинуть влево";
                    DockPanel.SetDock(move,Dock.Right);line.Children.Add(move);
                }
                var name=Text(item.Label,13,hidden?dim:light,false);name.ToolTip=item.Label;
                line.Children.Add(name);orderBox.Children.Add(line);
            }
        }
        void Notifications(){
            var low=Group(pages[2]);
            var edit=new StackPanel{Margin=new Thickness(14,0,14,12),IsEnabled=f.Low};
            Toggle(low,"Low","Низкий заряд","Один раз при пересечении каждого порога",f.Low,v=>{f.Low=v;edit.IsEnabled=v;});
            var row=new DockPanel();
            var input=new TextBox{Text=String.Join(", ",f.Limits),MaxLength=64,FontSize=15,Padding=new Thickness(9,6,9,6),
                CaretBrush=Brushes.White,Background=Paint("#171A21"),Foreground=Brushes.White,BorderBrush=Paint("#4D5B69"),
                VerticalContentAlignment=VerticalAlignment.Center};
            Identify(input,"Limits","Пороги предупреждений в процентах");
            var hint=Note("Введите от 1 до 10 значений в процентах через запятую. Например, 30, 15, 5.");
            hint.Margin=new Thickness(0,6,0,0);
            Action commit=()=>{
                int[] values;
                if(!Features.TryLimits(input.Text,out values)){
                    hint.Text="Укажите от 1 до 10 целых чисел от 1 до 99 через запятую.";hint.Foreground=Paint("#FF9097");return;
                }
                f.Limits=values;input.Text=String.Join(", ",values);
                Save();
                hint.Text="Пороги · "+String.Join("   ",values.Select(n=>n+"%"));hint.Foreground=Paint(mint);
            };
            input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;commit();}};
            input.TextChanged+=delegate{hint.Text="Нажмите «Применить» или Enter.";hint.Foreground=Paint(dim);};
            var apply=ButtonOf("Применить","ApplyLimits",commit);
            apply.Margin=new Thickness(8,0,0,0);apply.Background=Paint("#2B463F");
            DockPanel.SetDock(apply,Dock.Right);row.Children.Add(apply);row.Children.Add(input);
            edit.Children.Add(row);edit.Children.Add(hint);low.Children.Add(edit);
            var g=Group(pages[2]);
            Toggle(g,"Full","Полная зарядка","Когда заряд достигнет 100%",f.Full,v=>f.Full=v);
            var delta=new StackPanel{Visibility=f.Difference?Visibility.Visible:Visibility.Collapsed};
            Toggle(g,"Difference","Разница между наушниками","При устойчивой разнице в уровне заряда",f.Difference,v=>{
                f.Difference=v;delta.Visibility=v?Visibility.Visible:Visibility.Collapsed;
            });
            Range(delta,"Delta","Разница от",5,60,f.Delta," п. п.",v=>f.Delta=v);
            g.Children.Add(delta);
            Toggle(g,"Quiet","Игровой режим","Отключать уведомления в полноэкранных играх и приложениях",f.Quiet,v=>f.Quiet=v);
            var test=ButtonOf("Проверить уведомление","TestAlert",()=>{if(TestAlert!=null)TestAlert();});
            test.Background=Paint("#242D35");test.Padding=new Thickness(8,10,8,10);
            pages[2].Children.Add(test);
        }
        void PowerOptions(){
            var g=Child<StackPanel>("PowerGroup");
            Toggle(g,"Hover","Карточка при наведении","Название, заряд и подключение",f.Hover,v=>f.Hover=v);
            Toggle(g,"Animate","Пульсация при зарядке","Когда устройство сообщает о зарядке",f.Animate,v=>f.Animate=v);
            var stats=Group(pages[3]);
            Toggle(stats,"Predict","Прогноз времени работы","После 10 минут наблюдения и снижения заряда минимум на 3 п. п.",f.Predict,v=>f.Predict=v);
            Toggle(stats,"History","История заряда","Графики за сутки и неделю в главном окне",f.History,v=>{f.History=v;if(!v)historyOpen=false;});
            pages[3].Children.Add(Note("История хранится на этом компьютере до 7 дней. Без истории для прогноза нужны только последние сутки. Если оба переключателя выключены, замеры удаляются."));
        }
    }
}
