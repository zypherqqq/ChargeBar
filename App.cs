// ChargeBar — GPL-3.0-or-later
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

[assembly:AssemblyTitle("ChargeBar")]
[assembly:AssemblyProduct("ChargeBar")]
[assembly:AssemblyDescription("Заряд беспроводных устройств на панели задач")]
[assembly:AssemblyCopyright("ChargeBar · BatteryHub 2.8 · GPL-3.0-or-later")]
[assembly:AssemblyVersion("2.0.0.0")]

namespace ChargeBar {
    internal sealed class App : Application {
        List<Device> devices=new List<Device>();
        Popup popup;
        Shell shell;
        DispatcherTimer clock;
        DispatcherTimer debounced;
        bool busy,failed,done,queued;
        DateTime stamp;
        int missing;
        DispatcherTimer magicTimer;
        DateTime lastMagic;
        bool hasMagic;
        List<Device> raw=new List<Device>();
        string signature="";
        void ApplyLive(bool force){
            var recent=MagicPods.Read();
            hasMagic=recent.Count!=0;
            var live=MagicPods.Merge(raw,recent,DateTimeOffset.Now.ToUnixTimeSeconds());
            string id=String.Join("\n",live.Select(d=>d.key+" "+d.Tip+" "+d.Info));
            if(!force&&id==signature)return;
            stamp=DateTime.Now;
            devices=live;
            signature=id;
            var alerts=Tracker.Active.Observe(devices,Tracker.Now,false);
            Tracker.Active.Flush();
            if(alerts.Count!=0&&(!Features.Current.Quiet||!Cards.FullScreen()))shell.Cards.Show(alerts);
            Paint(force);
        }
        void Start(bool background) {
            Features.Load();
            Tracker.Active.Load(Tracker.Now);
            popup=new Popup();
            shell=new Shell();
            popup.Exit=Finish;
            popup.Refresh=Poll;
            popup.Changed=()=>{
                Tracker.Active.Prune(Tracker.Now);Tracker.Active.Flush();
                shell.Cards.Hide();
                Paint(true);
            };
            popup.TestAlert=()=>shell.Cards.Show(new List<string>{"Проверка уведомлений · заряд "+Features.Current.Limits[0]+"%"});
            shell.Click=options=>Dispatcher.BeginInvoke((Action)(()=>popup.Open(options,true)));
            clock=new DispatcherTimer{Interval=TimeSpan.FromMinutes(1)};
            clock.Tick+=delegate{Poll();};clock.Start();
            debounced=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
            debounced.Tick+=delegate{debounced.Stop();if(busy)queued=true;else Poll();};
            shell.DeviceChange=()=>{debounced.Stop();debounced.Start();};
            magicTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
            lastMagic=MagicPods.Modified;
            magicTimer.Tick+=delegate{
                var t=MagicPods.Modified;
                if(t!=lastMagic || (hasMagic && (DateTime.UtcNow-t).TotalSeconds>MagicPods.Lifetime)){
                    lastMagic=t;ApplyLive(false);
                }
            };
            magicTimer.Start();
            Poll();
            if(!background)popup.Open(false,false);
        }
        void Paint(bool force){
            popup.Update(devices,stamp,busy,failed);
            shell.Set(Badge.Layout(Badge.For(devices,Preferences.SplitPods,failed),Preferences.Numbers),force);
        }
        async void Poll(){
            if(done||busy)return;
            busy=true;
            Paint(false);
            try{
                var fresh=await Task.Run(()=>Reader.Read());
                if(done)return;
                // One missed BLE advertisement must not remove the pin for a whole minute.
                var previous=devices.FirstOrDefault(d=>d.Known&&d.key.StartsWith("airpods:"));
                if(previous!=null && !fresh.Any(x=>x.key==previous.key) && missing==0){
                    missing=1;
                    var extra=await Task.Run(()=>Reader.Read());
                    if(done)return;
                    foreach(var a in extra.Where(d=>d.key==previous.key))fresh.Add(a);
                }
                if(fresh.Any(x=>x.Known&&x.key.StartsWith("airpods:")))missing=0;
                raw=fresh;
                stamp=DateTime.Now;
                failed=false;
            }catch{
                failed=true;
                raw=new List<Device>();
            }
            if(done)return;
            busy=false;
            ApplyLive(true);
            if(queued){queued=false;debounced.Start();}
        }
        void Finish(){
            if(done)return;
            done=true;
            clock.Stop();
            magicTimer.Stop();
            debounced.Stop();
            Tracker.Active.Flush();
            shell.Dispose();
            popup.Shutdown();
            Shutdown();
        }
        void Preview(string folder){
            Directory.CreateDirectory(folder);
            Features.Load();
            var snapshot=MagicPods.Live(Reader.Read());
            var panel=new Popup();
            panel.Update(snapshot,DateTime.Now,false,false);
            panel.Capture(Path.Combine(folder,"devices.png"),false);
            panel.Capture(Path.Combine(folder,"options.png"),true);
            foreach(var b in Badge.Layout(Badge.For(snapshot,Preferences.SplitPods,false),Preferences.Numbers))using(var bitmap=b.Draw())bitmap.Save(Path.Combine(folder,"icon"+b.Id+".png"),System.Drawing.Imaging.ImageFormat.Png);
            File.WriteAllLines(Path.Combine(folder,"readings.txt"),snapshot.Select(d=>d.Tip));
            panel.Shutdown();
        }
        [STAThread]
        static int Main(string[] args) {
            bool owner;
            using(var gate=new Mutex(true,@"Local\ChargeBar.Desktop.1",out owner))
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ChargeBar.Show.1")){
                if(!owner){show.Set();return 0;}
                try {
                    var app=new App{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    if(args.Length==2&&args[0]=="--preview"){app.Preview(args[1]);return 0;}
                    var evt=ThreadPool.RegisterWaitForSingleObject(show,(s,t)=>{
                        app.Dispatcher.BeginInvoke((Action)(()=>{if(!app.done){app.popup.Open(false,false);if((DateTime.Now-app.stamp).TotalSeconds>10)app.Poll();}}));
                    },null,Timeout.Infinite,false);
                    app.Startup+=delegate{app.Start(args.Contains("--background"));};
                    app.SessionEnding+=delegate{if(app.shell!=null)app.Finish();};
                    app.Run();
                    evt.Unregister(null);
                    return 0;
                }catch(Exception ex){
                    if(args.Length==2&&args[0]=="--preview")File.WriteAllText(Path.Combine(args[1],"error.txt"),ex.ToString());
                    else MessageBox.Show("Ошибка ChargeBar.\n"+ex.GetBaseException().Message,"ChargeBar",MessageBoxButton.OK,MessageBoxImage.Error);
                    return 1;
                }finally{gate.ReleaseMutex();}
            }
        }
    }
}
