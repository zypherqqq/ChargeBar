// ChargeBar — GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ChargeBar {
    internal sealed partial class Popup {
        void ShowHistory(){
            var header=new DockPanel{Margin=new Thickness(0,0,0,9)};
            var open=ButtonOf(historyOpen?"‹  Устройства":"История заряда  ›","HistoryOpen",()=>{
                historyOpen=!historyOpen;Display();Child<ScrollViewer>("Scroll").ScrollToHome();
            });
            open.Background=Paint("#232731");
            if(!historyOpen){
                list.Children.Add(open);
                if(f.Predict && current.Count>0 && !current.All(d=>d.charging) &&
                   !Badge.For(current,true,false).Any(b=>Tracker.Active.Estimate(b.MeasureKey)!="")){
                    list.Children.Add(Note("Для прогноза времени работы пока мало данных."));
                }
                return;
            }
            Child<TextBlock>("Heading").Text="История заряда";
            var week=ButtonOf("Неделя","Week",()=>{weekly=true;Display();});
            var day=ButtonOf("Сутки","Day",()=>{weekly=false;Display();});
            Select(week,weekly);Select(day,!weekly);
            day.Margin=new Thickness(0,0,4,0);
            DockPanel.SetDock(week,Dock.Right);DockPanel.SetDock(day,Dock.Right);
            header.Children.Add(week);header.Children.Add(day);
            open.HorizontalAlignment=HorizontalAlignment.Left;header.Children.Add(open);list.Children.Add(header);
            long now=Tracker.Now;
            long window=weekly?604800:86400;
            bool any=false;
            foreach(var s in Tracker.Active.Data.Values.OrderBy(a=>a.Name)){
                var points=s.Points.Where(p=>p.At>=now-window&&p.At<=now).ToList();
                if(points.Count==0)continue;
                any=true;
                var panel=Group(list);
                var top=new DockPanel{Margin=new Thickness(13,11,13,0)};
                var last=points.Last();
                var caption=Text(Device.Fmt(last.Value),15,Device.LevelColor(last.Value),true);
                caption.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(caption,Dock.Right);top.Children.Add(caption);
                var title=Text(s.Name,14,light,true);title.ToolTip=s.Name;
                top.Children.Add(title);
                panel.Children.Add(top);
                var note=Text("Последний замер · "+LocalTime(last.At,"dd.MM  HH:mm"),12,dim,false);
                note.Margin=new Thickness(13,3,13,3);panel.Children.Add(note);
                panel.Children.Add(Chart(points,now,window));
            }
            list.Children.Add(Note(any?"Пропуски на графиках означают, что устройство не передавало данные.":"За этот период ещё нет показаний."));
        }
        static string LocalTime(long at,string format){return DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString(format);}
        static void Place(Canvas surface,UIElement child,double x,double y){
            Canvas.SetLeft(child,x);Canvas.SetTop(child,y);surface.Children.Add(child);
        }
        static FrameworkElement Chart(List<Sample> data,long now,long window){
            var canvas=new Canvas{Width=312,Height=108};
            const double start=34,end=305;
            double step=(end-start)/window;
            for(int n=0;n<3;n++){
                double y=11+35*n;
                Place(canvas,Text((100-n*50)+"%",10,dim,false),0,y-7);
                canvas.Children.Add(new Line{X1=start,Y1=y,X2=end,Y2=y,Stroke=Paint("#3A4250")});
            }
            for(int i=0;i<=4;i++){
                var label=Text(LocalTime(now-window+i*window/4,window==86400?"HH:mm":"dd.MM"),11,dim,false);
                label.Width=40;label.TextAlignment=TextAlignment.Center;
                Place(canvas,label,Math.Min(272,start+(end-start)*i/4-20),89);
            }
            var ink=Paint(mint);
            var line=new StreamGeometry();
            using(var path=line.Open()){
                long previous=0;

                foreach(var p in data){
                    var v=new Point(end-(now-p.At)*step,81-.70*p.Value);
                    if(previous==0||p.At-previous>600){
                        path.BeginFigure(v,false,false);
                        path.LineTo(new Point(v.X+.5,v.Y),true,false);
                    }else{
                        path.LineTo(v,true,false);
                    }
                    previous=p.At;
                }
            }
            line.Freeze();
            canvas.Children.Add(new Path{Data=line,Stroke=ink,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round,
                                         StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            var last=data.Last();
            Place(canvas,new Ellipse{Width=7,Height=7,Fill=ink},end-(now-last.At)*step-3.5,81-.70*last.Value-3.5);
            return new Viewbox{Child=canvas,Stretch=Stretch.Uniform,Margin=new Thickness(13,3,13,9)};
        }
    }
}
