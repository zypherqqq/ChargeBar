// ChargeBar — GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ChargeBar {
    public sealed class Device {
        public string key {get;set;}
        public string name {get;set;}
        public string via {get;set;}
        public string kind {get;set;}
        public int percent {get;set;}
        public bool charging {get;set;}
        public bool connected {get;set;}
        public bool asleep {get;set;}
        public int[] parts {get;set;}
        public string level {get;set;}
        public long? measuredAt {get;set;}
        internal bool Split {get{return parts!=null && parts.Length==6;}}
        internal string Stable {get{return Split?"buds:"+Name.ToUpperInvariant():key;}}
        internal string Component(int i){return Stable+":"+i;}
        internal bool Known {get{return connected && percent>=0 && percent<=100 && !asleep;}}
        internal string Name {
            get {
                if(key=="wlmouse:A880")return "WLMouse Beast X Max";
                if(name!=null && name.StartsWith("ZH870"))return "ZH870";
                return String.IsNullOrWhiteSpace(name)?"Устройство":name.Trim();
            }
        }
        internal int Slot {
            get {
                switch(kind){case "mouse":return 1;case "headset":return 2;
                    case "keyboard":return 5;case "gamepad":return 6;case "phone":return 7; default:return 8;}
            }
        }
        // Use the same cutoffs in the notification area and the details window.
        internal static string LevelColor(int value){
            if(value<0||value>100)return "#A3AEBE";
            return Features.Current.Color(value);
        }
        internal string Color {get{return LevelColor(percent);}}
        internal string Icon {
            get {
                switch(kind){case "mouse":return "\ue962";case "headset":return "\ue7f6";
                    case "keyboard":return "\ue765";case "gamepad":return "\ue7fc";case "phone":return "\ue8ea";default:return "\ue83f";}
            }
        }
        internal static string Fmt(int n){return n>=0&&n<=100?n+"%":"—";}
        internal static readonly string[] Labels={"Левый","Правый","Кейс"};
        internal string Link {
            get {
                string s=via??"";
                if(s.IndexOf("Bluetooth",StringComparison.OrdinalIgnoreCase)>=0 || s=="BLE")return "Bluetooth";
                if(s.Contains("2.4")||s.Contains("receiver")||s.Contains("dongle"))return "2,4 ГГц";
                if(s.Contains("USB"))return "USB";
                return s;
            }
        }
        internal string Info {
            get {
                if(!connected || asleep)return (Name=="ZH870"?"Приёмник 2,4 ГГц":"Нет связи")+"  ·  Нет данных";
                if(!Known)return Link+"  ·  Нет данных";
                return Link+(charging?"  ·  Заряжается":"");
            }
        }
        internal string Tip {
            get {
                if(!Known)return Name+"  ·  "+Info;
                if(Split)return Name+"\n"+String.Join("   ",Enumerable.Range(0,3).Where(i=>parts[i]>=0&&parts[i]<=100).Select(i=>Labels[i]+" "+Fmt(parts[i])+(parts[i+3]>0?" ⚡":"")));
                return Name+"  ·  "+Fmt(percent)+(charging?" ⚡":"")+"\n"+Link;
            }
        }
    }
    internal static class Reader {
        // Use the exact embedded build. No downloading or installation of system drivers.
        static string Unpack(){
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChargeBar");
            Directory.CreateDirectory(dir);
            using(var sha=SHA256.Create())
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("Engine.exe")){
                var sum=sha.ComputeHash(input);
                string file=Path.Combine(dir,"Reader-"+BitConverter.ToString(sum,0,10).Replace("-","")+".exe");
                if(File.Exists(file)){
                    using(var fs=File.OpenRead(file)){
                        if(sha.ComputeHash(fs).SequenceEqual(sum))return file;
                    }
                    throw new IOException("Файл модуля чтения изменён");
                }
                input.Position=0;
                string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(stream);
                    File.Move(temp,file);
                }finally{if(File.Exists(temp)) File.Delete(temp);}
                return file;
            }
        }
        internal static List<Device> Read(){
            string file=Unpack();
            var info=new ProcessStartInfo(file){
                WorkingDirectory=Path.GetDirectoryName(file),CreateNoWindow=true,UseShellExecute=false,
                RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,WindowStyle=ProcessWindowStyle.Hidden
            };
            using(var proc=Process.Start(info)){
                Task<string> stdout=proc.StandardOutput.ReadToEndAsync();
                if(!proc.WaitForExit(30000)){try{proc.Kill();}catch{} throw new TimeoutException();}
                if(proc.ExitCode!=0||!stdout.Wait(2000))throw new IOException("Модуль чтения недоступен");
                Device[] devices=new JavaScriptSerializer().Deserialize<Device[]>(stdout.Result);
                return devices.Where(x=>x!=null && !String.IsNullOrEmpty(x.key))
                        .GroupBy(x=>x.key).Select(g=>g.OrderByDescending(x=>x.Known).First())
                        .OrderBy(x=>x.Known?0:1).ThenBy(x=>x.Slot).ThenBy(x=>x.Name).ToList();
            }
        }
    }
    internal static class Preferences {
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string App=@"Software\ChargeBar";
        internal static int ReadSize(string name,int fallback,int min,int max){
            try{
                using(var k=Registry.CurrentUser.OpenSubKey(App)){
                    int n=k==null?fallback:Convert.ToInt32(k.GetValue(name,fallback));
                    return Math.Max(min,Math.Min(max,n));
                }
            }catch{return fallback;}
        }
        internal static void SaveSize(){
            using(var k=Registry.CurrentUser.CreateSubKey(App)){
                k.SetValue("IconSize",Icons.IconSize);
                k.SetValue("TextSize",Icons.TextSize);
            }
        }
        static string Command {get{return "\""+Assembly.GetExecutingAssembly().Location+"\" --background";}}
        internal static bool StartOnLogin {
            get{using(var k=Registry.CurrentUser.OpenSubKey(Run))return k!=null && (k.GetValue("ChargeBar") as string)==Command;}
            set{using(var k=Registry.CurrentUser.CreateSubKey(Run)){
                if(value)k.SetValue("ChargeBar",Command);
                else k.DeleteValue("ChargeBar",false);
            }}
        }
        internal static bool Numbers {
            get{using(var k=Registry.CurrentUser.OpenSubKey(App))return k==null || Convert.ToInt32(k.GetValue("Numbers",1))==1;}
            set{using(var k=Registry.CurrentUser.CreateSubKey(App))k.SetValue("Numbers",value?1:0);}
        }
        internal static bool SplitPods {
            get{using(var k=Registry.CurrentUser.OpenSubKey(App))return k==null || Convert.ToInt32(k.GetValue("Separate",1))==1;}
            set{using(var k=Registry.CurrentUser.CreateSubKey(App))k.SetValue("Separate",value?1:0);}
        }
    }
}
