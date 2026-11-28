using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
namespace DotsScreen {
    // Body is the sole writer. Net reads the same atomically replaced policy.
    public sealed class CapturePolicy {
        public sealed class Values { public int interval_ms=500,retention_seconds=300,max_edge=1600; }
        public sealed class Entry { public string scope,tab_id,expires_utc; public Dictionary<string,int> values=new Dictionary<string,int>(); }
        public sealed class Document { public int version=1; public Values defaults=new Values(); public List<Entry> overrides=new List<Entry>(); }
        readonly object gate=new object(); readonly string path; Document document;
        static bool Valid(string key,int value){return key=="interval_ms"?value>=250&&value<=5000:key=="retention_seconds"?new[]{10,60,300}.Contains(value):key=="max_edge"&&new[]{1280,1600,1920}.Contains(value);}
        static bool ValidEntry(Entry entry){DateTime expiry;return entry!=null&&new[]{"desktop","browser","tab"}.Contains(entry.scope)&&entry.values!=null&&entry.values.Count<=3&&entry.values.All(p=>Valid(p.Key,p.Value))&&(entry.expires_utc==null||DateTime.TryParse(entry.expires_utc,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out expiry))&&(entry.scope!="tab"||!String.IsNullOrWhiteSpace(entry.tab_id)&&entry.tab_id.Length<=100&&entry.expires_utc!=null);}
        public Values Defaults { get { lock(gate)return new Values{interval_ms=document.defaults.interval_ms,retention_seconds=document.defaults.retention_seconds,max_edge=document.defaults.max_edge}; } }
        public CapturePolicy(string file=null){path=file??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dots-screen","capture-policy.json");try{if(new FileInfo(path).Length<=65536)document=CaptureApi.Json().Deserialize<Document>(File.ReadAllText(path));}catch{}if(document==null||document.version!=1||document.defaults==null||document.overrides==null||document.overrides.Count>100||!document.overrides.All(ValidEntry)||!Valid("interval_ms",document.defaults.interval_ms)||!Valid("retention_seconds",document.defaults.retention_seconds)||!Valid("max_edge",document.defaults.max_edge))document=new Document();}
        void Expire(){document.overrides.RemoveAll(e=>e.expires_utc!=null&&DateTime.Parse(e.expires_utc,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime()<=DateTime.UtcNow);}
        public Values Effective(string scope,string tab=null){lock(gate){Expire();var v=new Values{interval_ms=document.defaults.interval_ms,retention_seconds=document.defaults.retention_seconds,max_edge=document.defaults.max_edge};foreach(var e in document.overrides.Where(e=>e.scope==scope||(scope=="browser"&&e.scope=="tab"&&e.tab_id==tab)).OrderBy(e=>e.scope=="tab"?1:0))foreach(var p in e.values){if(p.Key=="interval_ms")v.interval_ms=p.Value;if(p.Key=="retention_seconds")v.retention_seconds=p.Value;if(p.Key=="max_edge")v.max_edge=p.Value;}return v;}}
        public object Request(Dictionary<string,object> args){lock(gate){
            string action=args.ContainsKey("action")?args["action"] as string:"get",scope=args.ContainsKey("scope")?args["scope"] as string:"all",tab=args.ContainsKey("tab_id")?args["tab_id"] as string:null;
            if(!new[]{"get","update","reset"}.Contains(action)||!new[]{"all","desktop","browser","tab"}.Contains(scope))throw new ArgumentException("Invalid settings action or scope.");
            if(scope=="tab"&&(String.IsNullOrWhiteSpace(tab)||tab.Length>100))throw new ArgumentException("tab scope requires exact tab_id from browser_session tabs.");
            if(scope!="tab"&&tab!=null)throw new ArgumentException("tab_id requires tab scope.");
            Expire();var patch=new Dictionary<string,int>();
            foreach(string key in new[]{"interval_ms","retention_seconds","max_edge"})if(args.ContainsKey(key)){object raw=args[key];if(!(raw is int)&&!(raw is long))throw new ArgumentException(key+" must be an integer.");int n=Convert.ToInt32(raw);if(key=="interval_ms"&&(n<250||n>5000)||key=="retention_seconds"&&!new[]{10,60,300}.Contains(n)||key=="max_edge"&&!new[]{1280,1600,1920}.Contains(n))throw new ArgumentException("Unsupported "+key+" value.");patch[key]=n;}
            int ttl=0;if(args.ContainsKey("override_seconds")){object raw=args["override_seconds"];if(!(raw is int)&&!(raw is long))throw new ArgumentException("override_seconds must be an integer.");ttl=Convert.ToInt32(raw);if(ttl<1||ttl>3600)throw new ArgumentException("override_seconds must be 1..3600.");}
            if(action!="update"&&(patch.Count>0||ttl>0))throw new ArgumentException("Values and override_seconds require update.");
            if(action=="update"&&patch.Count==0)throw new ArgumentException("Supply at least one capture setting.");
            var backup=CaptureApi.Json().Serialize(document);try{
            if(action=="update"){
                if(scope=="all"&&ttl==0){foreach(var p in patch){if(p.Key=="interval_ms")document.defaults.interval_ms=p.Value;if(p.Key=="retention_seconds")document.defaults.retention_seconds=p.Value;if(p.Key=="max_edge")document.defaults.max_edge=p.Value;}}
                else{if(scope=="tab"&&ttl==0)throw new ArgumentException("Tab overrides require override_seconds; reset when the task ends.");var scopes=scope=="all"?new[]{"desktop","browser"}:new[]{scope};foreach(string s in scopes){var entry=document.overrides.FirstOrDefault(e=>e.scope==s&&e.tab_id==tab);if(entry==null){if(document.overrides.Count>=100)throw new InvalidOperationException("Override limit reached; reset old overrides.");entry=new Entry{scope=s,tab_id=tab};document.overrides.Add(entry);}foreach(var p in patch)entry.values[p.Key]=p.Value;entry.expires_utc=ttl>0?DateTime.UtcNow.AddSeconds(ttl).ToString("o"):null;}}
            }
            if(action=="reset"){if(scope=="all"){document.defaults=new Values();document.overrides.Clear();}else document.overrides.RemoveAll(e=>e.scope==scope&&e.tab_id==tab);}
            if(action!="get"&&AppSettings.Persistent){Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".tmp";File.WriteAllText(temp,CaptureApi.Json().Serialize(document));if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
            }catch{document=CaptureApi.Json().Deserialize<Document>(backup);throw;}
            return CaptureApi.Json().DeserializeObject(CaptureApi.Json().Serialize(new{ok=true,defaults=document.defaults,desktop=Effective("desktop"),browser=Effective("browser"),tab=scope=="tab"?Effective("browser",tab):null,overrides=document.overrides.ToArray(),application="Desktop applies immediately; running browser reads policy within 250 ms; closed browser applies at startup. Capture is best effort; byte caps may shorten retention.",limits=new{desktop_bytes=256*1024*1024,browser_bytes=192*1024*1024,override_count=100},workflow="Shared defaults: update scope=all. Scope overrides: desktop/browser. Tab overrides require exact tab_id and expiry. Reset scoped overrides at task end. Reset all restores 500 ms, 300 seconds, 1600 px. This never arms Hands or changes access permissions."}));
        }}
    }
}
