// Offline tests. No HID writes or changes to any app configuration.
using ChargeBar;
using System;
using System.Linq;
using System.Collections.Generic;
internal static class Tests {
    static void Check(string name,bool result){
        if(!result)throw new Exception(name);
        Console.WriteLine("OK "+name);
    }
    static void Main(){
        var now=DateTime.Now;
        string message=now.ToString("yyyy-MM-dd HH:mm:ss")+"    Srv    Info    7     AirPods 4        Apple battery updated ";
        string open=message+"l=15, lc=1, r=45, rc=1, c=100, cc=0";
        string shut=message+"l=25, lc=0, r=75, rc=0, c=-1, cc=0";
        string gone=message+"l=-1, lc=0, r=-1, rc=0, c=-1, cc=0";
        string caseOnly=message+"l=-1, lc=0, r=-1, rc=0, c=80, cc=1";
        string one=message+"l=-1, lc=0, r=0, rc=0, c=-1, cc=0";
        var empty=new List<Device>();
        Func<string,List<Device>> run=s=>MagicPods.Merge(empty,MagicPods.Parse(s,now),new DateTimeOffset(now).ToUnixTimeSeconds());
        var a=run(open);
        var b=run(open+"\n"+shut);
        var groups=Badge.For(a,true,false);
        Check("left, right and case",String.Join(",",Badge.Layout(groups,false).Select(x=>x.Shape))=="left,right,case");
        Check("one combined badge per part",String.Join(",",Badge.Layout(groups,true).Select(x=>x.Shape))=="left,right,case");
        Check("unchanged slot on removal",Badge.Layout(Badge.For(run(one),true,false),true).Single().Id==3);
        Check("switch redraws same slot",Badge.Layout(groups,true)[0].Signature!=Badge.Layout(groups,false)[0].Signature);
        Check("no number-only pins",Badge.Layout(groups,true).All(x=>x.Numbered&&x.Shape!="number"));
        Check("red threshold",Device.LevelColor(0)=="#FF6469" && Device.LevelColor(24)=="#FF6469");
        Check("yellow threshold",Device.LevelColor(25)=="#FFDF48" && Device.LevelColor(74)=="#FFDF48");
        Check("green threshold",Device.LevelColor(75)=="#59EF8B" && Device.LevelColor(100)=="#59EF8B");
        Check("independent colors even while charging",groups[0].Color=="#FF6469"&&groups[1].Color=="#FFDF48"&&groups[2].Color=="#59EF8B");
        Icons.IconSize=Icons.DefaultIcon;Icons.TextSize=Icons.DefaultText;
        var shapes=new[]{"mouse","left","right","case","keyboard","headset","gamepad","phone","other"};
        foreach(string shape in shapes){
            var distinct=new HashSet<string>();
            for(int v=0;v<=100;v++){
                using(var bmp=new Badge{Shape=shape,Percent=v,Numbered=true,Charging=v%2==1}.Draw()){
                    var bits=new System.Text.StringBuilder();
                    var ink=System.Drawing.ColorTranslator.FromHtml(Device.LevelColor(v));
                    int nTop=0,nBottom=0;
                    for(int y=0;y<32;y++)for(int x=0;x<32;x++){
                        var pixel=bmp.GetPixel(x,y);
                        if(y>=20)bits.Append((char)pixel.A);
                        if(pixel.A<96)continue;
                        if(y<18){
                            if(pixel.R<249||pixel.G<249||pixel.B<249)throw new Exception("Pictogram not white "+shape);
                            nTop++;
                        }else {
                            if(Math.Abs(pixel.R-ink.R)>4||Math.Abs(pixel.G-ink.G)>4||Math.Abs(pixel.B-ink.B)>4)
                                throw new Exception("Incorrect percentage color "+shape+" "+v);
                            nBottom++;
                        }
                    }
                    if(nTop==0||nBottom==0)throw new Exception("Wrong colors "+shape+" "+v);
                    distinct.Add(bits.ToString());
                }
            }
            Check("all 101 percentages distinct for "+shape,distinct.Count==101);
        }
        foreach(int i in new[]{Icons.MinIcon,Icons.MaxIcon})foreach(int t in new[]{Icons.MinText,Icons.MaxText}){
            Icons.IconSize=i;Icons.TextSize=t;
            foreach(string s in shapes)foreach(int v in new[]{0,9,24,25,65,75,99,100}){
                using(var bitmap=new Badge{Shape=s,Percent=v,Numbered=true}.Draw()){
                    int glyph=0,value=0;
                    for(int y=0;y<32;y++)for(int x=0;x<32;x++){
                        var c=bitmap.GetPixel(x,y);
                        if(c.A<100)continue;
                        if(c.R>245&&c.G>245&&c.B>245)glyph++;
                        else{
                            if(x<1||x>30)throw new Exception("Insufficient margin");
                            value++;
                        }
                    }
                    if(glyph==0||value==0)throw new Exception("Missing status at size boundary");
                }
            }
            Check("limits "+i+" and "+t,true);
        }
        foreach(var x in Badge.Layout(groups,true))using(var bmp=x.Draw())Check("draw "+x.Shape,bmp.Width==32);
        Check("case appears with real measurement",Badge.For(a,false,false).Any(t=>t.Id==4&&t.Percent==100));
        Check("split bud indicators", Badge.For(a,true,false).Count==3);
        Check("case disappears from UI and tooltip",b.Count==1&&!b[0].Tip.Contains("Кейс")&&Badge.For(b,false,false).Count==1);
        Check("reconnect",Badge.For(run(shut+"\n"+open),false,false).Count==2);
        Check("unknown does not produce an icon",Badge.For(run(open+"\n"+gone),true,false).Count==0);
        Check("empty list hides UI rows",run(open+"\n"+gone).Count==0);
        Check("case alone",Badge.For(run(caseOnly),false,false).Single().Id==4);
        Check("zero is a valid reading",Badge.For(run(one),true,false).Single().Percent==0 && !run(one).Single().Tip.Contains("Левый"));
        Check("ignore historic sample",MagicPods.Parse(open,now.AddSeconds(90)).Count==0);
        Check("reject invalid number",run(caseOnly.Replace("c=80","c=101")).Count==0);
        var k=new Device{key="kb",name="ZH870",connected=false,kind="keyboard",percent=-1};
        Func<List<Device>> keys=()=>MagicPods.Merge(new List<Device>{k},empty,0);
        Check("no keyboard data",keys().Count==0);
        k.connected=true;k.percent=44;
        Check("keyboard comes back",Badge.For(keys(),false,false).Single().Id==5);
        k.asleep=true;
        Check("keyboard asleep",keys().Count==0);
        var t1=DateTimeOffset.Now.ToUnixTimeSeconds();
        var air=run(shut);
        air.Single().measuredAt=t1+2;
        Check("case source complements BLE",MagicPods.Merge(air,a,t1+2).Single().parts[2]==100);
        Check("old report expires",MagicPods.Merge(air,a,t1+95).Single().parts[2]<0);
        string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ChargeBar-test-"+Guid.NewGuid().ToString("N"));
        Local.Folder=folder;
        try{More();}finally{
            if(System.IO.Directory.Exists(folder)){
                foreach(string path in System.IO.Directory.GetFiles(folder))System.IO.File.Delete(path);
                System.IO.Directory.Delete(folder);
            }
        }
    }
    static void More(){
        int[] levels;
        Check("thresholds normalized",Features.TryLimits("5, 20%, 5, 10",out levels)&&String.Join(",",levels)=="20,10,5");
        Check("unsafe thresholds rejected",new[]{"0","100","x",",,","-3","10/20","1,2,3,4,5,6,7,8,9,10,11"}.All(s=>!Features.TryLimits(s,out levels)));
        var f=Features.Current;
        f.Palette=true;f.Mid=12;f.High=80;f.Colors[1]="#77BBEE";
        Check("palette boundaries",Device.LevelColor(11)==f.Colors[0]&&Device.LevelColor(12)==f.Colors[1]&&Device.LevelColor(79)==f.Colors[1]&&Device.LevelColor(80)==f.Colors[2]);
        f.Palette=false;Check("standard colors restored",Device.LevelColor(12)=="#FF6469");
        var m=new Device{key="mouse:123",name="Test",kind="mouse",connected=true,percent=74};
        var mouse=new List<Device>{m};
        var pods=new Device{key="magicpods:Buds",name="Buds",kind="headset",parts=new[]{50,85,100,0,0,0},connected=true,percent=50};
        var combined=new List<Device>{m,pods};
        var badges=Badge.For(combined,true,false);
        f.Hidden.Add(pods.Component(0));f.Hide=true;f.Sort=true;f.Order.Add(pods.Component(2));
        Check("visibility, sort",String.Join(",",Badge.Layout(badges,true).Select(x=>x.Shape))=="case,mouse,right");
        f.Hide=false;f.Sort=false;
        Check("toggle off without erasing changes",String.Join(",",Badge.Layout(badges,true).Select(x=>x.Shape))=="mouse,left,right,case");
        string k=pods.Component(0);pods.key="airpods:ABCD:Buds";
        Check("one record per bud across providers",k==pods.Component(0)&&k!=pods.Component(1));
        f.Spacing=true;f.Step=26;
        Check("spacing respects hit targets",f.Interval(3)==26&&f.Interval(8)>29);
        f.Spacing=false;
        Check("standard spacing",f.Interval(3)==32);
        Func<Badge,int,string> pixels=(b,opacity)=>{
            using(var img=Icons.Draw(b,32,opacity)){
                var hash=new System.Text.StringBuilder();
                for(int y=0;y<32;y++)for(int x=0;x<32;x++)hash.Append((char)img.GetPixel(x,y).A);
                return hash.ToString();
            }
        };
        Icons.IconSize=16;Icons.TextSize=9;
        var badge=Badge.Layout(badges,true)[0];badge.Charging=true;
        string first=pixels(badge,255),pulse=pixels(badge,145);
        Check("pulse affects only pictogram",first!=pulse&&first.Substring(20*32)==pulse.Substring(20*32));
        f.Sign=false;
        Check("toggle percent sign",pixels(badge,255)!=first);
        f.Limits=new[]{30,15,7};f.Save();Features.Load();f=Features.Current;
        Check("persist independent controls",!f.Sign&&f.Limits.SequenceEqual(new[]{30,15,7})&&f.Hidden.Single()==k&&!f.Hide);
        var t=new Tracker();
        long now=Tracker.Now;
        long at=now-3600;
        Func<int,bool,int> count=(n,charging)=>{
            m.percent=n;m.charging=charging;at+=60;
            return t.Observe(mouse,at,false).Count;
        };
        Check("baseline",count(48,false)==0);
        Check("one notification on large drop",count(14,false)==1);
        Check("no duplicate on jitter",count(14,false)==0&&count(16,false)==0&&count(14,false)==0);
        t.Flush();t=new Tracker();t.Load(at);
        Check("restart keeps cycle and samples",!t.SaveError&&count(14,false)==0&&t.Data[m.key].Points.Count==6);
        Check("next lower threshold",count(7,false)==1&&count(6,false)==0);
        Check("charging suppresses low",count(5,true)==0&&count(50,true)==0);
        Check("full once",count(100,true)==1&&count(98,false)==0&&count(100,false)==0);
        Check("new discharge cycle",count(35,false)==0&&count(30,false)==1);
        f.Low=false;
        Check("low switch",count(14,false)==0);
        f.Full=false;
        Check("full switch",count(100,true)==0);
        f.Full=true;f.Low=true;m.percent=12;m.charging=false;
        Check("silent while playing, no replay",t.Observe(mouse,at+60,true).Count==0&&t.Observe(mouse,at+120,false).Count==0);
        var pair=new List<Device>{pods};
        Check("sustained imbalance only",t.Observe(pair,at,false).Count==0&&t.Observe(pair,at+10,false).Count==0&&t.Observe(pair,at+60,false).Count==1&&t.Observe(pair,at+120,false).Count==0);
        pods.parts[0]=81;t.Observe(pair,at+180,false);pods.parts[0]=50;pods.parts[3]=1;
        Check("charging buds do not generate imbalance",t.Observe(pair,at+240,false).Count==0&&t.Observe(pair,at+300,false).Count==0);
        pods.parts[3]=0;f.Difference=false;
        Check("imbalance switch",t.Observe(pair,at+360,false).Count==0&&t.Observe(pair,at+420,false).Count==0);
        t=new Tracker();
        for(int i=0;i<=10;i++){
            m.percent=60-i;t.Observe(mouse,now-600+i*60,true);
            if(i<10&&t.Data[m.key].Minutes(now-600+i*60)!=0)throw new Exception("premature estimate");
        }
        Check("forecast from real drops only",t.Data[m.key].Minutes(now)==50&&t.Estimate(m.key).Contains("50"));
        Check("no stale forecast",t.Data[m.key].Minutes(now+240)==0);
        m.charging=true;t.Observe(mouse,now+60,true);
        Check("charging ends discharge interval",t.Data[m.key].Minutes(now+60)==0);
        f.History=false;t.Prune(now);Check("forecast without graph",t.Data.Count==1);
        f.Predict=false;t.Prune(now);t.Flush();
        Check("disable both purges samples",t.Data.Count==0&&System.IO.File.ReadAllText(Local.PathFor("samples.tsv"))=="");
        f.History=true;
        t.Observe(mouse,now-604801,true);t.Prune(now);
        Check("seven day limit",t.Data.Count==0);
        f.Validate();
        Check("config remains valid",f.Delta==25&&f.Mid==12&&f.High==80);
    }
}
