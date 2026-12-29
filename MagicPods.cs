// ChargeBar — GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ChargeBar {
    // Read only the newest telemetry, never replay the last non-empty case measurement.
    internal static class MagicPods {
        internal const int Lifetime=80;
        static readonly string Log=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Packages\715AleksandrMaslov.MagicPods_vk1h99z2mpttm\TempState\MagicPodsServiceLog.txt");
        static readonly Regex report=new Regex(
            @"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\s+Srv\s+Info\s+\d+\s+(.{1,128}?)\s+Apple battery updated l=(-?\d{1,3}), lc=([01]), r=(-?\d{1,3}), rc=([01]), c=(-?\d{1,3}), cc=([01])\s*$",
            RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));
        internal static DateTime Modified {
            get {try{return File.GetLastWriteTimeUtc(Log);}catch{return DateTime.MinValue;}}
        }
        internal static List<Device> Read(){
            try{
                if((DateTime.UtcNow-Modified).TotalSeconds>Lifetime)return new List<Device>();
                using(var input=new FileStream(Log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    if(input.Length>32768)input.Seek(-32768,SeekOrigin.End);
                    using(var reader=new StreamReader(input,Encoding.UTF8,true))return Parse(reader.ReadToEnd(),DateTime.Now);
                }
            }catch{return new List<Device>();}
        }
        internal static List<Device> Parse(string text,DateTime now){
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var readings=new List<Device>();
            foreach(var line in text.Split('\n').Reverse()){
                if(line.IndexOf("Apple battery updated l=",StringComparison.Ordinal)<0 || line.Length>512)continue;
                var match=report.Match(line);
                if(!match.Success)continue;
                DateTime at;
                if(!DateTime.TryParseExact(match.Groups[1].Value,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out at))continue;
                string name=match.Groups[2].Value.Trim();
                if(!seen.Add(name)||(now-at).TotalSeconds>Lifetime||(now-at).TotalSeconds < -3)continue;
                int[] parts=new int[6];
                for(int i=0;i<3;i++){
                    int pct=Int32.Parse(match.Groups[3+i*2].Value,CultureInfo.InvariantCulture);
                    parts[i]=pct>=0&&pct<=100?pct:-1;
                    parts[i+3]=match.Groups[4+i*2].Value=="1"?1:0;
                }
                int pick=parts[0]<0?1:parts[1]<0||parts[0]<=parts[1]?0:1;
                if(parts[pick]<0)pick=2;
                readings.Add(new Device{key="magicpods:"+name,name=name,kind="headset",via="Bluetooth",
                    parts=parts,connected=true,percent=parts[pick],charging=parts[pick+3]==1,measuredAt=new DateTimeOffset(at).ToUnixTimeSeconds()});
            }
            return readings;
        }
        internal static List<Device> Merge(List<Device> raw,List<Device> magic,long now){
            var list=raw.Where(d=>d.Known).ToList();
            foreach(var m in magic){
                if(!m.measuredAt.HasValue||now-m.measuredAt.Value>Lifetime)continue;
                var same=list.Where(d=>d.kind=="headset" && d.Split &&
                    String.Equals(d.Name,m.Name,StringComparison.OrdinalIgnoreCase)).ToList();
                if(same.Count>1)continue;
                if(same.Count==1){
                    var d=same[0];
                    // Prefer MagicPods' finer reporting within the same 10% BLE band.
                    // A newer, changed component (including disappearance) wins immediately.
                    if(d.measuredAt.GetValueOrDefault()>m.measuredAt.Value){
                        bool changed=false;
                        for(int i=0;i<3;i++){
                            if((d.parts[i]<0)!=(m.parts[i]<0)||Math.Abs(d.parts[i]-m.parts[i])>5||d.parts[i+3]!=m.parts[i+3])changed=true;
                        }
                        if(changed){
                            if(d.parts[2]<0 && m.parts[2]>=0){
                                // MagicPods can receive a brief case report between direct reads.
                                var hybrid=new Device{key=d.key,name=d.name,kind=d.kind,via=d.via,connected=true,
                                    percent=d.percent,charging=d.charging,parts=(int[])d.parts.Clone(),measuredAt=d.measuredAt};
                                hybrid.parts[2]=m.parts[2]; hybrid.parts[5]=m.parts[5];
                                list[list.IndexOf(d)]=hybrid;
                            }
                            continue;
                        }
                    }
                    list.Remove(d);
                }else if(list.Any(d=>String.Equals(d.Name,m.Name,StringComparison.OrdinalIgnoreCase)))continue;
                if(m.Known)list.Add(m);
            }
            return list.OrderBy(d=>d.Slot).ThenBy(d=>d.Name).ToList();
        }
        internal static List<Device> Live(List<Device> raw){
            return Merge(raw,Read(),DateTimeOffset.Now.ToUnixTimeSeconds());
        }
    }
}
