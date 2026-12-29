// ChargeBar — GPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

namespace ChargeBar {
    internal static class Local {
        internal static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChargeBar");
        internal static string PathFor(string name){return Path.Combine(Folder,name);}
        internal static T Read<T>(string name) where T:new(){
            try{
                var data=new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(PathFor(name)));
                if(data!=null)return data;
            }catch{}
            return new T();
        }
        internal static void Write(string name,string text){
            Directory.CreateDirectory(Folder);
            string dest=PathFor(name),tmp=dest+".tmp";
            File.WriteAllText(tmp,text);
            if(File.Exists(dest))File.Replace(tmp,dest,null);
            else File.Move(tmp,dest);
        }
        internal static void Save(string name,object data){Write(name,new JavaScriptSerializer().Serialize(data));}
    }

    public sealed class Features {
        internal static Features Current=new Features();
        public bool Low=true, Full=true, Quiet=true, Difference=true;
        public bool Predict=true, History=true, Animate=true, Hover=true, Sign=true;
        public bool Palette, Spacing, Hide, Sort;
        public int[] Limits={20,10,5};
        public int Delta=25, Step=32, Mid=25, High=75;
        public string[] Colors={"#FF6469","#FFDF48","#59EF8B"};
        public List<string> Hidden=new List<string>(), Order=new List<string>();

        internal static void Load(){
            var f=Local.Read<Features>("settings.json");
            f.Validate();Current=f;
        }
        internal void Save(){Local.Save("settings.json",this);}
        internal static bool TryLimits(string text,out int[] limits){
            var values=new HashSet<int>();
            limits=null;
            foreach(var t in (text??"").Split(new[]{' ',',',';','\t'},StringSplitOptions.RemoveEmptyEntries)){
                int n;
                if(!int.TryParse(t.TrimEnd('%'),out n)||n<1||n>99)return false;
                values.Add(n);
            }
            if(values.Count==0||values.Count>10)return false;
            limits=values.OrderByDescending(n=>n).ToArray();
            return true;
        }
        internal void Validate(){
            int[] parsed;
            if(!TryLimits(Limits==null?"":String.Join(",",Limits),out parsed))parsed=new[]{20,10,5};
            Limits=parsed;
            if(Mid<1||High>100||Mid>=High){Mid=25;High=75;}
            if(Step<26||Step>36)Step=32;
            if(Delta<5||Delta>60)Delta=25;
            if(Colors==null||Colors.Length!=3||Colors.Any(c=>c==null||!Regex.IsMatch(c,@"^#[a-fA-F0-9]{6}\z")))Colors=new Features().Colors;
            Hidden=(Hidden??new List<string>()).Where(k=>!String.IsNullOrEmpty(k)).Distinct().ToList();
            Order=(Order??new List<string>()).Where(k=>!String.IsNullOrEmpty(k)).Distinct().ToList();
        }
        internal string Color(int value){
            if(!Palette)return value>=75?"#59EF8B":value>=25?"#FFDF48":"#FF6469";
            return Colors[value>=High?2:value>=Mid?1:0];
        }
        internal int Rank(string key){
            int ix=Order.IndexOf(key);
            return Sort && ix>=0?ix:Int32.MaxValue;
        }
        internal double Interval(int count){
            if(count<=1||!Spacing)return 32;
            // Smooth owns the hit targets. Keep each center inside its own button.
            return 32+Math.Max(-18.0/(count-1),Math.Min(8.0/(count-1),Step-32));
        }
    }
}
