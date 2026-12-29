// ChargeBar — GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;

namespace ChargeBar {
    public sealed class Cycle {
        public int Previous=-1;
        public bool Complete, Warned;
        public long Since;
        public List<int> Sent=new List<int>();
    }
    internal sealed class Sample {
        internal long At;
        internal int Value;
        internal bool Charging;
    }
    internal sealed class Series {
        internal string Name;
        internal List<Sample> Points=new List<Sample>();
        internal bool Record(Badge b,long now){
            Name=b.Label;
            long t=Math.Min(now,b.At>0?b.At:now);
            var p=Points.LastOrDefault();
            if(t<now-180 || (p!=null&&p.At>t))return false;
            if(p!=null&&t-p.At<55){
                if(p.Value==b.Percent&&p.Charging==b.Charging)return false;
                if(t/60==p.At/60)Points.RemoveAt(Points.Count-1);
            }
            Points.Add(new Sample{At=t,Value=b.Percent,Charging=b.Charging});
            return true;
        }
        // Estimate from the current continuous discharge only. Ignore a small
        // upward step from rounded measurements, stop at recharge or a long gap.
        internal int Minutes(long now){
            if(Points.Count<3)return 0;
            Sample end=Points.Last();
            if(end.Charging||end.Value<1||now-end.At>180)return 0;
            int i=Points.Count-1,peak=end.Value;
            while(i>0){
                var earlier=Points[i-1];
                if(earlier.Charging||Points[i].At-earlier.At>600||peak-earlier.Value>5||end.At-earlier.At>86400)break;
                peak=Math.Max(peak,earlier.Value);
                i--;
            }
            if(Points.Count-i<3)return 0;
            long duration=end.At-Points[i].At;
            int loss=Points[i].Value-end.Value;
            if(duration<600||loss<3)return 0;
            double estimate=end.Value*duration/(60.0*loss);
            return estimate>43200?0:Math.Max(1,(int)Math.Round(estimate));
        }
    }
    internal sealed class Tracker {
        internal static Tracker Active=new Tracker();
        internal readonly Dictionary<string,Series> Data=new Dictionary<string,Series>();
        internal Dictionary<string,Cycle> Cycles=new Dictionary<string,Cycle>();
        internal static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
        static Features F {get{return Features.Current;}}
        static long Window {get{return F.History?604800:F.Predict?86400:0;}}
        bool changed,dirty;
        internal bool SaveError;
        const string FileName="samples.tsv";
        internal void Load(long now){
            Cycles=Local.Read<Dictionary<string,Cycle>>("alerts.json");
            foreach(var k in Cycles.Keys.ToList())if(Cycles[k]==null||Cycles[k].Sent==null)Cycles.Remove(k);
            try{
                if(File.Exists(Local.PathFor(FileName))){
                    foreach(var row in File.ReadLines(Local.PathFor(FileName))){
                        var v=row.Split('\t');
                        long t;int pct;
                        if(v.Length!=5||!Int64.TryParse(v[2],out t)||t>now||!Int32.TryParse(v[3],out pct)||pct<0||pct>100)continue;
                        var a=Trace(v[0]);a.Name=v[1];
                        a.Points.Add(new Sample{At=t,Value=pct,Charging=v[4]=="1"});
                    }
                }
                Prune(now);
                Flush();
            }catch{SaveError=true;}
        }
        Series Trace(string key){
            Series a;
            if(!Data.TryGetValue(key,out a))Data[key]=a=new Series();
            return a;
        }
        internal void Prune(long now){
            foreach(var key in Data.Keys.ToArray()){
                var list=Data[key].Points;
                if(list.RemoveAll(p=>Window==0||p.At<now-Window)>0)dirty=true;
                if(list.Count==0)Data.Remove(key);
            }
        }
        static string Safe(string s){return (s??"").Replace('\t',' ').Replace('\n',' ').Replace('\r',' ');}
        internal void Flush(){
            if(!dirty&&!changed)return;
            try{
                if(changed){Local.Save("alerts.json",Cycles);changed=false;}
                if(dirty){
                    var sb=new StringBuilder();
                    foreach(var kv in Data){
                        string header=Safe(kv.Key)+"\t"+Safe(kv.Value.Name)+"\t";
                        foreach(var p in kv.Value.Points)sb.Append(header).Append(p.At).Append('\t').Append(p.Value).Append(p.Charging?"\t1\n":"\t0\n");
                    }
                    Local.Write(FileName,sb.ToString());dirty=false;
                }
                SaveError=false;
            }catch{SaveError=true;}
        }
        internal string Estimate(string key){
            Series a;
            if(!F.Predict||String.IsNullOrEmpty(key)||!Data.TryGetValue(key,out a))return "";
            int n=a.Minutes(Now);
            if(n==0)return "";
            if(n>=1440)return "≈ "+(n/1440)+" д "+(n%1440/60)+" ч";
            return "≈ "+(n>=60?n/60+" ч ":"")+(n%60==0?"":n%60+" мин").TrimEnd();
        }
        Cycle State(string key){
            Cycle c;
            if(!Cycles.TryGetValue(key,out c)){Cycles[key]=c=new Cycle();changed=true;}
            return c;
        }
        void CheckLevel(Badge b,List<string> messages){
            var c=State(b.Key);
            int pct=b.Percent;
            if(c.Sent.RemoveAll(n=>pct>=n+10 || pct==100 || (b.Charging&&pct>n))!=0)changed=true;
            bool crossed=false;
            if(!b.Charging){
                foreach(int n in F.Limits){
                    if(pct>n||c.Sent.Contains(n))continue;
                    c.Sent.Add(n);changed=true;
                    if(c.Previous<0||c.Previous>n)crossed=true;
                }
            }
            if(F.Low&&crossed)messages.Add(b.Label+" · осталось "+Device.Fmt(pct));
            if(c.Complete&&pct<=90){c.Complete=false;changed=true;}
            if(pct==100&&!c.Complete){
                if(F.Full&&c.Previous>=0&&c.Previous<100)messages.Add(b.Label+" · заряд 100%");
                c.Complete=true;changed=true;
            }
            if(c.Previous!=pct){c.Previous=pct;changed=true;}
        }
        void CheckPair(Device d,long now,List<string> messages){
            int left=d.parts[0],right=d.parts[1];
            var c=State(d.Stable+":balance");
            bool valid=left>=0&&right>=0&&left<=100&&right<=100&&d.parts[3]<=0&&d.parts[4]<=0;
            int gap=Math.Abs(left-right);
            if(!valid||gap<F.Delta||now-c.Since>180){
                if(c.Since!=0){c.Since=0;changed=true;}
                if(valid&&gap<=F.Delta-5 && c.Warned){c.Warned=false;changed=true;}
            }
            if(!valid||gap<F.Delta||c.Warned)return;
            if(c.Since==0){c.Since=now;changed=true;return;}
            if(now-c.Since<45)return;
            c.Warned=true;changed=true;
            if(F.Difference)messages.Add(d.Name+" · левый "+Device.Fmt(left)+", правый "+Device.Fmt(right)+"\nБольшая разница в заряде наушников");
        }
        internal List<string> Observe(List<Device> devices,long now,bool silent){
            var messages=new List<string>();
            foreach(var b in Badge.For(devices,true,false)){
                if(b.At>0&&b.At<now-180)continue;
                if(Window>0&&Trace(b.Key).Record(b,now))dirty=true;
                CheckLevel(b,messages);
            }
            foreach(var d in devices.Where(x=>x.Known&&x.Split))CheckPair(d,now,messages);
            Prune(now);
            if(silent)messages.Clear();
            return messages;
        }
    }
}
