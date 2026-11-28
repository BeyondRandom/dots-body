using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
namespace DotsScreen {
    public sealed partial class CaptureApi {
        readonly object preferencesGate=new object();
        AppSettings preferences=AppSettings.Load();
        public AppSettings Preferences {get{lock(preferencesGate)return Json().Deserialize<AppSettings>(Json().Serialize(preferences));}}
        public void SaveRuntimeSettings(){lock(preferencesGate){preferences.AllowAgent=Enabled;preferences.AllowWindowFocus=FocusEnabled;preferences.AllowInput=false;preferences.Retention=engine.RetentionSeconds;preferences.OutputEdge=OutputEdge;preferences.HandsTimeoutSeconds=handsIdleSeconds;if(!preferences.StartupAtSignIn.HasValue)preferences.StartupAtSignIn=AppSettings.StartupEnabled;preferences.SchemaVersion=2;preferences.Save();}}
        void SaveDisplayPreference(){lock(preferencesGate){preferences.SelectedDisplay=engine.SelectedDisplay;SaveRuntimeSettings();}}
        void SaveCapturePreference(){lock(preferencesGate){preferences.CaptureEnabled=engine.Running;SaveRuntimeSettings();}}
        public void PersistCaptureState(){if(!engine.Running)StopHands("capture_paused");SaveCapturePreference();}
        object AppSnapshot(){var p=Preferences;return new{startup_enabled=p.StartupAtSignIn??AppSettings.StartupEnabled,agent_access=Enabled,window_focus_enabled=FocusEnabled,hands_timeout_seconds=handsIdleSeconds,capture_enabled=p.CaptureEnabled,capture_running=engine.Running,display_id=p.SelectedDisplay,active_display_id=engine.SelectedDisplay,hands_active=HandsActivity.Item2>DateTime.UtcNow&&InputEnabled,settings_path=AppSettings.SettingsPath,persistence="App preferences and capture defaults survive restart/update. Hands activation is a temporary session lease and is never restored armed."};}
        public object BodySettings(Dictionary<string,object> args){
            string scope=args.ContainsKey("scope")?args["scope"] as string:"all",action=args.ContainsKey("action")?args["action"] as string:"get";
            if(!new[]{"get","update","reset"}.Contains(action))throw new ArgumentException("action must be get, update or reset.");
            if(scope=="activity")return ActivitySettings.Configure(args);
            var appKeys=new[]{"startup_enabled","agent_access","window_focus_enabled","hands_timeout_seconds","capture_enabled","display_id"};var libraryKeys=new[]{"max_saved_images","saved_memory_mib"};
            if(scope=="app"){
                if(args.Keys.Any(k=>k!="scope"&&k!="action"&&!appKeys.Contains(k)))throw new ArgumentException("App scope accepts only application preference fields.");
                if(action!="update"&&appKeys.Any(args.ContainsKey))throw new ArgumentException("Setting values require update.");
                if(action=="update"&&!appKeys.Any(args.ContainsKey))throw new ArgumentException("Supply an application setting.");
                foreach(var key in new[]{"startup_enabled","agent_access","window_focus_enabled","capture_enabled"})if(args.ContainsKey(key)&&!(args[key] is bool))throw new ArgumentException(key+" requires a boolean.");
                int seconds=args.ContainsKey("hands_timeout_seconds")?Integer(args,"hands_timeout_seconds",120,1,300):handsIdleSeconds;
                string display=args.ContainsKey("display_id")?StringArg(args,"display_id",100,true):null;
                if(display!=null&&!Screen.AllScreens.Any(s=>s.DeviceName==display))throw new ArgumentException("Display disconnected; query screen_displays for exact current IDs.");
                if(action!="get"){
                    var desired=action=="reset"?new AppSettings{StartupAtSignIn=true,SelectedDisplay=Screen.PrimaryScreen.DeviceName}:Preferences;
                    if(args.ContainsKey("startup_enabled"))desired.StartupAtSignIn=(bool)args["startup_enabled"];
                    if(args.ContainsKey("agent_access"))desired.AllowAgent=(bool)args["agent_access"];
                    if(args.ContainsKey("window_focus_enabled"))desired.AllowWindowFocus=(bool)args["window_focus_enabled"];
                    if(args.ContainsKey("capture_enabled"))desired.CaptureEnabled=(bool)args["capture_enabled"];
                    if(display!=null)desired.SelectedDisplay=display;
                    desired.HandsTimeoutSeconds=action=="reset"?120:seconds;desired.AllowInput=false;
                    // Validate all arguments before applying any setting. Display switching uses the UI thread without holding the preference lock.
                    if((display!=null||action=="reset")&&desired.SelectedDisplay!=engine.SelectedDisplay){if(SelectDisplayRequested==null)throw new InvalidOperationException("Capture UI is starting.");SelectDisplayRequested(desired.SelectedDisplay);}
                    if((args.ContainsKey("startup_enabled")||action=="reset")&&AppSettings.Persistent)AppSettings.StartupEnabled=desired.StartupAtSignIn??true;
                    lock(preferencesGate){preferences=desired;if(args.ContainsKey("agent_access")||action=="reset")Enabled=desired.AllowAgent;if(args.ContainsKey("window_focus_enabled")||action=="reset")FocusEnabled=desired.AllowWindowFocus;handsIdleSeconds=desired.HandsTimeoutSeconds;if(!Enabled)StopHands("settings_disabled");if(args.ContainsKey("capture_enabled")||action=="reset"){if(desired.CaptureEnabled)engine.Start();else{engine.Pause();StopHands("capture_paused");}}SaveRuntimeSettings();}
                }
                return new{ok=true,app=AppSnapshot(),saved=action!="get"&&AppSettings.Persistent};
            }
            if(scope=="library"){
                if(args.Keys.Any(k=>k!="scope"&&k!="action"&&!libraryKeys.Contains(k)))throw new ArgumentException("Library scope accepts only saved-image quota fields.");
                if(action!="update"&&libraryKeys.Any(args.ContainsKey))throw new ArgumentException("Setting values require update.");
                if(action=="update"&&!libraryKeys.Any(args.ContainsKey))throw new ArgumentException("Supply a library setting.");
                var lib=NeedLibrary();object changes=null;if(action!="get"){int count=action=="reset"?100:Integer(args,"max_saved_images",lib.MaxImages,1,500);int mb=action=="reset"?250:Integer(args,"saved_memory_mib",(int)(lib.MaxBytes/1048576),10,1024);changes=lib.Configure(count,mb*1048576L);}return new{ok=true,library=lib.Status(),changes=changes,persistence="Saved-image quotas live in the user library database and survive app updates. Lowering quotas can evict oldest unpinned saves; pinned saves are preserved or the update rejects."};
            }
            if(appKeys.Concat(libraryKeys).Any(args.ContainsKey))throw new ArgumentException("Use scope=app for app preferences or scope=library for saved-image quotas.");
            var result=(Dictionary<string,object>)Policy.Request(args);ApplyCapturePolicy();result["app"]=AppSnapshot();result["library"]=Library==null?null:Library.Status();return result;
        }
    }
}
